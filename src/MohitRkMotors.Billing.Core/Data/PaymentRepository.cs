using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.Linq;
using MohitRkMotors.Billing.Core.Models;
using MohitRkMotors.Billing.Core.Services;

namespace MohitRkMotors.Billing.Core.Data
{
    public class PaymentRepository
    {
        private readonly AppPaths _paths;

        public PaymentRepository(AppPaths paths)
        {
            _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        }

        public List<PaymentRecord> GetPaymentsForInvoice(long invoiceId)
        {
            var list = new List<PaymentRecord>();
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var cmd = new SQLiteCommand(@"
                    SELECT PaymentId, InvoiceId, PaymentDate, Amount, PaymentMode, Reference
                    FROM Payments
                    WHERE InvoiceId = @id
                    ORDER BY PaymentId ASC;", conn))
                {
                    cmd.Parameters.AddWithValue("@id", invoiceId);
                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            list.Add(new PaymentRecord
                            {
                                PaymentId = r.GetInt64(0),
                                InvoiceId = r.GetInt64(1),
                                PaymentDate = DateTime.Parse(r.GetString(2), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                                Amount = Convert.ToDecimal(r.GetDouble(3), CultureInfo.InvariantCulture),
                                PaymentMode = r.GetString(4),
                                Reference = r.GetString(5)
                            });
                        }
                    }
                }
            }
            return list;
        }

        public void RecordPayment(long invoiceId, decimal amount, string paymentMode, string reference, string actingUser = "Operator")
        {
            if (amount <= 0m) throw new ArgumentException("Payment amount must be greater than zero.");

            var mode = string.IsNullOrWhiteSpace(paymentMode) ? "Cash" : paymentMode.Trim();
            var roundedAmount = InvoiceCalculator.RoundCurrency(amount);

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction(IsolationLevel.Serializable))
                {
                    decimal grandTotal;
                    string invoiceNumber;
                    int status;

                    using (var invCmd = new SQLiteCommand(
                        "SELECT InvoiceNumber, GrandTotal, Status FROM Invoices WHERE InvoiceId = @id;", conn, tx))
                    {
                        invCmd.Parameters.AddWithValue("@id", invoiceId);
                        using (var r = invCmd.ExecuteReader())
                        {
                            if (!r.Read()) throw new InvalidOperationException("Invoice not found.");
                            invoiceNumber = r.GetString(0);
                            grandTotal = Convert.ToDecimal(r.GetDouble(1), CultureInfo.InvariantCulture);
                            status = r.GetInt32(2);
                        }
                    }

                    if (status == (int)InvoiceStatus.Cancelled)
                        throw new InvalidOperationException("Cannot record payment for a cancelled invoice.");

                    var currentPaid = GetSumPayments(conn, tx, invoiceId);
                    var remainingDue = Math.Max(0m, InvoiceCalculator.RoundCurrency(grandTotal - currentPaid));
                    if (roundedAmount > remainingDue + 0.01m)
                    {
                        throw new InvalidOperationException($"Payment amount ({roundedAmount:0.00}) exceeds remaining balance due ({remainingDue:0.00}).");
                    }
                    var actualToRecord = Math.Min(roundedAmount, remainingDue);
                    if (actualToRecord <= 0m)
                        throw new InvalidOperationException("This bill is already 100% paid.");

                    using (var payCmd = new SQLiteCommand(@"
                        INSERT INTO Payments (InvoiceId, PaymentDate, Amount, PaymentMode, Reference)
                        VALUES (@invId, @date, @amt, @mode, @ref);", conn, tx))
                    {
                        payCmd.Parameters.AddWithValue("@invId", invoiceId);
                        payCmd.Parameters.AddWithValue("@date", DateTime.UtcNow.ToString("o"));
                        payCmd.Parameters.AddWithValue("@amt", Convert.ToDouble(actualToRecord, CultureInfo.InvariantCulture));
                        payCmd.Parameters.AddWithValue("@mode", mode);
                        payCmd.Parameters.AddWithValue("@ref", (reference ?? string.Empty).Trim());
                        payCmd.ExecuteNonQuery();
                    }

                    var (_, newBalance, _) = SyncInvoicePaymentTotals(conn, tx, invoiceId, mode);

                    AuditRepository.Log(conn, tx, "RecordPayment", "Invoice", invoiceNumber,
                        $"Amount={actualToRecord:0.00}, Mode={mode}, BalanceDue={newBalance:0.00}", actingUser);

                    tx.Commit();
                }
            }
        }

        public void DeletePayment(long paymentId, string actingUser = "Operator")
        {
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction(IsolationLevel.Serializable))
                {
                    long invoiceId;
                    decimal amount;
                    string mode;
                    using (var cmd = new SQLiteCommand("SELECT InvoiceId, Amount, PaymentMode FROM Payments WHERE PaymentId = @pid;", conn, tx))
                    {
                        cmd.Parameters.AddWithValue("@pid", paymentId);
                        using (var r = cmd.ExecuteReader())
                        {
                            if (!r.Read()) throw new InvalidOperationException("Payment entry not found.");
                            invoiceId = r.GetInt64(0);
                            amount = Convert.ToDecimal(r.GetDouble(1), CultureInfo.InvariantCulture);
                            mode = r.GetString(2);
                        }
                    }

                    using (var del = new SQLiteCommand("DELETE FROM Payments WHERE PaymentId = @pid;", conn, tx))
                    {
                        del.Parameters.AddWithValue("@pid", paymentId);
                        del.ExecuteNonQuery();
                    }

                    var (_, newBalance, _) = SyncInvoicePaymentTotals(conn, tx, invoiceId, "Cash");
                    AuditRepository.Log(conn, tx, "DeletePayment", "Invoice", invoiceId.ToString(),
                        $"Removed payment {amount:0.00} ({mode}), NewBalance={newBalance:0.00}", actingUser);
                    tx.Commit();
                }
            }
        }

        public void SetInvoicePaidAmount(long invoiceId, decimal newPaidAmount, string paymentMode, string reference = "", string actingUser = "Operator")
        {
            if (newPaidAmount < 0m) throw new ArgumentException("Paid amount cannot be negative.");

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction(IsolationLevel.Serializable))
                {
                    decimal grandTotal;
                    string invoiceNumber;
                    int status;

                    using (var invCmd = new SQLiteCommand(
                        "SELECT InvoiceNumber, GrandTotal, Status FROM Invoices WHERE InvoiceId = @id;", conn, tx))
                    {
                        invCmd.Parameters.AddWithValue("@id", invoiceId);
                        using (var r = invCmd.ExecuteReader())
                        {
                            if (!r.Read()) throw new InvalidOperationException("Invoice not found.");
                            invoiceNumber = r.GetString(0);
                            grandTotal = Convert.ToDecimal(r.GetDouble(1), CultureInfo.InvariantCulture);
                            status = r.GetInt32(2);
                        }
                    }

                    if (status == (int)InvoiceStatus.Cancelled)
                        throw new InvalidOperationException("Cannot update payment for a cancelled invoice.");

                    var clampedPaid = InvoiceCalculator.RoundCurrency(Math.Min(newPaidAmount, grandTotal));
                    var mode = string.IsNullOrWhiteSpace(paymentMode) ? "Cash" : paymentMode.Trim();
                    var currentPaid = GetSumPayments(conn, tx, invoiceId);

                    if (clampedPaid <= 0m)
                    {
                        using (var delPay = new SQLiteCommand("DELETE FROM Payments WHERE InvoiceId = @id;", conn, tx))
                        {
                            delPay.Parameters.AddWithValue("@id", invoiceId);
                            delPay.ExecuteNonQuery();
                        }
                    }
                    else if (clampedPaid > currentPaid)
                    {
                        // Preserve existing installments and record only the newly added difference!
                        var delta = InvoiceCalculator.RoundCurrency(clampedPaid - currentPaid);
                        using (var payCmd = new SQLiteCommand(@"
                            INSERT INTO Payments (InvoiceId, PaymentDate, Amount, PaymentMode, Reference)
                            VALUES (@invId, @date, @amt, @mode, @ref);", conn, tx))
                        {
                            payCmd.Parameters.AddWithValue("@invId", invoiceId);
                            payCmd.Parameters.AddWithValue("@date", DateTime.UtcNow.ToString("o"));
                            payCmd.Parameters.AddWithValue("@amt", Convert.ToDouble(delta, CultureInfo.InvariantCulture));
                            payCmd.Parameters.AddWithValue("@mode", mode);
                            payCmd.Parameters.AddWithValue("@ref", string.IsNullOrWhiteSpace(reference) ? "Payment received" : reference.Trim());
                            payCmd.ExecuteNonQuery();
                        }
                    }
                    else if (clampedPaid < currentPaid)
                    {
                        using (var delPay = new SQLiteCommand("DELETE FROM Payments WHERE InvoiceId = @id;", conn, tx))
                        {
                            delPay.Parameters.AddWithValue("@id", invoiceId);
                            delPay.ExecuteNonQuery();
                        }
                        using (var payCmd = new SQLiteCommand(@"
                            INSERT INTO Payments (InvoiceId, PaymentDate, Amount, PaymentMode, Reference)
                            VALUES (@invId, @date, @amt, @mode, @ref);", conn, tx))
                        {
                            payCmd.Parameters.AddWithValue("@invId", invoiceId);
                            payCmd.Parameters.AddWithValue("@date", DateTime.UtcNow.ToString("o"));
                            payCmd.Parameters.AddWithValue("@amt", Convert.ToDouble(clampedPaid, CultureInfo.InvariantCulture));
                            payCmd.Parameters.AddWithValue("@mode", mode);
                            payCmd.Parameters.AddWithValue("@ref", string.IsNullOrWhiteSpace(reference) ? "Adjusted paid amount" : reference.Trim());
                            payCmd.ExecuteNonQuery();
                        }
                    }

                    var (syncedPaid, newBalance, syncedMode) = SyncInvoicePaymentTotals(conn, tx, invoiceId, mode);

                    AuditRepository.Log(conn, tx, "UpdatePayment", "Invoice", invoiceNumber,
                        $"Paid={syncedPaid:0.00}, Balance={newBalance:0.00}, Mode={syncedMode}", actingUser);

                    tx.Commit();
                }
            }
        }

        internal static decimal GetSumPayments(SQLiteConnection conn, SQLiteTransaction tx, long invoiceId)
        {
            using (var cmd = new SQLiteCommand("SELECT IFNULL(SUM(Amount), 0) FROM Payments WHERE InvoiceId = @id;", conn, tx))
            {
                cmd.Parameters.AddWithValue("@id", invoiceId);
                return InvoiceCalculator.RoundCurrency(Convert.ToDecimal(cmd.ExecuteScalar(), CultureInfo.InvariantCulture));
            }
        }

        internal static (decimal totalPaid, decimal balanceDue, string modeSummary) SyncInvoicePaymentTotals(
            SQLiteConnection conn, SQLiteTransaction tx, long invoiceId, string fallbackMode = "Cash")
        {
            decimal grandTotal = 0m;
            using (var gCmd = new SQLiteCommand("SELECT GrandTotal FROM Invoices WHERE InvoiceId = @id;", conn, tx))
            {
                gCmd.Parameters.AddWithValue("@id", invoiceId);
                grandTotal = Convert.ToDecimal(gCmd.ExecuteScalar(), CultureInfo.InvariantCulture);
            }

            var modeTotals = new List<(string Mode, decimal Total)>();
            var modeOrder = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            using (var pCmd = new SQLiteCommand("SELECT Amount, PaymentMode FROM Payments WHERE InvoiceId = @id ORDER BY PaymentId ASC;", conn, tx))
            {
                pCmd.Parameters.AddWithValue("@id", invoiceId);
                using (var r = pCmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        var amt = Convert.ToDecimal(r.GetDouble(0), CultureInfo.InvariantCulture);
                        var m = string.IsNullOrWhiteSpace(r.GetString(1)) ? "Cash" : r.GetString(1).Trim();
                        if (modeOrder.TryGetValue(m, out var idx))
                        {
                            var existing = modeTotals[idx];
                            modeTotals[idx] = (existing.Mode, existing.Total + amt);
                        }
                        else
                        {
                            modeOrder[m] = modeTotals.Count;
                            modeTotals.Add((m, amt));
                        }
                    }
                }
            }

            var totalPaid = InvoiceCalculator.RoundCurrency(modeTotals.Sum(x => x.Total));
            var balanceDue = Math.Max(0m, InvoiceCalculator.RoundCurrency(grandTotal - totalPaid));

            string modeSummary;
            if (modeTotals.Count == 0)
            {
                modeSummary = string.IsNullOrWhiteSpace(fallbackMode) ? "Cash" : fallbackMode.Trim();
            }
            else if (modeTotals.Count == 1)
            {
                modeSummary = modeTotals[0].Mode;
            }
            else
            {
                modeSummary = string.Join(", ", modeTotals.Select(x => $"{x.Mode} ({x.Total:0.##})"));
            }

            using (var updCmd = new SQLiteCommand(@"
                UPDATE Invoices
                SET AmountPaid = @paid, BalanceDue = @bal, PaymentMode = @mode, UpdatedAt = @now
                WHERE InvoiceId = @id;", conn, tx))
            {
                updCmd.Parameters.AddWithValue("@paid", Convert.ToDouble(totalPaid, CultureInfo.InvariantCulture));
                updCmd.Parameters.AddWithValue("@bal", Convert.ToDouble(balanceDue, CultureInfo.InvariantCulture));
                updCmd.Parameters.AddWithValue("@mode", modeSummary);
                updCmd.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o"));
                updCmd.Parameters.AddWithValue("@id", invoiceId);
                updCmd.ExecuteNonQuery();
            }

            return (totalPaid, balanceDue, modeSummary);
        }

        public CustomerLedgerSummary GetCustomerLedger(long customerId, BillTypeFilter billTypeFilter = BillTypeFilter.All)
        {
            var ledger = new CustomerLedgerSummary { CustomerId = customerId };
            string billTypeClause;
            switch (billTypeFilter)
            {
                case BillTypeFilter.EstimateOnly:
                    billTypeClause = "AND BillType = 0";
                    break;
                case BillTypeFilter.GstInvoiceOnly:
                    billTypeClause = "AND BillType = 1";
                    break;
                default:
                    billTypeClause = string.Empty;
                    break;
            }

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var custCmd = new SQLiteCommand("SELECT Name, Phone FROM Customers WHERE CustomerId = @cid;", conn))
                {
                    custCmd.Parameters.AddWithValue("@cid", customerId);
                    using (var r = custCmd.ExecuteReader())
                    {
                        if (r.Read())
                        {
                            ledger.Name = r.GetString(0);
                            ledger.Phone = r.GetString(1);
                        }
                    }
                }

                using (var invCmd = new SQLiteCommand($@"
                    SELECT InvoiceId, InvoiceNumber, InvoiceDate, BillType, VehicleNumberSnapshot,
                           GrandTotal, AmountPaid, BalanceDue, Status
                    FROM Invoices
                    WHERE CustomerId = @cid AND Status <> 2 {billTypeClause}
                    ORDER BY InvoiceDate DESC, InvoiceId DESC;", conn))
                {
                    invCmd.Parameters.AddWithValue("@cid", customerId);
                    using (var r = invCmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            var inv = new Invoice
                            {
                                InvoiceId = r.GetInt64(0),
                                InvoiceNumber = r.GetString(1),
                                InvoiceDate = DateTime.ParseExact(r.GetString(2), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                                BillType = (BillType)r.GetInt32(3),
                                VehicleNumberSnapshot = r.GetString(4),
                                GrandTotal = Convert.ToDecimal(r.GetDouble(5), CultureInfo.InvariantCulture),
                                AmountPaid = Convert.ToDecimal(r.GetDouble(6), CultureInfo.InvariantCulture),
                                BalanceDue = Convert.ToDecimal(r.GetDouble(7), CultureInfo.InvariantCulture),
                                Status = (InvoiceStatus)r.GetInt32(8)
                            };
                            ledger.Invoices.Add(inv);
                            ledger.InvoiceCount++;
                            ledger.TotalBilled += inv.GrandTotal;
                            ledger.TotalPaid += inv.AmountPaid;
                            ledger.OutstandingBalance += inv.BalanceDue;
                        }
                    }
                }
            }

            return ledger;
        }
    }
}
