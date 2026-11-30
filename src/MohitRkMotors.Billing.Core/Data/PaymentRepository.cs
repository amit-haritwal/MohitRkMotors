using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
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

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction(IsolationLevel.Serializable))
                {
                    decimal grandTotal;
                    decimal currentPaid;
                    string invoiceNumber;
                    int status;

                    using (var invCmd = new SQLiteCommand(
                        "SELECT InvoiceNumber, GrandTotal, AmountPaid, Status FROM Invoices WHERE InvoiceId = @id;", conn, tx))
                    {
                        invCmd.Parameters.AddWithValue("@id", invoiceId);
                        using (var r = invCmd.ExecuteReader())
                        {
                            if (!r.Read()) throw new InvalidOperationException("Invoice not found.");
                            invoiceNumber = r.GetString(0);
                            grandTotal = Convert.ToDecimal(r.GetDouble(1), CultureInfo.InvariantCulture);
                            currentPaid = Convert.ToDecimal(r.GetDouble(2), CultureInfo.InvariantCulture);
                            status = r.GetInt32(3);
                        }
                    }

                    if (status == (int)InvoiceStatus.Cancelled)
                        throw new InvalidOperationException("Cannot record payment for a cancelled invoice.");

                    var newPaid = InvoiceCalculator.RoundCurrency(currentPaid + amount);
                    var newBalance = Math.Max(0m, InvoiceCalculator.RoundCurrency(grandTotal - newPaid));

                    using (var payCmd = new SQLiteCommand(@"
                        INSERT INTO Payments (InvoiceId, PaymentDate, Amount, PaymentMode, Reference)
                        VALUES (@invId, @date, @amt, @mode, @ref);", conn, tx))
                    {
                        payCmd.Parameters.AddWithValue("@invId", invoiceId);
                        payCmd.Parameters.AddWithValue("@date", DateTime.UtcNow.ToString("o"));
                        payCmd.Parameters.AddWithValue("@amt", Convert.ToDouble(amount, CultureInfo.InvariantCulture));
                        payCmd.Parameters.AddWithValue("@mode", string.IsNullOrWhiteSpace(paymentMode) ? "Cash" : paymentMode.Trim());
                        payCmd.Parameters.AddWithValue("@ref", (reference ?? string.Empty).Trim());
                        payCmd.ExecuteNonQuery();
                    }

                    using (var updCmd = new SQLiteCommand(@"
                        UPDATE Invoices
                        SET AmountPaid = @paid, BalanceDue = @bal, PaymentMode = @mode, UpdatedAt = @now
                        WHERE InvoiceId = @id;", conn, tx))
                    {
                        updCmd.Parameters.AddWithValue("@paid", Convert.ToDouble(newPaid, CultureInfo.InvariantCulture));
                        updCmd.Parameters.AddWithValue("@bal", Convert.ToDouble(newBalance, CultureInfo.InvariantCulture));
                        updCmd.Parameters.AddWithValue("@mode", string.IsNullOrWhiteSpace(paymentMode) ? "Cash" : paymentMode.Trim());
                        updCmd.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o"));
                        updCmd.Parameters.AddWithValue("@id", invoiceId);
                        updCmd.ExecuteNonQuery();
                    }

                    AuditRepository.Log(conn, tx, "RecordPayment", "Invoice", invoiceNumber,
                        $"Amount={amount:0.00}, Mode={paymentMode}, BalanceDue={newBalance:0.00}", actingUser);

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
                    var newBalance = Math.Max(0m, InvoiceCalculator.RoundCurrency(grandTotal - clampedPaid));
                    var mode = string.IsNullOrWhiteSpace(paymentMode) ? "Cash" : paymentMode.Trim();

                    using (var delPay = new SQLiteCommand("DELETE FROM Payments WHERE InvoiceId = @id;", conn, tx))
                    {
                        delPay.Parameters.AddWithValue("@id", invoiceId);
                        delPay.ExecuteNonQuery();
                    }

                    if (clampedPaid > 0m)
                    {
                        using (var payCmd = new SQLiteCommand(@"
                            INSERT INTO Payments (InvoiceId, PaymentDate, Amount, PaymentMode, Reference)
                            VALUES (@invId, @date, @amt, @mode, @ref);", conn, tx))
                        {
                            payCmd.Parameters.AddWithValue("@invId", invoiceId);
                            payCmd.Parameters.AddWithValue("@date", DateTime.UtcNow.ToString("o"));
                            payCmd.Parameters.AddWithValue("@amt", Convert.ToDouble(clampedPaid, CultureInfo.InvariantCulture));
                            payCmd.Parameters.AddWithValue("@mode", mode);
                            payCmd.Parameters.AddWithValue("@ref", string.IsNullOrWhiteSpace(reference) ? "Updated paid amount" : reference.Trim());
                            payCmd.ExecuteNonQuery();
                        }
                    }

                    using (var updCmd = new SQLiteCommand(@"
                        UPDATE Invoices
                        SET AmountPaid = @paid, BalanceDue = @bal, PaymentMode = @mode, UpdatedAt = @now
                        WHERE InvoiceId = @id;", conn, tx))
                    {
                        updCmd.Parameters.AddWithValue("@paid", Convert.ToDouble(clampedPaid, CultureInfo.InvariantCulture));
                        updCmd.Parameters.AddWithValue("@bal", Convert.ToDouble(newBalance, CultureInfo.InvariantCulture));
                        updCmd.Parameters.AddWithValue("@mode", mode);
                        updCmd.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o"));
                        updCmd.Parameters.AddWithValue("@id", invoiceId);
                        updCmd.ExecuteNonQuery();
                    }

                    AuditRepository.Log(conn, tx, "UpdatePayment", "Invoice", invoiceNumber,
                        $"Paid={clampedPaid:0.00}, Balance={newBalance:0.00}, Mode={mode}", actingUser);

                    tx.Commit();
                }
            }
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
