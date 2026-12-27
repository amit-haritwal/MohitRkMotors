using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using MohitRkMotors.Billing.Core.Models;
using MohitRkMotors.Billing.Core.Services;

namespace MohitRkMotors.Billing.Core.Data
{
    public class InvoiceHistoryPage
    {
        public List<Invoice> Items { get; set; } = new List<Invoice>();
        public int TotalCount { get; set; }
    }

    public class InvoiceRepository
    {
        private const string InvoiceSelectColumns = @"
            InvoiceId, InvoiceNumber, InvoiceDate, CustomerId,
            CustomerNameSnapshot, CustomerPhoneSnapshot, NormalizedPhoneSnapshot,
            CustomerAddressSnapshot, CustomerGstinSnapshot,
            VehicleNumberSnapshot, NormalizedVehicleSnapshot, VehicleNameSnapshot, KilometersSnapshot,
            Subtotal, DiscountTotal, InvoiceDiscountPercent, InvoiceDiscountAmount, PaidServiceAmount,
            TaxTotal, GrandTotal, AmountPaid, BalanceDue, PaymentMode, Notes,
            PlaceOfSupply, IsInterState, BillType, Status, CreatedAt, UpdatedAt, ShowPaymentOnBill,
            PaidServiceTaxRate, PaidServiceTaxAmount, RoundOffAmount, IsReverseCharge,
            JobCardNumber, ChassisOrEngineNumber, NextServiceDue, InsuranceOrShipToDetails";

        private readonly AppPaths _paths;

        public InvoiceRepository(AppPaths paths)
        {
            _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        }

        public string PreviewNextInvoiceNumber(BusinessSettings settings, DateTime invoiceDate, BillType billType = BillType.Estimate)
        {
            var fyStart = SettingsRepository.GetFinancialYearStartYear(invoiceDate);
            if (billType == BillType.TaxInvoice)
            {
                var gstPrefix = string.IsNullOrWhiteSpace(settings.GstInvoicePrefix) ? "RKM" : settings.GstInvoicePrefix.Trim().ToUpperInvariant();
                var gstSeq = settings.NextGstInvoiceSequence;
                if (settings.ResetGstSequenceByFinancialYear && settings.LastGstFinancialYearStart != 0 && settings.LastGstFinancialYearStart != fyStart)
                    gstSeq = 1;
                return FormatGstInvoiceNumber(gstPrefix, fyStart, gstSeq, settings.ResetGstSequenceByFinancialYear);
            }

            var prefix = (settings.InvoicePrefix ?? string.Empty).Trim().ToUpperInvariant();
            var seq = settings.NextInvoiceSequence;
            if (settings.ResetSequenceByFinancialYear && settings.LastFinancialYearStart != 0 && settings.LastFinancialYearStart != fyStart)
            {
                seq = 1;
            }
            return FormatInvoiceNumber(prefix, fyStart, seq, settings.ResetSequenceByFinancialYear);
        }

        public Invoice CreateInvoice(Invoice invoice, BusinessSettings settings, string actingUser = "Operator")
        {
            if (invoice == null) throw new ArgumentNullException(nameof(invoice));
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (invoice.Items == null || invoice.Items.Count == 0)
                throw new InvalidOperationException("Cannot save an invoice without at least one line item.");
            if (string.IsNullOrWhiteSpace(invoice.CustomerNameSnapshot))
                throw new InvalidOperationException("Customer name is required.");
            if (invoice.InvoiceDate == default(DateTime))
                invoice.InvoiceDate = DateTime.Now;

            var nowUtc = DateTime.UtcNow.ToString("o");
            var normPhone = NormalizationHelper.NormalizePhone(invoice.CustomerPhoneSnapshot);
            var normVehicle = NormalizationHelper.NormalizeVehicleRegistration(invoice.VehicleNumberSnapshot);

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction(IsolationLevel.Serializable))
                {
                    var fyStart = SettingsRepository.GetFinancialYearStartYear(invoice.InvoiceDate);
                    var isGst = invoice.BillType == BillType.TaxInvoice;

                    int currentSeq = 0;
                    int lastFyRecorded = 0;
                    bool isPastYearAutoNumber = false;
                    bool usedCustomNumber = !string.IsNullOrWhiteSpace(invoice.InvoiceNumber);
                    string candidateNumber;

                    if (usedCustomNumber)
                    {
                        candidateNumber = invoice.InvoiceNumber.Trim();
                        if (InvoiceNumberExists(conn, tx, candidateNumber))
                            throw new InvalidOperationException($"Bill / Invoice number '{candidateNumber}' already exists.");
                    }
                    else if (isGst)
                    {
                        currentSeq = GetIntSetting(conn, tx, nameof(BusinessSettings.NextGstInvoiceSequence), settings.NextGstInvoiceSequence);
                        lastFyRecorded = GetIntSetting(conn, tx, nameof(BusinessSettings.LastGstFinancialYearStart), settings.LastGstFinancialYearStart);
                        var gstPrefix = GetStringSetting(conn, tx, nameof(BusinessSettings.GstInvoicePrefix), settings.GstInvoicePrefix);
                        gstPrefix = string.IsNullOrWhiteSpace(gstPrefix) ? "RKM" : gstPrefix.Trim().ToUpperInvariant();

                        if (lastFyRecorded != 0 && fyStart < lastFyRecorded)
                        {
                            // Uploading a past-FY bill without a custom number: start from 1 for that past FY without touching current-year sequence
                            isPastYearAutoNumber = true;
                            currentSeq = 1;
                        }
                        else if (settings.ResetGstSequenceByFinancialYear && lastFyRecorded != 0 && fyStart > lastFyRecorded)
                        {
                            currentSeq = 1;
                        }

                        do
                        {
                            candidateNumber = FormatGstInvoiceNumber(gstPrefix, fyStart, currentSeq, settings.ResetGstSequenceByFinancialYear || isPastYearAutoNumber);
                            if (!InvoiceNumberExists(conn, tx, candidateNumber)) break;
                            currentSeq++;
                        } while (true);
                    }
                    else
                    {
                        currentSeq = GetIntSetting(conn, tx, nameof(BusinessSettings.NextInvoiceSequence), settings.NextInvoiceSequence);
                        lastFyRecorded = GetIntSetting(conn, tx, nameof(BusinessSettings.LastFinancialYearStart), settings.LastFinancialYearStart);
                        var prefix = GetStringSetting(conn, tx, nameof(BusinessSettings.InvoicePrefix), settings.InvoicePrefix);
                        prefix = (prefix ?? string.Empty).Trim().ToUpperInvariant();

                        if (lastFyRecorded != 0 && fyStart < lastFyRecorded)
                        {
                            isPastYearAutoNumber = true;
                            currentSeq = 1;
                        }
                        else if (settings.ResetSequenceByFinancialYear && lastFyRecorded != 0 && fyStart > lastFyRecorded)
                        {
                            currentSeq = 1;
                        }

                        do
                        {
                            candidateNumber = FormatInvoiceNumber(prefix, fyStart, currentSeq, settings.ResetSequenceByFinancialYear || isPastYearAutoNumber);
                            if (!InvoiceNumberExists(conn, tx, candidateNumber)) break;
                            currentSeq++;
                        } while (true);
                    }

                    invoice.InvoiceNumber = candidateNumber;
                    invoice.NormalizedPhoneSnapshot = normPhone;
                    invoice.NormalizedVehicleSnapshot = normVehicle;
                    invoice.CreatedAt = DateTime.UtcNow;
                    invoice.UpdatedAt = invoice.CreatedAt;

                    // Upsert customer if no CustomerId linked and customer has phone or name
                    if (!invoice.CustomerId.HasValue)
                    {
                        invoice.CustomerId = FindOrCreateCustomer(conn, tx, invoice, normPhone, nowUtc);
                    }

                    if (!string.IsNullOrWhiteSpace(normVehicle))
                    {
                        EnsureVehicleExists(conn, tx, invoice.CustomerId, invoice.VehicleNumberSnapshot.Trim(), normVehicle, invoice.VehicleNameSnapshot);
                    }

                    using (var cmd = new SQLiteCommand(@"
                        INSERT INTO Invoices (
                            InvoiceNumber, InvoiceDate, CustomerId,
                            CustomerNameSnapshot, CustomerPhoneSnapshot, NormalizedPhoneSnapshot,
                            CustomerAddressSnapshot, CustomerGstinSnapshot,
                            VehicleNumberSnapshot, NormalizedVehicleSnapshot, VehicleNameSnapshot, KilometersSnapshot,
                            Subtotal, DiscountTotal, InvoiceDiscountPercent, InvoiceDiscountAmount, PaidServiceAmount,
                            TaxTotal, GrandTotal, AmountPaid, BalanceDue, PaymentMode, Notes,
                            PlaceOfSupply, IsInterState, BillType, Status, CreatedAt, UpdatedAt, ShowPaymentOnBill,
                            PaidServiceTaxRate, PaidServiceTaxAmount, RoundOffAmount, IsReverseCharge,
                            JobCardNumber, ChassisOrEngineNumber, NextServiceDue, InsuranceOrShipToDetails
                        ) VALUES (
                            @num, @date, @cid,
                            @cname, @cphone, @nphone,
                            @caddr, @cgstin,
                            @veh, @nveh, @vehName, @kms,
                            @sub, @discTot, @invDiscPct, @invDiscAmt, @paidSvc,
                            @taxTot, @grandTot, @paid, @bal, @pmode, @notes,
                            @pos, @interState, @billType, @status, @now, @now, @showPay,
                            @svcTaxRate, @svcTaxAmt, @roundOff, @isRcm,
                            @jobCard, @chassis, @nextSvc, @insShip
                        );
                        SELECT last_insert_rowid();", conn, tx))
                    {
                        cmd.Parameters.AddWithValue("@num", invoice.InvoiceNumber);
                        cmd.Parameters.AddWithValue("@date", invoice.InvoiceDate.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@cid", invoice.CustomerId.HasValue ? (object)invoice.CustomerId.Value : DBNull.Value);
                        cmd.Parameters.AddWithValue("@cname", invoice.CustomerNameSnapshot.Trim());
                        cmd.Parameters.AddWithValue("@cphone", (invoice.CustomerPhoneSnapshot ?? string.Empty).Trim());
                        cmd.Parameters.AddWithValue("@nphone", normPhone);
                        cmd.Parameters.AddWithValue("@caddr", (invoice.CustomerAddressSnapshot ?? string.Empty).Trim());
                        cmd.Parameters.AddWithValue("@cgstin", (invoice.CustomerGstinSnapshot ?? string.Empty).Trim().ToUpperInvariant());
                        cmd.Parameters.AddWithValue("@veh", (invoice.VehicleNumberSnapshot ?? string.Empty).Trim().ToUpperInvariant());
                        cmd.Parameters.AddWithValue("@nveh", normVehicle);
                        cmd.Parameters.AddWithValue("@vehName", (invoice.VehicleNameSnapshot ?? string.Empty).Trim());
                        cmd.Parameters.AddWithValue("@kms", (invoice.KilometersSnapshot ?? string.Empty).Trim());
                        cmd.Parameters.AddWithValue("@sub", Convert.ToDouble(invoice.Subtotal, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@discTot", Convert.ToDouble(invoice.DiscountTotal, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@invDiscPct", Convert.ToDouble(invoice.InvoiceDiscountPercent, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@invDiscAmt", Convert.ToDouble(invoice.InvoiceDiscountAmount, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@paidSvc", Convert.ToDouble(invoice.PaidServiceAmount, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@taxTot", Convert.ToDouble(invoice.TaxTotal, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@grandTot", Convert.ToDouble(invoice.GrandTotal, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@paid", Convert.ToDouble(invoice.AmountPaid, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@bal", Convert.ToDouble(invoice.BalanceDue, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@pmode", string.IsNullOrWhiteSpace(invoice.PaymentMode) ? "Cash" : invoice.PaymentMode);
                        cmd.Parameters.AddWithValue("@notes", (invoice.Notes ?? string.Empty).Trim());
                        cmd.Parameters.AddWithValue("@pos", string.IsNullOrWhiteSpace(invoice.PlaceOfSupply) ? settings.BusinessStateCodeAndName : invoice.PlaceOfSupply.Trim());
                        cmd.Parameters.AddWithValue("@interState", invoice.IsInterState ? 1 : 0);
                        cmd.Parameters.AddWithValue("@billType", (int)invoice.BillType);
                        cmd.Parameters.AddWithValue("@status", (int)invoice.Status);
                        cmd.Parameters.AddWithValue("@now", nowUtc);
                        cmd.Parameters.AddWithValue("@showPay", invoice.ShowPaymentOnBill.HasValue ? (object)(invoice.ShowPaymentOnBill.Value ? 1 : 0) : DBNull.Value);
                        cmd.Parameters.AddWithValue("@svcTaxRate", Convert.ToDouble(invoice.PaidServiceTaxRate, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@svcTaxAmt", Convert.ToDouble(invoice.PaidServiceTaxAmount, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@roundOff", Convert.ToDouble(invoice.RoundOffAmount, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@isRcm", invoice.IsReverseCharge ? 1 : 0);
                        cmd.Parameters.AddWithValue("@jobCard", (invoice.JobCardNumber ?? string.Empty).Trim());
                        cmd.Parameters.AddWithValue("@chassis", (invoice.ChassisOrEngineNumber ?? string.Empty).Trim().ToUpperInvariant());
                        cmd.Parameters.AddWithValue("@nextSvc", (invoice.NextServiceDue ?? string.Empty).Trim());
                        cmd.Parameters.AddWithValue("@insShip", (invoice.InsuranceOrShipToDetails ?? string.Empty).Trim());

                        invoice.InvoiceId = Convert.ToInt64(cmd.ExecuteScalar());
                    }

                    InsertInvoiceItems(conn, tx, invoice, settings, nowUtc);

                    if (invoice.AmountPaid > 0m)
                    {
                        using (var payCmd = new SQLiteCommand(@"
                            INSERT INTO Payments (InvoiceId, PaymentDate, Amount, PaymentMode, Reference)
                            VALUES (@invId, @pdate, @amt, @mode, 'At billing');", conn, tx))
                        {
                            payCmd.Parameters.AddWithValue("@invId", invoice.InvoiceId);
                            payCmd.Parameters.AddWithValue("@pdate", nowUtc);
                            payCmd.Parameters.AddWithValue("@amt", Convert.ToDouble(invoice.AmountPaid, CultureInfo.InvariantCulture));
                            payCmd.Parameters.AddWithValue("@mode", string.IsNullOrWhiteSpace(invoice.PaymentMode) ? "Cash" : invoice.PaymentMode);
                            payCmd.ExecuteNonQuery();
                        }
                    }

                    if (!usedCustomNumber && !isPastYearAutoNumber)
                    {
                        if (isGst)
                        {
                            UpsertSetting(conn, tx, nameof(BusinessSettings.NextGstInvoiceSequence), (currentSeq + 1).ToString(CultureInfo.InvariantCulture));
                            UpsertSetting(conn, tx, nameof(BusinessSettings.LastGstFinancialYearStart), fyStart.ToString(CultureInfo.InvariantCulture));
                            settings.NextGstInvoiceSequence = currentSeq + 1;
                            settings.LastGstFinancialYearStart = fyStart;
                        }
                        else
                        {
                            UpsertSetting(conn, tx, nameof(BusinessSettings.NextInvoiceSequence), (currentSeq + 1).ToString(CultureInfo.InvariantCulture));
                            UpsertSetting(conn, tx, nameof(BusinessSettings.LastFinancialYearStart), fyStart.ToString(CultureInfo.InvariantCulture));
                            settings.NextInvoiceSequence = currentSeq + 1;
                            settings.LastFinancialYearStart = fyStart;
                        }
                    }

                    AuditRepository.Log(conn, tx, "CreateInvoice", "Invoice", invoice.InvoiceNumber,
                        $"Variant={invoice.BillType}, Total={invoice.GrandTotal:0.00}, Items={invoice.Items.Count}", actingUser);

                    tx.Commit();
                }
            }

            return invoice;
        }

        public Invoice UpdateInvoice(Invoice invoice, BusinessSettings settings, string actingUser = "Operator")
        {
            if (invoice == null) throw new ArgumentNullException(nameof(invoice));
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (invoice.InvoiceId <= 0) throw new ArgumentException("Invalid invoice ID for update.");
            if (invoice.Items == null || invoice.Items.Count == 0)
                throw new InvalidOperationException("Cannot save an invoice without at least one line item.");
            if (string.IsNullOrWhiteSpace(invoice.CustomerNameSnapshot))
                throw new InvalidOperationException("Customer name is required.");
            if (invoice.InvoiceDate == default(DateTime))
                invoice.InvoiceDate = DateTime.Now;

            var nowUtc = DateTime.UtcNow.ToString("o");
            var normPhone = NormalizationHelper.NormalizePhone(invoice.CustomerPhoneSnapshot);
            var normVehicle = NormalizationHelper.NormalizeVehicleRegistration(invoice.VehicleNumberSnapshot);

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                {
                    string existingNumber;
                    InvoiceStatus existingStatus;
                    using (var chk = new SQLiteCommand("SELECT InvoiceNumber, Status FROM Invoices WHERE InvoiceId = @id;", conn, tx))
                    {
                        chk.Parameters.AddWithValue("@id", invoice.InvoiceId);
                        using (var r = chk.ExecuteReader())
                        {
                            if (!r.Read()) throw new InvalidOperationException("Invoice not found.");
                            existingNumber = r.GetString(0);
                            existingStatus = (InvoiceStatus)r.GetInt32(1);
                        }
                    }

                    if (existingStatus == InvoiceStatus.Cancelled)
                        throw new InvalidOperationException("Cannot edit a cancelled bill. Uncancel it first.");

                    invoice.InvoiceNumber = existingNumber;

                    // Same transaction as the edit: the old version is kept if and only if the edit succeeds.
                    ArchiveCurrentVersion(conn, tx, invoice.InvoiceId, nowUtc, actingUser);

                    if (settings.EnableStockTracking)
                    {
                        using (var oldCmd = new SQLiteCommand("SELECT ItemId, Quantity FROM InvoiceItems WHERE InvoiceId = @id AND ItemId IS NOT NULL;", conn, tx))
                        {
                            oldCmd.Parameters.AddWithValue("@id", invoice.InvoiceId);
                            using (var r = oldCmd.ExecuteReader())
                            {
                                while (r.Read())
                                {
                                    var itemId = r.GetInt64(0);
                                    var qty = Convert.ToDecimal(r.GetDouble(1), CultureInfo.InvariantCulture);
                                    AdjustItemStock(conn, tx, itemId, qty, nowUtc);
                                }
                            }
                        }
                    }

                    invoice.CustomerId = FindOrCreateCustomer(conn, tx, invoice, normPhone, nowUtc);
                    if (!string.IsNullOrWhiteSpace(normVehicle))
                    {
                        EnsureVehicleExists(conn, tx, invoice.CustomerId, invoice.VehicleNumberSnapshot.Trim(), normVehicle, invoice.VehicleNameSnapshot);
                    }

                    using (var cmd = new SQLiteCommand(@"
                        UPDATE Invoices SET
                            InvoiceDate = @date,
                            CustomerId = @cid,
                            CustomerNameSnapshot = @cname,
                            CustomerPhoneSnapshot = @cphone,
                            NormalizedPhoneSnapshot = @nphone,
                            CustomerAddressSnapshot = @caddr,
                            CustomerGstinSnapshot = @cgstin,
                            VehicleNumberSnapshot = @veh,
                            NormalizedVehicleSnapshot = @nveh,
                            VehicleNameSnapshot = @vehName,
                            KilometersSnapshot = @kms,
                            Subtotal = @sub,
                            DiscountTotal = @discTot,
                            InvoiceDiscountPercent = @invDiscPct,
                            InvoiceDiscountAmount = @invDiscAmt,
                            PaidServiceAmount = @paidSvc,
                            TaxTotal = @taxTot,
                            GrandTotal = @grandTot,
                            AmountPaid = @paid,
                            BalanceDue = @bal,
                            PaymentMode = @pmode,
                            Notes = @notes,
                            PlaceOfSupply = @pos,
                            IsInterState = @interState,
                            BillType = @billType,
                            ShowPaymentOnBill = @showPay,
                            PaidServiceTaxRate = @svcTaxRate,
                            PaidServiceTaxAmount = @svcTaxAmt,
                            RoundOffAmount = @roundOff,
                            IsReverseCharge = @isRcm,
                            JobCardNumber = @jobCard,
                            ChassisOrEngineNumber = @chassis,
                            NextServiceDue = @nextSvc,
                            InsuranceOrShipToDetails = @insShip,
                            UpdatedAt = @now
                        WHERE InvoiceId = @id;", conn, tx))
                    {
                        cmd.Parameters.AddWithValue("@id", invoice.InvoiceId);
                        cmd.Parameters.AddWithValue("@date", invoice.InvoiceDate.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@cid", invoice.CustomerId.HasValue ? (object)invoice.CustomerId.Value : DBNull.Value);
                        cmd.Parameters.AddWithValue("@cname", invoice.CustomerNameSnapshot.Trim());
                        cmd.Parameters.AddWithValue("@cphone", (invoice.CustomerPhoneSnapshot ?? string.Empty).Trim());
                        cmd.Parameters.AddWithValue("@nphone", normPhone);
                        cmd.Parameters.AddWithValue("@caddr", (invoice.CustomerAddressSnapshot ?? string.Empty).Trim());
                        cmd.Parameters.AddWithValue("@cgstin", (invoice.CustomerGstinSnapshot ?? string.Empty).Trim().ToUpperInvariant());
                        cmd.Parameters.AddWithValue("@veh", (invoice.VehicleNumberSnapshot ?? string.Empty).Trim().ToUpperInvariant());
                        cmd.Parameters.AddWithValue("@nveh", normVehicle);
                        cmd.Parameters.AddWithValue("@vehName", (invoice.VehicleNameSnapshot ?? string.Empty).Trim());
                        cmd.Parameters.AddWithValue("@kms", (invoice.KilometersSnapshot ?? string.Empty).Trim());
                        cmd.Parameters.AddWithValue("@sub", Convert.ToDouble(invoice.Subtotal, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@discTot", Convert.ToDouble(invoice.DiscountTotal, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@invDiscPct", Convert.ToDouble(invoice.InvoiceDiscountPercent, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@invDiscAmt", Convert.ToDouble(invoice.InvoiceDiscountAmount, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@paidSvc", Convert.ToDouble(invoice.PaidServiceAmount, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@taxTot", Convert.ToDouble(invoice.TaxTotal, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@grandTot", Convert.ToDouble(invoice.GrandTotal, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@paid", Convert.ToDouble(invoice.AmountPaid, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@bal", Convert.ToDouble(invoice.BalanceDue, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@pmode", string.IsNullOrWhiteSpace(invoice.PaymentMode) ? "Cash" : invoice.PaymentMode);
                        cmd.Parameters.AddWithValue("@notes", (invoice.Notes ?? string.Empty).Trim());
                        cmd.Parameters.AddWithValue("@pos", string.IsNullOrWhiteSpace(invoice.PlaceOfSupply) ? settings.BusinessStateCodeAndName : invoice.PlaceOfSupply.Trim());
                        cmd.Parameters.AddWithValue("@interState", invoice.IsInterState ? 1 : 0);
                        cmd.Parameters.AddWithValue("@billType", (int)invoice.BillType);
                        cmd.Parameters.AddWithValue("@showPay", invoice.ShowPaymentOnBill.HasValue ? (object)(invoice.ShowPaymentOnBill.Value ? 1 : 0) : DBNull.Value);
                        cmd.Parameters.AddWithValue("@svcTaxRate", Convert.ToDouble(invoice.PaidServiceTaxRate, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@svcTaxAmt", Convert.ToDouble(invoice.PaidServiceTaxAmount, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@roundOff", Convert.ToDouble(invoice.RoundOffAmount, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@isRcm", invoice.IsReverseCharge ? 1 : 0);
                        cmd.Parameters.AddWithValue("@jobCard", (invoice.JobCardNumber ?? string.Empty).Trim());
                        cmd.Parameters.AddWithValue("@chassis", (invoice.ChassisOrEngineNumber ?? string.Empty).Trim().ToUpperInvariant());
                        cmd.Parameters.AddWithValue("@nextSvc", (invoice.NextServiceDue ?? string.Empty).Trim());
                        cmd.Parameters.AddWithValue("@insShip", (invoice.InsuranceOrShipToDetails ?? string.Empty).Trim());
                        cmd.Parameters.AddWithValue("@now", nowUtc);
                        cmd.ExecuteNonQuery();
                    }

                    using (var del = new SQLiteCommand("DELETE FROM InvoiceItems WHERE InvoiceId = @id;", conn, tx))
                    {
                        del.Parameters.AddWithValue("@id", invoice.InvoiceId);
                        del.ExecuteNonQuery();
                    }

                    InsertInvoiceItems(conn, tx, invoice, settings, nowUtc);

                    int payCount = 0;
                    using (var pCntCmd = new SQLiteCommand("SELECT COUNT(*) FROM Payments WHERE InvoiceId = @id;", conn, tx))
                    {
                        pCntCmd.Parameters.AddWithValue("@id", invoice.InvoiceId);
                        payCount = Convert.ToInt32(pCntCmd.ExecuteScalar());
                    }

                    var targetPaid = InvoiceCalculator.RoundCurrency(Math.Max(0m, Math.Min(invoice.AmountPaid, invoice.GrandTotal)));
                    var mode = string.IsNullOrWhiteSpace(invoice.PaymentMode) ? "Cash" : invoice.PaymentMode.Trim();

                    if (payCount >= 2)
                    {
                        var existingSum = PaymentRepository.GetSumPayments(conn, tx, invoice.InvoiceId);
                        if (existingSum > invoice.GrandTotal + 0.01m)
                        {
                            throw new InvalidOperationException(
                                $"Total received payments ({existingSum:0.00}) exceed the updated bill total ({invoice.GrandTotal:0.00}). Please adjust payments in Bill Details first.");
                        }
                        PaymentRepository.SyncInvoicePaymentTotals(conn, tx, invoice.InvoiceId, mode);
                    }
                    else
                    {
                        using (var delPay = new SQLiteCommand("DELETE FROM Payments WHERE InvoiceId = @id;", conn, tx))
                        {
                            delPay.Parameters.AddWithValue("@id", invoice.InvoiceId);
                            delPay.ExecuteNonQuery();
                        }

                        if (targetPaid > 0m)
                        {
                            using (var payCmd = new SQLiteCommand(@"
                                INSERT INTO Payments (InvoiceId, PaymentDate, Amount, PaymentMode, Reference)
                                VALUES (@invId, @pdate, @amt, @mode, 'At billing');", conn, tx))
                            {
                                payCmd.Parameters.AddWithValue("@invId", invoice.InvoiceId);
                                payCmd.Parameters.AddWithValue("@pdate", nowUtc);
                                payCmd.Parameters.AddWithValue("@amt", Convert.ToDouble(targetPaid, CultureInfo.InvariantCulture));
                                payCmd.Parameters.AddWithValue("@mode", mode);
                                payCmd.ExecuteNonQuery();
                            }
                        }

                        PaymentRepository.SyncInvoicePaymentTotals(conn, tx, invoice.InvoiceId, mode);
                    }

                    AuditRepository.Log(conn, tx, "EditInvoice", "Invoice", invoice.InvoiceNumber,
                        $"Variant={invoice.BillType}, Total={invoice.GrandTotal:0.00}, Items={invoice.Items.Count}", actingUser);

                    tx.Commit();
                }
            }

            return GetById(invoice.InvoiceId);
        }

        private static void InsertInvoiceItems(SQLiteConnection conn, SQLiteTransaction tx, Invoice invoice, BusinessSettings settings, string nowUtc)
        {
            using (var itemCmd = new SQLiteCommand(@"
                INSERT INTO InvoiceItems (
                    InvoiceId, ItemId, ItemCodeSnapshot, DescriptionSnapshot, HsnSacSnapshot,
                    Quantity, Unit, UnitPrice, DiscountPercent, DiscountAmount,
                    TaxRate, TaxAmount, LineTotal
                ) VALUES (
                    @invId, @itemId, @code, @desc, @hsn,
                    @qty, @unit, @price, @discPct, @discAmt,
                    @taxRate, @taxAmt, @lineTot
                );
                SELECT last_insert_rowid();", conn, tx))
            {
                foreach (var line in invoice.Items)
                {
                    itemCmd.Parameters.Clear();
                    itemCmd.Parameters.AddWithValue("@invId", invoice.InvoiceId);
                    itemCmd.Parameters.AddWithValue("@itemId", line.ItemId.HasValue ? (object)line.ItemId.Value : DBNull.Value);
                    itemCmd.Parameters.AddWithValue("@code", (line.ItemCodeSnapshot ?? string.Empty).Trim());
                    itemCmd.Parameters.AddWithValue("@desc", (line.DescriptionSnapshot ?? string.Empty).Trim());
                    itemCmd.Parameters.AddWithValue("@hsn", (line.HsnSacSnapshot ?? string.Empty).Trim());
                    itemCmd.Parameters.AddWithValue("@qty", Convert.ToDouble(line.Quantity, CultureInfo.InvariantCulture));
                    itemCmd.Parameters.AddWithValue("@unit", string.IsNullOrWhiteSpace(line.Unit) ? "Pcs" : line.Unit.Trim());
                    itemCmd.Parameters.AddWithValue("@price", Convert.ToDouble(line.UnitPrice, CultureInfo.InvariantCulture));
                    itemCmd.Parameters.AddWithValue("@discPct", Convert.ToDouble(line.DiscountPercent, CultureInfo.InvariantCulture));
                    itemCmd.Parameters.AddWithValue("@discAmt", Convert.ToDouble(line.DiscountAmount, CultureInfo.InvariantCulture));
                    itemCmd.Parameters.AddWithValue("@taxRate", Convert.ToDouble(line.TaxRate, CultureInfo.InvariantCulture));
                    itemCmd.Parameters.AddWithValue("@taxAmt", Convert.ToDouble(line.TaxAmount, CultureInfo.InvariantCulture));
                    itemCmd.Parameters.AddWithValue("@lineTot", Convert.ToDouble(line.LineTotal, CultureInfo.InvariantCulture));
                    line.InvoiceId = invoice.InvoiceId;
                    line.InvoiceItemId = Convert.ToInt64(itemCmd.ExecuteScalar());

                    if (settings.EnableStockTracking && line.ItemId.HasValue)
                    {
                        AdjustItemStock(conn, tx, line.ItemId.Value, -line.Quantity, nowUtc);
                    }
                }
            }
        }

        public Invoice GetById(long invoiceId)
        {
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                return LoadInvoice(conn, null, invoiceId);
            }
        }

        private static Invoice LoadInvoice(SQLiteConnection conn, SQLiteTransaction tx, long invoiceId)
        {
            Invoice invoice = null;
            using (var cmd = new SQLiteCommand($@"
                SELECT {InvoiceSelectColumns}
                FROM Invoices
                WHERE InvoiceId = @id;", conn, tx))
            {
                cmd.Parameters.AddWithValue("@id", invoiceId);
                using (var r = cmd.ExecuteReader())
                {
                    if (r.Read())
                    {
                        invoice = MapInvoice(r);
                    }
                }
            }

            if (invoice == null) return null;

            using (var cmd = new SQLiteCommand(@"
                SELECT InvoiceItemId, InvoiceId, ItemId, ItemCodeSnapshot, DescriptionSnapshot, HsnSacSnapshot,
                       Quantity, Unit, UnitPrice, DiscountPercent, DiscountAmount,
                       TaxRate, TaxAmount, LineTotal
                FROM InvoiceItems
                WHERE InvoiceId = @id
                ORDER BY InvoiceItemId ASC;", conn, tx))
            {
                cmd.Parameters.AddWithValue("@id", invoiceId);
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        invoice.Items.Add(new InvoiceItem
                        {
                            InvoiceItemId = r.GetInt64(0),
                            InvoiceId = r.GetInt64(1),
                            ItemId = r.IsDBNull(2) ? (long?)null : r.GetInt64(2),
                            ItemCodeSnapshot = r.GetString(3),
                            DescriptionSnapshot = r.GetString(4),
                            HsnSacSnapshot = r.GetString(5),
                            Quantity = Convert.ToDecimal(r.GetDouble(6), CultureInfo.InvariantCulture),
                            Unit = r.GetString(7),
                            UnitPrice = Convert.ToDecimal(r.GetDouble(8), CultureInfo.InvariantCulture),
                            DiscountPercent = Convert.ToDecimal(r.GetDouble(9), CultureInfo.InvariantCulture),
                            DiscountAmount = Convert.ToDecimal(r.GetDouble(10), CultureInfo.InvariantCulture),
                            TaxRate = Convert.ToDecimal(r.GetDouble(11), CultureInfo.InvariantCulture),
                            TaxAmount = Convert.ToDecimal(r.GetDouble(12), CultureInfo.InvariantCulture),
                            LineTotal = Convert.ToDecimal(r.GetDouble(13), CultureInfo.InvariantCulture)
                        });
                    }
                }
            }

            using (var pCmd = new SQLiteCommand(@"
                SELECT PaymentId, InvoiceId, PaymentDate, Amount, PaymentMode, Reference
                FROM Payments
                WHERE InvoiceId = @id
                ORDER BY PaymentId ASC;", conn, tx))
            {
                pCmd.Parameters.AddWithValue("@id", invoiceId);
                using (var r = pCmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        invoice.Payments.Add(new PaymentRecord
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

            return invoice;
        }

        public InvoiceHistoryPage SearchAndFilter(
            string query,
            InvoiceSearchType searchType,
            DateTime? fromDate,
            DateTime? toDate,
            PaymentStatusFilter paymentFilter = PaymentStatusFilter.All,
            int page = 1,
            int pageSize = 50,
            BillTypeFilter billTypeFilter = BillTypeFilter.All)
        {
            if (page < 1) page = 1;
            if (pageSize < 1) pageSize = 50;
            var offset = (page - 1) * pageSize;

            var trimmed = (query ?? string.Empty).Trim();
            var hasQuery = !string.IsNullOrEmpty(trimmed);
            var normPhone = NormalizationHelper.NormalizePhone(trimmed);
            var normVehicle = NormalizationHelper.NormalizeVehicleRegistration(trimmed);

            var fromStr = fromDate?.Date.ToString("yyyy-MM-dd 00:00:00", CultureInfo.InvariantCulture);
            var toStr = toDate?.Date.ToString("yyyy-MM-dd 23:59:59", CultureInfo.InvariantCulture);

            string paymentClause;
            switch (paymentFilter)
            {
                case PaymentStatusFilter.Paid:
                    paymentClause = "AND BalanceDue <= 0.009 AND Status <> 2";
                    break;
                case PaymentStatusFilter.Partial:
                    paymentClause = "AND AmountPaid > 0.009 AND BalanceDue > 0.009 AND Status <> 2";
                    break;
                case PaymentStatusFilter.Unpaid:
                    paymentClause = "AND AmountPaid <= 0.009 AND BalanceDue > 0.009 AND Status <> 2";
                    break;
                case PaymentStatusFilter.Pending:
                    paymentClause = "AND BalanceDue > 0.009 AND Status <> 2";
                    break;
                default:
                    paymentClause = string.Empty;
                    break;
            }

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

            string queryClause = string.Empty;
            if (hasQuery)
            {
                switch (searchType)
                {
                    case InvoiceSearchType.InvoiceNumber:
                        queryClause = "AND (InvoiceNumber = @exact COLLATE NOCASE OR InvoiceNumber LIKE @like)";
                        break;
                    case InvoiceSearchType.VehicleNumber:
                        queryClause = "AND ((@hasVeh = 1 AND NormalizedVehicleSnapshot LIKE @vehLike) OR VehicleNumberSnapshot LIKE @like OR VehicleNameSnapshot LIKE @like)";
                        break;
                    case InvoiceSearchType.PhoneNumber:
                        queryClause = "AND ((@hasPhone = 1 AND NormalizedPhoneSnapshot LIKE @phoneLike) OR CustomerPhoneSnapshot LIKE @like)";
                        break;
                    case InvoiceSearchType.CustomerName:
                        queryClause = "AND CustomerNameSnapshot LIKE @like";
                        break;
                    default:
                        queryClause = @"AND (
                            InvoiceNumber = @exact COLLATE NOCASE
                            OR InvoiceNumber LIKE @like
                            OR CustomerNameSnapshot LIKE @like
                            OR CustomerPhoneSnapshot LIKE @like
                            OR VehicleNumberSnapshot LIKE @like
                            OR VehicleNameSnapshot LIKE @like
                            OR (@hasPhone = 1 AND NormalizedPhoneSnapshot LIKE @phoneLike)
                            OR (@hasVeh = 1 AND NormalizedVehicleSnapshot LIKE @vehLike))";
                        break;
                }
            }

            var result = new InvoiceHistoryPage();
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var countCmd = new SQLiteCommand($@"
                    SELECT COUNT(1)
                    FROM Invoices
                    WHERE (@from IS NULL OR InvoiceDate >= @from)
                      AND (@to IS NULL OR InvoiceDate <= @to)
                      {paymentClause}
                      {billTypeClause}
                      {queryClause};", conn))
                {
                    BindSearchAndFilterParams(countCmd, fromStr, toStr, trimmed, normPhone, normVehicle);
                    result.TotalCount = Convert.ToInt32(countCmd.ExecuteScalar());
                }

                using (var cmd = new SQLiteCommand($@"
                    SELECT {InvoiceSelectColumns}
                    FROM Invoices
                    WHERE (@from IS NULL OR InvoiceDate >= @from)
                      AND (@to IS NULL OR InvoiceDate <= @to)
                      {paymentClause}
                      {billTypeClause}
                      {queryClause}
                    ORDER BY InvoiceDate DESC, InvoiceId DESC
                    LIMIT @limit OFFSET @offset;", conn))
                {
                    BindSearchAndFilterParams(cmd, fromStr, toStr, trimmed, normPhone, normVehicle);
                    cmd.Parameters.AddWithValue("@limit", pageSize);
                    cmd.Parameters.AddWithValue("@offset", offset);

                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            result.Items.Add(MapInvoice(r));
                        }
                    }
                }
            }
            return result;
        }

        private static void BindSearchAndFilterParams(SQLiteCommand cmd, string fromStr, string toStr, string trimmed, string normPhone, string normVehicle)
        {
            cmd.Parameters.AddWithValue("@from", (object)fromStr ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@to", (object)toStr ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@exact", trimmed);
            cmd.Parameters.AddWithValue("@like", $"%{trimmed}%");
            cmd.Parameters.AddWithValue("@hasPhone", string.IsNullOrEmpty(normPhone) ? 0 : 1);
            cmd.Parameters.AddWithValue("@phoneLike", $"%{normPhone}%");
            cmd.Parameters.AddWithValue("@hasVeh", string.IsNullOrEmpty(normVehicle) ? 0 : 1);
            cmd.Parameters.AddWithValue("@vehLike", $"%{normVehicle}%");
        }

        public InvoiceHistoryPage GetHistory(DateTime? fromDate, DateTime? toDate, int page = 1, int pageSize = 50, PaymentStatusFilter paymentFilter = PaymentStatusFilter.All)
        {
            if (page < 1) page = 1;
            if (pageSize < 1) pageSize = 50;
            var offset = (page - 1) * pageSize;

            var fromStr = fromDate?.Date.ToString("yyyy-MM-dd 00:00:00", CultureInfo.InvariantCulture);
            var toStr = toDate?.Date.ToString("yyyy-MM-dd 23:59:59", CultureInfo.InvariantCulture);

            string paymentClause;
            switch (paymentFilter)
            {
                case PaymentStatusFilter.Paid:
                    paymentClause = "AND BalanceDue <= 0.009 AND Status <> 2";
                    break;
                case PaymentStatusFilter.Partial:
                    paymentClause = "AND AmountPaid > 0.009 AND BalanceDue > 0.009 AND Status <> 2";
                    break;
                case PaymentStatusFilter.Unpaid:
                    paymentClause = "AND AmountPaid <= 0.009 AND BalanceDue > 0.009 AND Status <> 2";
                    break;
                case PaymentStatusFilter.Pending:
                    paymentClause = "AND BalanceDue > 0.009 AND Status <> 2";
                    break;
                default:
                    paymentClause = string.Empty;
                    break;
            }

            var result = new InvoiceHistoryPage();
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var countCmd = new SQLiteCommand($@"
                    SELECT COUNT(1)
                    FROM Invoices
                    WHERE (@from IS NULL OR InvoiceDate >= @from)
                      AND (@to IS NULL OR InvoiceDate <= @to)
                      {paymentClause};", conn))
                {
                    countCmd.Parameters.AddWithValue("@from", (object)fromStr ?? DBNull.Value);
                    countCmd.Parameters.AddWithValue("@to", (object)toStr ?? DBNull.Value);
                    result.TotalCount = Convert.ToInt32(countCmd.ExecuteScalar());
                }

                using (var cmd = new SQLiteCommand($@"
                    SELECT {InvoiceSelectColumns}
                    FROM Invoices
                    WHERE (@from IS NULL OR InvoiceDate >= @from)
                      AND (@to IS NULL OR InvoiceDate <= @to)
                      {paymentClause}
                    ORDER BY InvoiceDate DESC, InvoiceId DESC
                    LIMIT @limit OFFSET @offset;", conn))
                {
                    cmd.Parameters.AddWithValue("@from", (object)fromStr ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@to", (object)toStr ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@limit", pageSize);
                    cmd.Parameters.AddWithValue("@offset", offset);

                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            result.Items.Add(MapInvoice(r));
                        }
                    }
                }
            }
            return result;
        }

        public List<Invoice> Search(string query, InvoiceSearchType searchType, int limit = 100)
        {
            var list = new List<Invoice>();
            var trimmed = (query ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(trimmed)) return list;

            var normPhone = NormalizationHelper.NormalizePhone(trimmed);
            var normVehicle = NormalizationHelper.NormalizeVehicleRegistration(trimmed);

            string whereClause;
            switch (searchType)
            {
                case InvoiceSearchType.InvoiceNumber:
                    whereClause = "InvoiceNumber = @exact COLLATE NOCASE";
                    break;
                case InvoiceSearchType.VehicleNumber:
                    whereClause = "(@hasVeh = 1 AND NormalizedVehicleSnapshot LIKE @vehLike) OR VehicleNumberSnapshot LIKE @like";
                    break;
                case InvoiceSearchType.PhoneNumber:
                    whereClause = "(@hasPhone = 1 AND NormalizedPhoneSnapshot LIKE @phoneLike) OR CustomerPhoneSnapshot LIKE @like";
                    break;
                case InvoiceSearchType.CustomerName:
                    whereClause = "CustomerNameSnapshot LIKE @like";
                    break;
                default:
                    whereClause = @"
                        InvoiceNumber = @exact COLLATE NOCASE
                        OR InvoiceNumber LIKE @like
                        OR CustomerNameSnapshot LIKE @like
                        OR CustomerPhoneSnapshot LIKE @like
                        OR VehicleNumberSnapshot LIKE @like
                        OR (@hasPhone = 1 AND NormalizedPhoneSnapshot LIKE @phoneLike)
                        OR (@hasVeh = 1 AND NormalizedVehicleSnapshot LIKE @vehLike)";
                    break;
            }

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var cmd = new SQLiteCommand($@"
                    SELECT {InvoiceSelectColumns}
                    FROM Invoices
                    WHERE {whereClause}
                    ORDER BY InvoiceDate DESC, InvoiceId DESC
                    LIMIT @limit;", conn))
                {
                    cmd.Parameters.AddWithValue("@exact", trimmed);
                    cmd.Parameters.AddWithValue("@like", $"%{trimmed}%");
                    cmd.Parameters.AddWithValue("@hasPhone", string.IsNullOrEmpty(normPhone) ? 0 : 1);
                    cmd.Parameters.AddWithValue("@phoneLike", $"%{normPhone}%");
                    cmd.Parameters.AddWithValue("@hasVeh", string.IsNullOrEmpty(normVehicle) ? 0 : 1);
                    cmd.Parameters.AddWithValue("@vehLike", $"%{normVehicle}%");
                    cmd.Parameters.AddWithValue("@limit", limit);

                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            list.Add(MapInvoice(r));
                        }
                    }
                }
            }

            return list;
        }

        public DashboardSummary GetDashboardSummary(BusinessSettings settings)
        {
            var todayStart = DateTime.Today.ToString("yyyy-MM-dd 00:00:00", CultureInfo.InvariantCulture);
            var todayEnd = DateTime.Today.ToString("yyyy-MM-dd 23:59:59", CultureInfo.InvariantCulture);

            var summary = new DashboardSummary
            {
                LastBackupTimestamp = settings?.LastBackupTimestamp ?? string.Empty,
                LastBackupStatus = settings?.LastBackupStatus ?? "Never backed up"
            };

            try
            {
                using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(@"
                        SELECT COUNT(1), IFNULL(SUM(GrandTotal), 0)
                        FROM Invoices
                        WHERE InvoiceDate >= @s AND InvoiceDate <= @e AND Status <> 2;", conn))
                    {
                        cmd.Parameters.AddWithValue("@s", todayStart);
                        cmd.Parameters.AddWithValue("@e", todayEnd);
                        using (var r = cmd.ExecuteReader())
                        {
                            if (r.Read())
                            {
                                summary.TodayInvoiceCount = r.GetInt32(0);
                                summary.TodayBilledTotal = Convert.ToDecimal(r.GetDouble(1), CultureInfo.InvariantCulture);
                            }
                        }
                    }

                    using (var cmd = new SQLiteCommand(@"
                        SELECT COUNT(1), IFNULL(SUM(BalanceDue), 0)
                        FROM Invoices
                        WHERE BalanceDue > 0.009 AND Status <> 2;", conn))
                    {
                        using (var r = cmd.ExecuteReader())
                        {
                            if (r.Read())
                            {
                                summary.PendingInvoiceCount = r.GetInt32(0);
                                summary.PendingTotalAmount = Convert.ToDecimal(r.GetDouble(1), CultureInfo.InvariantCulture);
                            }
                        }
                    }

                    using (var cmd = new SQLiteCommand("SELECT COUNT(1) FROM Invoices WHERE Status <> 2;", conn))
                    {
                        summary.TotalInvoiceCount = Convert.ToInt32(cmd.ExecuteScalar());
                    }

                    using (var cmd = new SQLiteCommand("SELECT InvoiceNumber FROM Invoices ORDER BY InvoiceId DESC LIMIT 1;", conn))
                    {
                        var latest = cmd.ExecuteScalar();
                        summary.LatestInvoiceNumber = latest != null && latest != DBNull.Value ? Convert.ToString(latest) : "-";
                    }

                    using (var cmd = new SQLiteCommand("SELECT COUNT(1) FROM Items WHERE IsActive = 1;", conn))
                    {
                        summary.ActiveItemCount = Convert.ToInt32(cmd.ExecuteScalar());
                    }

                    using (var cmd = new SQLiteCommand(
                        "SELECT COUNT(1) FROM Items WHERE IsActive = 1 AND StockQuantity IS NOT NULL AND LowStockThreshold IS NOT NULL AND StockQuantity <= LowStockThreshold;", conn))
                    {
                        summary.LowStockItemCount = Convert.ToInt32(cmd.ExecuteScalar());
                    }
                }
                summary.DatabaseHealthy = true;
            }
            catch
            {
                summary.DatabaseHealthy = false;
            }

            return summary;
        }

        public void CancelInvoice(long invoiceId, string reason, bool restoreStock, string actingUser = "Operator")
        {
            if (string.IsNullOrWhiteSpace(reason))
                throw new ArgumentException("A cancellation reason is required.");

            var invoice = GetById(invoiceId);
            if (invoice == null) throw new InvalidOperationException("Invoice not found.");
            if (invoice.Status == InvoiceStatus.Cancelled)
                throw new InvalidOperationException("Invoice is already cancelled.");

            var nowUtc = DateTime.UtcNow.ToString("o");
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                {
                    using (var cmd = new SQLiteCommand(@"
                        UPDATE Invoices
                        SET Status = @status, CancellationReason = @reason, UpdatedAt = @now
                        WHERE InvoiceId = @id;", conn, tx))
                    {
                        cmd.Parameters.AddWithValue("@status", (int)InvoiceStatus.Cancelled);
                        cmd.Parameters.AddWithValue("@reason", reason.Trim());
                        cmd.Parameters.AddWithValue("@now", nowUtc);
                        cmd.Parameters.AddWithValue("@id", invoiceId);
                        cmd.ExecuteNonQuery();
                    }

                    if (restoreStock)
                    {
                        foreach (var line in invoice.Items)
                        {
                            if (line.ItemId.HasValue)
                                AdjustItemStock(conn, tx, line.ItemId.Value, line.Quantity, nowUtc);
                        }
                    }

                    AuditRepository.Log(conn, tx, "CancelInvoice", "Invoice", invoice.InvoiceNumber,
                        $"Reason={reason.Trim()}, RestoreStock={restoreStock}", actingUser);
                    tx.Commit();
                }
            }
        }

        public void UncancelInvoice(long invoiceId, bool deductStock, string actingUser = "Operator")
        {
            var invoice = GetById(invoiceId);
            if (invoice == null) throw new InvalidOperationException("Invoice not found.");
            if (invoice.Status != InvoiceStatus.Cancelled)
                throw new InvalidOperationException("Invoice is not cancelled.");

            var nowUtc = DateTime.UtcNow.ToString("o");
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                {
                    using (var cmd = new SQLiteCommand(@"
                        UPDATE Invoices
                        SET Status = @status, CancellationReason = '', UpdatedAt = @now
                        WHERE InvoiceId = @id;", conn, tx))
                    {
                        cmd.Parameters.AddWithValue("@status", (int)InvoiceStatus.Final);
                        cmd.Parameters.AddWithValue("@now", nowUtc);
                        cmd.Parameters.AddWithValue("@id", invoiceId);
                        cmd.ExecuteNonQuery();
                    }

                    if (deductStock)
                    {
                        foreach (var line in invoice.Items)
                        {
                            if (line.ItemId.HasValue)
                                AdjustItemStock(conn, tx, line.ItemId.Value, -line.Quantity, nowUtc);
                        }
                    }

                    AuditRepository.Log(conn, tx, "UncancelInvoice", "Invoice", invoice.InvoiceNumber,
                        $"Restored bill {invoice.InvoiceNumber}, DeductStock={deductStock}", actingUser);
                    tx.Commit();
                }
            }
        }

        /// <summary>Earlier versions of a bill, newest first. The live Invoices row is always the current version.</summary>
        public List<InvoiceVersion> GetVersions(long invoiceId)
        {
            var list = new List<InvoiceVersion>();
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var cmd = new SQLiteCommand(@"
                    SELECT VersionId, InvoiceId, VersionNumber, ReplacedAt, ReplacedBy, SnapshotXml
                    FROM InvoiceVersions
                    WHERE InvoiceId = @id
                    ORDER BY VersionNumber DESC;", conn))
                {
                    cmd.Parameters.AddWithValue("@id", invoiceId);
                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            list.Add(new InvoiceVersion
                            {
                                VersionId = r.GetInt64(0),
                                InvoiceId = r.GetInt64(1),
                                VersionNumber = r.GetInt32(2),
                                ReplacedAt = DateTime.Parse(r.GetString(3), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                                ReplacedBy = r.GetString(4),
                                Snapshot = InvoiceSnapshotSerializer.Deserialize(r.GetString(5))
                            });
                        }
                    }
                }
            }
            return list;
        }

        private static void ArchiveCurrentVersion(SQLiteConnection conn, SQLiteTransaction tx, long invoiceId, string nowUtc, string actingUser)
        {
            var current = LoadInvoice(conn, tx, invoiceId);
            using (var cmd = new SQLiteCommand(@"
                INSERT INTO InvoiceVersions (InvoiceId, VersionNumber, ReplacedAt, ReplacedBy, SnapshotXml)
                VALUES (@id, (SELECT IFNULL(MAX(VersionNumber), 0) + 1 FROM InvoiceVersions WHERE InvoiceId = @id), @now, @user, @xml);", conn, tx))
            {
                cmd.Parameters.AddWithValue("@id", invoiceId);
                cmd.Parameters.AddWithValue("@now", nowUtc);
                cmd.Parameters.AddWithValue("@user", actingUser ?? string.Empty);
                cmd.Parameters.AddWithValue("@xml", InvoiceSnapshotSerializer.Serialize(current));
                cmd.ExecuteNonQuery();
            }
        }

        public CreditNote IssueCreditNote(long invoiceId, decimal amount, string reason, string actingUser = "Operator")
        {
            if (amount <= 0m) throw new ArgumentException("Credit note amount must be greater than zero.");
            if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("Reason is required.");

            var invoice = GetById(invoiceId);
            if (invoice == null) throw new InvalidOperationException("Original invoice not found.");

            var cn = new CreditNote
            {
                OriginalInvoiceId = invoice.InvoiceId,
                OriginalInvoiceNumber = invoice.InvoiceNumber,
                IssueDate = DateTime.Now,
                Amount = InvoiceCalculator.RoundCurrency(amount),
                Reason = reason.Trim(),
                IssuedBy = actingUser ?? "Operator"
            };

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                {
                    int nextSeq;
                    using (var seqCmd = new SQLiteCommand("SELECT IFNULL(MAX(CreditNoteId), 0) + 1 FROM CreditNotes;", conn, tx))
                    {
                        nextSeq = Convert.ToInt32(seqCmd.ExecuteScalar());
                    }
                    cn.CreditNoteNumber = $"CN-{nextSeq:0000}";

                    using (var insCmd = new SQLiteCommand(@"
                        INSERT INTO CreditNotes (CreditNoteNumber, OriginalInvoiceId, OriginalInvoiceNumber, IssueDate, Amount, Reason, IssuedBy)
                        VALUES (@num, @origId, @origNum, @date, @amt, @reason, @user);
                        SELECT last_insert_rowid();", conn, tx))
                    {
                        insCmd.Parameters.AddWithValue("@num", cn.CreditNoteNumber);
                        insCmd.Parameters.AddWithValue("@origId", cn.OriginalInvoiceId);
                        insCmd.Parameters.AddWithValue("@origNum", cn.OriginalInvoiceNumber);
                        insCmd.Parameters.AddWithValue("@date", cn.IssueDate.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                        insCmd.Parameters.AddWithValue("@amt", Convert.ToDouble(cn.Amount, CultureInfo.InvariantCulture));
                        insCmd.Parameters.AddWithValue("@reason", cn.Reason);
                        insCmd.Parameters.AddWithValue("@user", cn.IssuedBy);
                        cn.CreditNoteId = Convert.ToInt64(insCmd.ExecuteScalar());
                    }

                    AuditRepository.Log(conn, tx, "IssueCreditNote", "CreditNote", cn.CreditNoteNumber,
                        $"Invoice={cn.OriginalInvoiceNumber}, Amount={cn.Amount:0.00}, Reason={cn.Reason}", actingUser);
                    tx.Commit();
                }
            }

            return cn;
        }

        public List<CreditNote> GetCreditNotesForInvoice(long invoiceId)
        {
            var list = new List<CreditNote>();
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var cmd = new SQLiteCommand(@"
                    SELECT CreditNoteId, CreditNoteNumber, OriginalInvoiceId, OriginalInvoiceNumber, IssueDate, Amount, Reason, IssuedBy
                    FROM CreditNotes
                    WHERE OriginalInvoiceId = @id
                    ORDER BY CreditNoteId DESC;", conn))
                {
                    cmd.Parameters.AddWithValue("@id", invoiceId);
                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            list.Add(new CreditNote
                            {
                                CreditNoteId = r.GetInt64(0),
                                CreditNoteNumber = r.GetString(1),
                                OriginalInvoiceId = r.GetInt64(2),
                                OriginalInvoiceNumber = r.GetString(3),
                                IssueDate = DateTime.ParseExact(r.GetString(4), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                                Amount = Convert.ToDecimal(r.GetDouble(5), CultureInfo.InvariantCulture),
                                Reason = r.GetString(6),
                                IssuedBy = r.GetString(7)
                            });
                        }
                    }
                }
            }
            return list;
        }

        private static void AdjustItemStock(SQLiteConnection conn, SQLiteTransaction tx, long itemId, decimal delta, string nowUtc)
        {
            using (var cmd = new SQLiteCommand(@"
                UPDATE Items
                SET StockQuantity = StockQuantity + @delta, UpdatedAt = @now
                WHERE ItemId = @id AND StockQuantity IS NOT NULL;", conn, tx))
            {
                cmd.Parameters.AddWithValue("@delta", Convert.ToDouble(delta, CultureInfo.InvariantCulture));
                cmd.Parameters.AddWithValue("@now", nowUtc);
                cmd.Parameters.AddWithValue("@id", itemId);
                cmd.ExecuteNonQuery();
            }
        }

        private static string FormatGstInvoiceNumber(string prefix, int fyStart, int seq, bool includeFinancialYear)
        {
            if (includeFinancialYear)
            {
                var nextShort = (fyStart + 1) % 100;
                return $"{prefix}/{fyStart % 100:00}-{nextShort:00}/{seq:0000}";
            }
            return $"{prefix}/{seq:0000}";
        }

        private static string FormatInvoiceNumber(string prefix, int fyStart, int seq, bool includeFinancialYear)
        {
            var seqText = seq >= 10000 ? seq.ToString(CultureInfo.InvariantCulture) : seq.ToString("0000", CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(prefix))
            {
                if (includeFinancialYear)
                {
                    var nextShort = (fyStart + 1) % 100;
                    return $"{fyStart % 100:00}{nextShort:00}-{seqText}";
                }
                return seqText;
            }

            if (includeFinancialYear)
            {
                var nextShort = (fyStart + 1) % 100;
                return $"{prefix}-{fyStart % 100:00}{nextShort:00}-{seqText}";
            }
            return $"{prefix}-{seqText}";
        }

        private static bool InvoiceNumberExists(SQLiteConnection conn, SQLiteTransaction tx, string invoiceNumber)
        {
            using (var cmd = new SQLiteCommand("SELECT COUNT(1) FROM Invoices WHERE InvoiceNumber = @num COLLATE NOCASE;", conn, tx))
            {
                cmd.Parameters.AddWithValue("@num", invoiceNumber);
                return Convert.ToInt64(cmd.ExecuteScalar()) > 0;
            }
        }

        private static long? FindOrCreateCustomer(SQLiteConnection conn, SQLiteTransaction tx, Invoice invoice, string normPhone, string nowUtc)
        {
            if (!string.IsNullOrEmpty(normPhone))
            {
                using (var findCmd = new SQLiteCommand("SELECT CustomerId FROM Customers WHERE NormalizedPhone = @p LIMIT 1;", conn, tx))
                {
                    findCmd.Parameters.AddWithValue("@p", normPhone);
                    var existing = findCmd.ExecuteScalar();
                    if (existing != null && existing != DBNull.Value)
                        return Convert.ToInt64(existing);
                }
            }

            var isGstCust = invoice.BillType == BillType.TaxInvoice && !string.IsNullOrWhiteSpace(invoice.CustomerGstinSnapshot);
            using (var insertCmd = new SQLiteCommand(@"
                INSERT INTO Customers (Name, Phone, NormalizedPhone, Address, GSTIN, IsGstCustomer, CreatedAt)
                VALUES (@name, @phone, @nphone, @addr, @gstin, @isGst, @now);
                SELECT last_insert_rowid();", conn, tx))
            {
                insertCmd.Parameters.AddWithValue("@name", invoice.CustomerNameSnapshot.Trim());
                insertCmd.Parameters.AddWithValue("@phone", (invoice.CustomerPhoneSnapshot ?? string.Empty).Trim());
                insertCmd.Parameters.AddWithValue("@nphone", normPhone);
                insertCmd.Parameters.AddWithValue("@addr", (invoice.CustomerAddressSnapshot ?? string.Empty).Trim());
                insertCmd.Parameters.AddWithValue("@gstin", isGstCust ? (object)invoice.CustomerGstinSnapshot.Trim().ToUpperInvariant() : DBNull.Value);
                insertCmd.Parameters.AddWithValue("@isGst", isGstCust ? 1 : 0);
                insertCmd.Parameters.AddWithValue("@now", nowUtc);
                return Convert.ToInt64(insertCmd.ExecuteScalar());
            }
        }

        private static void EnsureVehicleExists(SQLiteConnection conn, SQLiteTransaction tx, long? customerId, string registration, string normRegistration, string makeModel)
        {
            using (var findCmd = new SQLiteCommand("SELECT VehicleId FROM Vehicles WHERE NormalizedRegistration = @reg LIMIT 1;", conn, tx))
            {
                findCmd.Parameters.AddWithValue("@reg", normRegistration);
                var existing = findCmd.ExecuteScalar();
                if (existing != null && existing != DBNull.Value) return;
            }

            using (var insertCmd = new SQLiteCommand(@"
                INSERT INTO Vehicles (CustomerId, RegistrationNumber, NormalizedRegistration, MakeModel)
                VALUES (@cid, @reg, @nreg, @model);", conn, tx))
            {
                insertCmd.Parameters.AddWithValue("@cid", customerId.HasValue ? (object)customerId.Value : DBNull.Value);
                insertCmd.Parameters.AddWithValue("@reg", registration.ToUpperInvariant());
                insertCmd.Parameters.AddWithValue("@nreg", normRegistration);
                insertCmd.Parameters.AddWithValue("@model", string.IsNullOrWhiteSpace(makeModel) ? (object)DBNull.Value : makeModel.Trim());
                insertCmd.ExecuteNonQuery();
            }
        }

        private static int GetIntSetting(SQLiteConnection conn, SQLiteTransaction tx, string key, int fallback)
        {
            using (var cmd = new SQLiteCommand("SELECT SettingValue FROM AppSettings WHERE SettingKey = @k;", conn, tx))
            {
                cmd.Parameters.AddWithValue("@k", key);
                var val = cmd.ExecuteScalar();
                if (val != null && val != DBNull.Value && int.TryParse(Convert.ToString(val), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
                    return parsed;
                return fallback;
            }
        }

        private static string GetStringSetting(SQLiteConnection conn, SQLiteTransaction tx, string key, string fallback)
        {
            using (var cmd = new SQLiteCommand("SELECT SettingValue FROM AppSettings WHERE SettingKey = @k;", conn, tx))
            {
                cmd.Parameters.AddWithValue("@k", key);
                var val = cmd.ExecuteScalar();
                return val != null && val != DBNull.Value ? Convert.ToString(val) : fallback;
            }
        }

        private static void UpsertSetting(SQLiteConnection conn, SQLiteTransaction tx, string key, string value)
        {
            using (var cmd = new SQLiteCommand(@"
                INSERT INTO AppSettings (SettingKey, SettingValue)
                VALUES (@k, @v)
                ON CONFLICT(SettingKey) DO UPDATE SET SettingValue = excluded.SettingValue;", conn, tx))
            {
                cmd.Parameters.AddWithValue("@k", key);
                cmd.Parameters.AddWithValue("@v", value ?? string.Empty);
                cmd.ExecuteNonQuery();
            }
        }

        private static Invoice MapInvoice(SQLiteDataReader r)
        {
            return new Invoice
            {
                InvoiceId = r.GetInt64(0),
                InvoiceNumber = r.GetString(1),
                InvoiceDate = DateTime.ParseExact(r.GetString(2), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                CustomerId = r.IsDBNull(3) ? (long?)null : r.GetInt64(3),
                CustomerNameSnapshot = r.GetString(4),
                CustomerPhoneSnapshot = r.GetString(5),
                NormalizedPhoneSnapshot = r.GetString(6),
                CustomerAddressSnapshot = r.GetString(7),
                CustomerGstinSnapshot = r.GetString(8),
                VehicleNumberSnapshot = r.GetString(9),
                NormalizedVehicleSnapshot = r.GetString(10),
                VehicleNameSnapshot = r.GetString(11),
                KilometersSnapshot = r.GetString(12),
                Subtotal = Convert.ToDecimal(r.GetDouble(13), CultureInfo.InvariantCulture),
                DiscountTotal = Convert.ToDecimal(r.GetDouble(14), CultureInfo.InvariantCulture),
                InvoiceDiscountPercent = Convert.ToDecimal(r.GetDouble(15), CultureInfo.InvariantCulture),
                InvoiceDiscountAmount = Convert.ToDecimal(r.GetDouble(16), CultureInfo.InvariantCulture),
                PaidServiceAmount = Convert.ToDecimal(r.GetDouble(17), CultureInfo.InvariantCulture),
                TaxTotal = Convert.ToDecimal(r.GetDouble(18), CultureInfo.InvariantCulture),
                GrandTotal = Convert.ToDecimal(r.GetDouble(19), CultureInfo.InvariantCulture),
                AmountPaid = Convert.ToDecimal(r.GetDouble(20), CultureInfo.InvariantCulture),
                BalanceDue = Convert.ToDecimal(r.GetDouble(21), CultureInfo.InvariantCulture),
                PaymentMode = r.GetString(22),
                Notes = r.GetString(23),
                PlaceOfSupply = r.GetString(24),
                IsInterState = r.GetInt32(25) == 1,
                BillType = (BillType)r.GetInt32(26),
                Status = (InvoiceStatus)r.GetInt32(27),
                CreatedAt = DateTime.Parse(r.GetString(28), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                UpdatedAt = DateTime.Parse(r.GetString(29), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                ShowPaymentOnBill = r.FieldCount > 30 && !r.IsDBNull(30) ? (bool?)(r.GetInt32(30) == 1) : null,
                PaidServiceTaxRate = r.FieldCount > 31 && !r.IsDBNull(31) ? Convert.ToDecimal(r.GetDouble(31), CultureInfo.InvariantCulture) : 0m,
                PaidServiceTaxAmount = r.FieldCount > 32 && !r.IsDBNull(32) ? Convert.ToDecimal(r.GetDouble(32), CultureInfo.InvariantCulture) : 0m,
                RoundOffAmount = r.FieldCount > 33 && !r.IsDBNull(33) ? Convert.ToDecimal(r.GetDouble(33), CultureInfo.InvariantCulture) : 0m,
                IsReverseCharge = r.FieldCount > 34 && !r.IsDBNull(34) && r.GetInt32(34) == 1,
                JobCardNumber = r.FieldCount > 35 && !r.IsDBNull(35) ? r.GetString(35) : string.Empty,
                ChassisOrEngineNumber = r.FieldCount > 36 && !r.IsDBNull(36) ? r.GetString(36) : string.Empty,
                NextServiceDue = r.FieldCount > 37 && !r.IsDBNull(37) ? r.GetString(37) : string.Empty,
                InsuranceOrShipToDetails = r.FieldCount > 38 && !r.IsDBNull(38) ? r.GetString(38) : string.Empty
            };
        }
    }
}
