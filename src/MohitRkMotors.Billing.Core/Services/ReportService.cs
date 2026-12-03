using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using MiniExcelLibs;
using MohitRkMotors.Billing.Core.Data;
using MohitRkMotors.Billing.Core.Models;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace MohitRkMotors.Billing.Core.Services
{
    public class ReportService
    {
        private readonly AppPaths _paths;

        public ReportService(AppPaths paths)
        {
            _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        }

        public SalesReportData GenerateSalesReport(DateTime fromDate, DateTime toDate)
        {
            var fromStr = fromDate.Date.ToString("yyyy-MM-dd 00:00:00", CultureInfo.InvariantCulture);
            var toStr = toDate.Date.ToString("yyyy-MM-dd 23:59:59", CultureInfo.InvariantCulture);

            var report = new SalesReportData
            {
                FromDate = fromDate.Date,
                ToDate = toDate.Date
            };

            var taxGroups = new Dictionary<decimal, TaxReportRow>();
            var itemGroups = new Dictionary<string, ItemSalesRow>(StringComparer.OrdinalIgnoreCase);

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var cmd = new SQLiteCommand(@"
                    SELECT InvoiceId, InvoiceNumber, InvoiceDate, CustomerNameSnapshot, CustomerPhoneSnapshot,
                           CustomerGstinSnapshot, PlaceOfSupply, IsInterState,
                           VehicleNumberSnapshot, VehicleNameSnapshot, Subtotal, DiscountTotal,
                           PaidServiceAmount, TaxTotal, GrandTotal,
                           AmountPaid, BalanceDue, BillType, Status,
                           IFNULL(PaidServiceTaxRate, 0), IFNULL(PaidServiceTaxAmount, 0), IFNULL(RoundOffAmount, 0)
                    FROM Invoices
                    WHERE InvoiceDate >= @from AND InvoiceDate <= @to
                    ORDER BY InvoiceDate DESC, InvoiceId DESC;", conn))
                {
                    cmd.Parameters.AddWithValue("@from", fromStr);
                    cmd.Parameters.AddWithValue("@to", toStr);

                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            var inv = new Invoice
                            {
                                InvoiceId = r.GetInt64(0),
                                InvoiceNumber = r.GetString(1),
                                InvoiceDate = DateTime.ParseExact(r.GetString(2), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                                CustomerNameSnapshot = r.GetString(3),
                                CustomerPhoneSnapshot = r.GetString(4),
                                CustomerGstinSnapshot = r.GetString(5),
                                PlaceOfSupply = r.GetString(6),
                                IsInterState = r.GetInt32(7) == 1,
                                VehicleNumberSnapshot = r.GetString(8),
                                VehicleNameSnapshot = r.GetString(9),
                                Subtotal = Convert.ToDecimal(r.GetDouble(10), CultureInfo.InvariantCulture),
                                DiscountTotal = Convert.ToDecimal(r.GetDouble(11), CultureInfo.InvariantCulture),
                                PaidServiceAmount = Convert.ToDecimal(r.GetDouble(12), CultureInfo.InvariantCulture),
                                TaxTotal = Convert.ToDecimal(r.GetDouble(13), CultureInfo.InvariantCulture),
                                GrandTotal = Convert.ToDecimal(r.GetDouble(14), CultureInfo.InvariantCulture),
                                AmountPaid = Convert.ToDecimal(r.GetDouble(15), CultureInfo.InvariantCulture),
                                BalanceDue = Convert.ToDecimal(r.GetDouble(16), CultureInfo.InvariantCulture),
                                BillType = (BillType)r.GetInt32(17),
                                Status = (InvoiceStatus)r.GetInt32(18)
                            };

                            report.Invoices.Add(inv);
                            if (inv.Status == InvoiceStatus.Cancelled)
                            {
                                report.CancelledCount++;
                                continue;
                            }

                            report.TotalBills++;
                            if (inv.BillType == BillType.Estimate)
                            {
                                report.EstimateCount++;
                                report.EstimateTotal += inv.GrandTotal;
                            }
                            else
                            {
                                report.TaxInvoiceCount++;
                                report.TaxInvoiceTotal += inv.GrandTotal;
                            }

                            report.PaidServiceTotal += inv.PaidServiceAmount;
                            report.TaxTotal += inv.TaxTotal;
                            report.GrandTotal += inv.GrandTotal;
                            report.TotalCollected += inv.AmountPaid;
                            report.TotalOutstanding += inv.BalanceDue;
                        }
                    }
                }

                // GST Tax Slab Summary strictly includes ONLY GST Tax Invoices (BillType = 1), NEVER Kachha/Estimate bills
                using (var taxCmd = new SQLiteCommand(@"
                    SELECT ii.TaxRate, ii.TaxAmount, ii.LineTotal
                    FROM InvoiceItems ii
                    INNER JOIN Invoices i ON i.InvoiceId = ii.InvoiceId
                    WHERE i.InvoiceDate >= @from AND i.InvoiceDate <= @to AND i.Status <> 2 AND i.BillType = 1;", conn))
                {
                    taxCmd.Parameters.AddWithValue("@from", fromStr);
                    taxCmd.Parameters.AddWithValue("@to", toStr);
                    using (var r = taxCmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            var taxRate = Convert.ToDecimal(r.GetDouble(0), CultureInfo.InvariantCulture);
                            var taxAmt = Convert.ToDecimal(r.GetDouble(1), CultureInfo.InvariantCulture);
                            var lineTot = Convert.ToDecimal(r.GetDouble(2), CultureInfo.InvariantCulture);

                            if (!taxGroups.TryGetValue(taxRate, out var taxRow))
                            {
                                taxRow = new TaxReportRow { TaxRate = taxRate };
                                taxGroups[taxRate] = taxRow;
                            }
                            taxRow.TaxableAmount += Math.Max(0m, lineTot - taxAmt);
                            taxRow.TotalTax += taxAmt;
                            taxRow.CgstAmount = Math.Round(taxRow.TotalTax / 2m, 2, MidpointRounding.AwayFromZero);
                            taxRow.SgstAmount = taxRow.TotalTax - taxRow.CgstAmount;
                            taxRow.GrossTotal += lineTot;
                        }
                    }
                }

                // Item-wise sales across all active bills
                using (var itemCmd = new SQLiteCommand(@"
                    SELECT ii.ItemCodeSnapshot, ii.DescriptionSnapshot, ii.Quantity, ii.LineTotal
                    FROM InvoiceItems ii
                    INNER JOIN Invoices i ON i.InvoiceId = ii.InvoiceId
                    WHERE i.InvoiceDate >= @from AND i.InvoiceDate <= @to AND i.Status <> 2;", conn))
                {
                    itemCmd.Parameters.AddWithValue("@from", fromStr);
                    itemCmd.Parameters.AddWithValue("@to", toStr);
                    using (var r = itemCmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            var code = r.GetString(0);
                            var desc = r.GetString(1);
                            var qty = Convert.ToDecimal(r.GetDouble(2), CultureInfo.InvariantCulture);
                            var lineTot = Convert.ToDecimal(r.GetDouble(3), CultureInfo.InvariantCulture);

                            var itemKey = $"{code}|{desc}";
                            if (!itemGroups.TryGetValue(itemKey, out var itemRow))
                            {
                                itemRow = new ItemSalesRow { ItemCode = code, Description = desc };
                                itemGroups[itemKey] = itemRow;
                            }
                            itemRow.QuantitySold += qty;
                            itemRow.TotalRevenue += lineTot;
                        }
                    }
                }

                // HSN/SAC summary strictly for active GST Tax Invoices (BillType = 1), NEVER Kachha bills
                report.HsnBreakdown = LoadHsnSummary(conn, fromStr, toStr);
            }

            report.TaxBreakdown = taxGroups.Values.OrderBy(t => t.TaxRate).ToList();
            report.ItemBreakdown = itemGroups.Values.OrderByDescending(i => i.TotalRevenue).ToList();
            return report;
        }

        public CaGstReportData GenerateCaGstReport(DateTime fromDate, DateTime toDate)
        {
            var fromStr = fromDate.Date.ToString("yyyy-MM-dd 00:00:00", CultureInfo.InvariantCulture);
            var toStr = toDate.Date.ToString("yyyy-MM-dd 23:59:59", CultureInfo.InvariantCulture);

            var ca = new CaGstReportData
            {
                FromDate = fromDate.Date,
                ToDate = toDate.Date
            };

            var b2bMap = new Dictionary<string, CaB2bRow>(StringComparer.OrdinalIgnoreCase);
            var b2csMap = new Dictionary<string, CaB2cOtherRow>(StringComparer.OrdinalIgnoreCase);
            var rateMap = new Dictionary<decimal, TaxReportRow>();

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();

                // 1. Fetch strictly GST Tax Invoices (BillType = 1)
                using (var cmd = new SQLiteCommand(@"
                    SELECT InvoiceId, InvoiceNumber, InvoiceDate, CustomerNameSnapshot, CustomerPhoneSnapshot,
                           CustomerGstinSnapshot, PlaceOfSupply, IsInterState,
                           VehicleNumberSnapshot, VehicleNameSnapshot, Subtotal, DiscountTotal,
                           PaidServiceAmount, TaxTotal, GrandTotal,
                           AmountPaid, BalanceDue, BillType, Status,
                           IFNULL(PaidServiceTaxRate, 0), IFNULL(PaidServiceTaxAmount, 0), IFNULL(RoundOffAmount, 0)
                    FROM Invoices
                    WHERE InvoiceDate >= @from AND InvoiceDate <= @to AND BillType = 1
                    ORDER BY InvoiceDate ASC, InvoiceId ASC;", conn))
                {
                    cmd.Parameters.AddWithValue("@from", fromStr);
                    cmd.Parameters.AddWithValue("@to", toStr);

                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            var inv = new Invoice
                            {
                                InvoiceId = r.GetInt64(0),
                                InvoiceNumber = r.GetString(1),
                                InvoiceDate = DateTime.ParseExact(r.GetString(2), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                                CustomerNameSnapshot = r.GetString(3),
                                CustomerPhoneSnapshot = r.GetString(4),
                                CustomerGstinSnapshot = r.GetString(5),
                                PlaceOfSupply = r.GetString(6),
                                IsInterState = r.GetInt32(7) == 1,
                                VehicleNumberSnapshot = r.GetString(8),
                                VehicleNameSnapshot = r.GetString(9),
                                Subtotal = Convert.ToDecimal(r.GetDouble(10), CultureInfo.InvariantCulture),
                                DiscountTotal = Convert.ToDecimal(r.GetDouble(11), CultureInfo.InvariantCulture),
                                PaidServiceAmount = Convert.ToDecimal(r.GetDouble(12), CultureInfo.InvariantCulture),
                                TaxTotal = Convert.ToDecimal(r.GetDouble(13), CultureInfo.InvariantCulture),
                                GrandTotal = Convert.ToDecimal(r.GetDouble(14), CultureInfo.InvariantCulture),
                                AmountPaid = Convert.ToDecimal(r.GetDouble(15), CultureInfo.InvariantCulture),
                                BalanceDue = Convert.ToDecimal(r.GetDouble(16), CultureInfo.InvariantCulture),
                                BillType = (BillType)r.GetInt32(17),
                                Status = (InvoiceStatus)r.GetInt32(18),
                                PaidServiceTaxRate = Convert.ToDecimal(r.GetDouble(19), CultureInfo.InvariantCulture),
                                PaidServiceTaxAmount = Convert.ToDecimal(r.GetDouble(20), CultureInfo.InvariantCulture),
                                RoundOffAmount = Convert.ToDecimal(r.GetDouble(21), CultureInfo.InvariantCulture)
                            };

                            ca.GstInvoices.Add(inv);
                            if (inv.Status == InvoiceStatus.Cancelled)
                            {
                                ca.CancelledGstInvoiceCount++;
                                continue;
                            }

                            ca.ActiveGstInvoiceCount++;
                            var svcTaxable = inv.PaidServiceAmount > 0m
                                ? (inv.PaidServiceTaxRate > 0m && inv.PaidServiceTaxAmount > 0m
                                    ? Math.Round(inv.PaidServiceTaxAmount / (inv.PaidServiceTaxRate / 100m), 2, MidpointRounding.AwayFromZero)
                                    : inv.PaidServiceAmount)
                                : 0m;
                            var taxable = Math.Max(0m, inv.GrandTotal - inv.RoundOffAmount - inv.TaxTotal);
                            var igst = inv.IsInterState ? inv.TaxTotal : 0m;
                            var cgst = inv.IsInterState ? 0m : Math.Round(inv.TaxTotal / 2m, 2, MidpointRounding.AwayFromZero);
                            var sgst = inv.IsInterState ? 0m : inv.TaxTotal - cgst;

                            ca.TotalTaxableValue += taxable;
                            ca.TotalIgst += igst;
                            ca.TotalCgst += cgst;
                            ca.TotalSgst += sgst;
                            ca.TotalTax += inv.TaxTotal;
                            ca.TotalInvoiceValue += inv.GrandTotal;

                            if (inv.PaidServiceAmount > 0m)
                            {
                                var svcRate = inv.PaidServiceTaxRate;
                                var svcTax = inv.PaidServiceTaxAmount;
                                var svcIgst = inv.IsInterState ? svcTax : 0m;
                                var svcCgst = inv.IsInterState ? 0m : Math.Round(svcTax / 2m, 2, MidpointRounding.AwayFromZero);
                                var svcSgst = inv.IsInterState ? 0m : svcTax - svcCgst;
                                var svcPos = string.IsNullOrWhiteSpace(inv.PlaceOfSupply) ? "08-Rajasthan" : inv.PlaceOfSupply;
                                var svcLineTot = svcTaxable + svcTax;

                                if (!rateMap.TryGetValue(svcRate, out var svcRateRow))
                                {
                                    svcRateRow = new TaxReportRow { TaxRate = svcRate };
                                    rateMap[svcRate] = svcRateRow;
                                }
                                svcRateRow.TaxableAmount += svcTaxable;
                                svcRateRow.CgstAmount += svcCgst;
                                svcRateRow.SgstAmount += svcSgst;
                                svcRateRow.TotalTax += svcTax;
                                svcRateRow.GrossTotal += svcLineTot;

                                if (!string.IsNullOrEmpty(inv.CustomerGstinSnapshot?.Trim()))
                                {
                                    var b2bKey = $"{inv.InvoiceId}|{svcRate:0.##}";
                                    if (!b2bMap.TryGetValue(b2bKey, out var b2bRow))
                                    {
                                        b2bRow = new CaB2bRow
                                        {
                                            RecipientGstin = inv.CustomerGstinSnapshot.Trim(),
                                            ReceiverName = inv.CustomerNameSnapshot,
                                            InvoiceNumber = inv.InvoiceNumber,
                                            InvoiceDate = inv.InvoiceDate,
                                            InvoiceValue = inv.GrandTotal,
                                            PlaceOfSupply = svcPos,
                                            TaxRate = svcRate
                                        };
                                        b2bMap[b2bKey] = b2bRow;
                                    }
                                    b2bRow.TaxableValue += svcTaxable;
                                    b2bRow.IgstAmount += svcIgst;
                                    b2bRow.CgstAmount += svcCgst;
                                    b2bRow.SgstAmount += svcSgst;
                                }
                                else if (!(inv.IsInterState && inv.GrandTotal > 100000m))
                                {
                                    var b2csKey = $"{svcPos}|{svcRate:0.##}";
                                    if (!b2csMap.TryGetValue(b2csKey, out var b2csRow))
                                    {
                                        b2csRow = new CaB2cOtherRow
                                        {
                                            PlaceOfSupply = svcPos,
                                            TaxRate = svcRate
                                        };
                                        b2csMap[b2csKey] = b2csRow;
                                    }
                                    b2csRow.TaxableValue += svcTaxable;
                                    b2csRow.IgstAmount += svcIgst;
                                    b2csRow.CgstAmount += svcCgst;
                                    b2csRow.SgstAmount += svcSgst;
                                    b2csRow.GrossValue += svcLineTot;
                                }
                            }

                            if (string.IsNullOrWhiteSpace(inv.CustomerGstinSnapshot) && inv.IsInterState && inv.GrandTotal > 100000m)
                            {
                                ca.B2cLargeInvoices.Add(inv);
                            }
                        }
                    }
                }

                if (ca.GstInvoices.Count > 0)
                {
                    ca.FirstInvoiceNumber = ca.GstInvoices.First().InvoiceNumber;
                    ca.LastInvoiceNumber = ca.GstInvoices.Last().InvoiceNumber;
                }

                // 2. Line-item level aggregation for B2B (Table 4), B2CS (Table 7), and GSTR-3B Rate Summary
                using (var itemCmd = new SQLiteCommand(@"
                    SELECT i.InvoiceId, i.InvoiceNumber, i.InvoiceDate, i.CustomerNameSnapshot, i.CustomerGstinSnapshot,
                           i.PlaceOfSupply, i.IsInterState, i.GrandTotal,
                           ii.TaxRate, ii.TaxAmount, ii.LineTotal
                    FROM InvoiceItems ii
                    INNER JOIN Invoices i ON i.InvoiceId = ii.InvoiceId
                    WHERE i.InvoiceDate >= @from AND i.InvoiceDate <= @to AND i.Status <> 2 AND i.BillType = 1;", conn))
                {
                    itemCmd.Parameters.AddWithValue("@from", fromStr);
                    itemCmd.Parameters.AddWithValue("@to", toStr);

                    using (var r = itemCmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            var invId = r.GetInt64(0);
                            var invNo = r.GetString(1);
                            var invDate = DateTime.ParseExact(r.GetString(2), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                            var custName = r.GetString(3);
                            var custGstin = r.GetString(4)?.Trim() ?? string.Empty;
                            var pos = string.IsNullOrWhiteSpace(r.GetString(5)) ? "08-Rajasthan" : r.GetString(5);
                            var isInter = r.GetInt32(6) == 1;
                            var grandTot = Convert.ToDecimal(r.GetDouble(7), CultureInfo.InvariantCulture);
                            var rate = Convert.ToDecimal(r.GetDouble(8), CultureInfo.InvariantCulture);
                            var taxAmt = Convert.ToDecimal(r.GetDouble(9), CultureInfo.InvariantCulture);
                            var lineTot = Convert.ToDecimal(r.GetDouble(10), CultureInfo.InvariantCulture);
                            var taxable = Math.Max(0m, lineTot - taxAmt);

                            var igst = isInter ? taxAmt : 0m;
                            var cgst = isInter ? 0m : Math.Round(taxAmt / 2m, 2, MidpointRounding.AwayFromZero);
                            var sgst = isInter ? 0m : taxAmt - cgst;

                            // GSTR-3B rate summary
                            if (!rateMap.TryGetValue(rate, out var rateRow))
                            {
                                rateRow = new TaxReportRow { TaxRate = rate };
                                rateMap[rate] = rateRow;
                            }
                            rateRow.TaxableAmount += taxable;
                            rateRow.CgstAmount += cgst;
                            rateRow.SgstAmount += sgst;
                            rateRow.TotalTax += taxAmt;
                            rateRow.GrossTotal += lineTot;

                            if (!string.IsNullOrEmpty(custGstin))
                            {
                                var key = $"{invId}|{rate:0.##}";
                                if (!b2bMap.TryGetValue(key, out var b2b))
                                {
                                    b2b = new CaB2bRow
                                    {
                                        RecipientGstin = custGstin,
                                        ReceiverName = custName,
                                        InvoiceNumber = invNo,
                                        InvoiceDate = invDate,
                                        InvoiceValue = grandTot,
                                        PlaceOfSupply = pos,
                                        TaxRate = rate
                                    };
                                    b2bMap[key] = b2b;
                                }
                                b2b.TaxableValue += taxable;
                                b2b.IgstAmount += igst;
                                b2b.CgstAmount += cgst;
                                b2b.SgstAmount += sgst;
                            }
                            else if (!(isInter && grandTot > 100000m))
                            {
                                var key = $"{pos}|{rate:0.##}";
                                if (!b2csMap.TryGetValue(key, out var b2cs))
                                {
                                    b2cs = new CaB2cOtherRow
                                    {
                                        PlaceOfSupply = pos,
                                        TaxRate = rate
                                    };
                                    b2csMap[key] = b2cs;
                                }
                                b2cs.TaxableValue += taxable;
                                b2cs.IgstAmount += igst;
                                b2cs.CgstAmount += cgst;
                                b2cs.SgstAmount += sgst;
                                b2cs.GrossValue += lineTot;
                            }
                        }
                    }
                }

                // 3. HSN Summary (Table 12)
                ca.HsnSummaryRows = LoadHsnSummary(conn, fromStr, toStr);

                // 4. Credit Notes issued against GST invoices
                using (var cnCmd = new SQLiteCommand(@"
                    SELECT cn.CreditNoteNumber, cn.IssueDate, cn.OriginalInvoiceNumber,
                           i.CustomerGstinSnapshot, i.CustomerNameSnapshot, i.PlaceOfSupply,
                           cn.Amount, cn.Reason
                    FROM CreditNotes cn
                    INNER JOIN Invoices i ON i.InvoiceId = cn.OriginalInvoiceId
                    WHERE cn.IssueDate >= @from AND cn.IssueDate <= @to AND i.BillType = 1
                    ORDER BY cn.CreditNoteId ASC;", conn))
                {
                    cnCmd.Parameters.AddWithValue("@from", fromStr);
                    cnCmd.Parameters.AddWithValue("@to", toStr);
                    using (var r = cnCmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            ca.CreditNotes.Add(new CaCreditNoteRow
                            {
                                CreditNoteNumber = r.GetString(0),
                                IssueDate = DateTime.ParseExact(r.GetString(1), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                                OriginalInvoiceNumber = r.GetString(2),
                                RecipientGstin = r.GetString(3),
                                CustomerName = r.GetString(4),
                                PlaceOfSupply = r.GetString(5),
                                Amount = Convert.ToDecimal(r.GetDouble(6), CultureInfo.InvariantCulture),
                                Reason = r.GetString(7)
                            });
                        }
                    }
                }
            }

            ca.B2bRows = b2bMap.Values.OrderBy(b => b.InvoiceDate).ThenBy(b => b.InvoiceNumber).ToList();
            ca.B2cOtherRows = b2csMap.Values.OrderBy(b => b.PlaceOfSupply).ThenBy(b => b.TaxRate).ToList();
            ca.Gstr3bRateRows = rateMap.Values.OrderBy(r => r.TaxRate).ToList();
            return ca;
        }

        private static List<HsnSummaryRow> LoadHsnSummary(SQLiteConnection conn, string fromStr, string toStr)
        {
            var hsnMap = new Dictionary<string, HsnSummaryRow>(StringComparer.OrdinalIgnoreCase);
            using (var cmd = new SQLiteCommand(@"
                SELECT i.CustomerGstinSnapshot, i.IsInterState,
                       ii.HsnSacSnapshot, ii.DescriptionSnapshot, ii.Unit,
                       ii.Quantity, ii.TaxRate, ii.TaxAmount, ii.LineTotal
                FROM InvoiceItems ii
                INNER JOIN Invoices i ON i.InvoiceId = ii.InvoiceId
                WHERE i.InvoiceDate >= @from AND i.InvoiceDate <= @to AND i.Status <> 2 AND i.BillType = 1;", conn))
            {
                cmd.Parameters.AddWithValue("@from", fromStr);
                cmd.Parameters.AddWithValue("@to", toStr);
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        var scope = string.IsNullOrWhiteSpace(r.GetString(0)) ? "B2C" : "B2B";
                        var isInter = r.GetInt32(1) == 1;
                        var hsn = string.IsNullOrWhiteSpace(r.GetString(2)) ? "UNSPECIFIED" : r.GetString(2).Trim();
                        var desc = r.GetString(3);
                        var uqc = MapToUqc(r.GetString(4));
                        var qty = Convert.ToDecimal(r.GetDouble(5), CultureInfo.InvariantCulture);
                        var rate = Convert.ToDecimal(r.GetDouble(6), CultureInfo.InvariantCulture);
                        var taxAmt = Convert.ToDecimal(r.GetDouble(7), CultureInfo.InvariantCulture);
                        var lineTot = Convert.ToDecimal(r.GetDouble(8), CultureInfo.InvariantCulture);
                        var taxable = Math.Max(0m, lineTot - taxAmt);

                        var igst = isInter ? taxAmt : 0m;
                        var cgst = isInter ? 0m : Math.Round(taxAmt / 2m, 2, MidpointRounding.AwayFromZero);
                        var sgst = isInter ? 0m : taxAmt - cgst;

                        var key = $"{scope}|{hsn}|{uqc}|{rate:0.##}";
                        if (!hsnMap.TryGetValue(key, out var row))
                        {
                            row = new HsnSummaryRow
                            {
                                SupplyScope = scope,
                                HsnSacCode = hsn,
                                Description = desc,
                                Uqc = uqc,
                                TaxRate = rate
                            };
                            hsnMap[key] = row;
                        }
                        row.TotalQuantity += qty;
                        row.TotalValue += lineTot;
                        row.TaxableValue += taxable;
                        row.IgstAmount += igst;
                        row.CgstAmount += cgst;
                        row.SgstAmount += sgst;
                    }
                }
            }

            return hsnMap.Values
                .Concat(LoadPaidServiceHsnRows(conn, fromStr, toStr))
                .GroupBy(r => $"{r.SupplyScope}|{r.HsnSacCode}|{r.Uqc}|{r.TaxRate:0.##}", StringComparer.OrdinalIgnoreCase)
                .Select(g => new HsnSummaryRow
                {
                    SupplyScope = g.First().SupplyScope,
                    HsnSacCode = g.First().HsnSacCode,
                    Description = g.First().Description,
                    Uqc = g.First().Uqc,
                    TaxRate = g.First().TaxRate,
                    TotalQuantity = g.Sum(x => x.TotalQuantity),
                    TotalValue = g.Sum(x => x.TotalValue),
                    TaxableValue = g.Sum(x => x.TaxableValue),
                    IgstAmount = g.Sum(x => x.IgstAmount),
                    CgstAmount = g.Sum(x => x.CgstAmount),
                    SgstAmount = g.Sum(x => x.SgstAmount)
                })
                .OrderBy(h => h.SupplyScope)
                .ThenBy(h => h.HsnSacCode)
                .ThenBy(h => h.TaxRate)
                .ToList();
        }

        private static IEnumerable<HsnSummaryRow> LoadPaidServiceHsnRows(SQLiteConnection conn, string fromStr, string toStr)
        {
            var svcSac = "9987";
            using (var sacCmd = new SQLiteCommand("SELECT SettingValue FROM AppSettings WHERE SettingKey = 'DefaultServiceSacCode';", conn))
            {
                var sVal = Convert.ToString(sacCmd.ExecuteScalar());
                if (!string.IsNullOrWhiteSpace(sVal)) svcSac = sVal.Trim();
            }

            var list = new List<HsnSummaryRow>();
            using (var cmd = new SQLiteCommand(@"
                SELECT CustomerGstinSnapshot, IsInterState, PaidServiceAmount,
                       IFNULL(PaidServiceTaxRate, 0), IFNULL(PaidServiceTaxAmount, 0)
                FROM Invoices
                WHERE InvoiceDate >= @from AND InvoiceDate <= @to AND Status <> 2 AND BillType = 1 AND PaidServiceAmount > 0;", conn))
            {
                cmd.Parameters.AddWithValue("@from", fromStr);
                cmd.Parameters.AddWithValue("@to", toStr);
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        var scope = string.IsNullOrWhiteSpace(r.GetString(0)) ? "B2C" : "B2B";
                        var isInter = r.GetInt32(1) == 1;
                        var amt = Convert.ToDecimal(r.GetDouble(2), CultureInfo.InvariantCulture);
                        var rate = Convert.ToDecimal(r.GetDouble(3), CultureInfo.InvariantCulture);
                        var taxAmt = Convert.ToDecimal(r.GetDouble(4), CultureInfo.InvariantCulture);
                        var taxable = rate > 0m && taxAmt > 0m
                            ? Math.Round(taxAmt / (rate / 100m), 2, MidpointRounding.AwayFromZero)
                            : amt;

                        var igst = isInter ? taxAmt : 0m;
                        var cgst = isInter ? 0m : Math.Round(taxAmt / 2m, 2, MidpointRounding.AwayFromZero);
                        var sgst = isInter ? 0m : taxAmt - cgst;

                        list.Add(new HsnSummaryRow
                        {
                            SupplyScope = scope,
                            HsnSacCode = svcSac,
                            Description = "Service / Labour Charges",
                            Uqc = "OTH-OTHERS",
                            TaxRate = rate,
                            TotalQuantity = 1m,
                            TotalValue = taxable + taxAmt,
                            TaxableValue = taxable,
                            IgstAmount = igst,
                            CgstAmount = cgst,
                            SgstAmount = sgst
                        });
                    }
                }
            }
            return list;
        }

        private static string MapToUqc(string unit)
        {
            var u = (unit ?? string.Empty).Trim().ToUpperInvariant();
            switch (u)
            {
                case "PCS":
                case "PC":
                case "P":
                    return "PCS-PIECES";
                case "NOS":
                case "NO":
                    return "NOS-NUMBERS";
                case "SET":
                case "SETS":
                    return "SET-SETS";
                case "PAIR":
                case "PRS":
                    return "PRS-PAIRS";
                case "LTR":
                case "L":
                case "LITRE":
                    return "LTR-LITRES";
                case "BTL":
                case "BOTTLE":
                    return "BTL-BOTTLES";
                case "CAN":
                case "CANS":
                    return "CAN-CANS";
                case "BOX":
                    return "BOX-BOXES";
                case "KG":
                case "KGS":
                    return "KGS-KILOGRAMS";
                default:
                    return "OTH-OTHERS";
            }
        }

        public void ExportSalesReportToExcel(SalesReportData report, string outputPath)
        {
            if (report == null) throw new ArgumentNullException(nameof(report));
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));

            var sheets = new Dictionary<string, object>
            {
                ["GST Invoices (Pakka)"] = report.Invoices.Where(i => i.BillType == BillType.TaxInvoice).Select(i => new
                {
                    InvoiceNumber = i.InvoiceNumber,
                    Status = i.Status.ToString(),
                    Date = i.InvoiceDate.ToString("dd-MM-yyyy HH:mm"),
                    Customer = i.CustomerNameSnapshot,
                    CustomerGSTIN = i.CustomerGstinSnapshot,
                    PlaceOfSupply = i.PlaceOfSupply,
                    SupplyType = i.IsInterState ? "Inter-State (IGST)" : "Intra-State (CGST+SGST)",
                    Phone = i.CustomerPhoneSnapshot,
                    VehicleNo = i.VehicleNumberSnapshot,
                    VehicleName = i.VehicleNameSnapshot,
                    TaxableValue = i.Subtotal - i.DiscountTotal,
                    PaidService = i.PaidServiceAmount,
                    CGST = i.IsInterState ? 0m : Math.Round(i.TaxTotal / 2m, 2, MidpointRounding.AwayFromZero),
                    SGST = i.IsInterState ? 0m : i.TaxTotal - Math.Round(i.TaxTotal / 2m, 2, MidpointRounding.AwayFromZero),
                    IGST = i.IsInterState ? i.TaxTotal : 0m,
                    TotalTax = i.TaxTotal,
                    GrandTotal = i.GrandTotal,
                    Paid = i.AmountPaid,
                    Balance = i.BalanceDue
                }),
                ["Kachha Bills (Estimate)"] = report.Invoices.Where(i => i.BillType == BillType.Estimate).Select(i => new
                {
                    BillNumber = i.InvoiceNumber,
                    Status = i.Status.ToString(),
                    Date = i.InvoiceDate.ToString("dd-MM-yyyy HH:mm"),
                    Customer = i.CustomerNameSnapshot,
                    Phone = i.CustomerPhoneSnapshot,
                    VehicleNo = i.VehicleNumberSnapshot,
                    VehicleName = i.VehicleNameSnapshot,
                    PaidService = i.PaidServiceAmount,
                    GrandTotal = i.GrandTotal,
                    Paid = i.AmountPaid,
                    Balance = i.BalanceDue
                }),
                ["GST Summary (Only GST)"] = report.TaxBreakdown.Select(t => new
                {
                    TaxRatePercent = t.TaxRate,
                    TaxableAmount = t.TaxableAmount,
                    CGST = t.CgstAmount,
                    SGST = t.SgstAmount,
                    TotalTax = t.TotalTax,
                    GrossTotal = t.GrossTotal
                }),
                ["HSN Summary (Only GST)"] = report.HsnBreakdown.Select(h => new
                {
                    SupplyType = h.SupplyScope,
                    HSN_SAC = h.HsnSacCode,
                    Description = h.Description,
                    UQC = h.Uqc,
                    RatePercent = h.TaxRate,
                    TotalQty = h.TotalQuantity,
                    TaxableValue = h.TaxableValue,
                    IGST = h.IgstAmount,
                    CGST = h.CgstAmount,
                    SGST = h.SgstAmount,
                    TotalValue = h.TotalValue
                }),
                ["Item Sales"] = report.ItemBreakdown.Select(it => new
                {
                    Code = it.ItemCode,
                    Description = it.Description,
                    QtySold = it.QuantitySold,
                    Revenue = it.TotalRevenue
                })
            };

            MiniExcel.SaveAs(outputPath, sheets, overwriteFile: true);
        }

        public void ExportCaGstReportToExcel(CaGstReportData report, string outputPath)
        {
            if (report == null) throw new ArgumentNullException(nameof(report));
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));

            // Strictly GST Tax Invoices ONLY — Non-GST / Kachha bills are NEVER included
            var sheets = new Dictionary<string, object>
            {
                ["GSTR-3B Summary"] = new[]
                {
                    new
                    {
                        Table = "3.1(a) Outward Taxable Supplies (GST Invoices Only)",
                        ActiveInvoices = report.ActiveGstInvoiceCount,
                        CancelledInvoices = report.CancelledGstInvoiceCount,
                        TaxableValue = report.TotalTaxableValue,
                        IGST = report.TotalIgst,
                        CGST = report.TotalCgst,
                        SGST = report.TotalSgst,
                        TotalTax = report.TotalTax,
                        GrossInvoiceValue = report.TotalInvoiceValue
                    }
                },
                ["B2B (Table 4)"] = report.B2bRows.Select(b => new
                {
                    GSTIN_of_Recipient = b.RecipientGstin,
                    Receiver_Name = b.ReceiverName,
                    Invoice_Number = b.InvoiceNumber,
                    Invoice_Date = b.InvoiceDate.ToString("dd-MM-yyyy"),
                    Invoice_Value = b.InvoiceValue,
                    Place_of_Supply = b.PlaceOfSupply,
                    Reverse_Charge = b.ReverseCharge,
                    Invoice_Type = b.InvoiceType,
                    Rate_Percent = b.TaxRate,
                    Taxable_Value = b.TaxableValue,
                    IGST = b.IgstAmount,
                    CGST = b.CgstAmount,
                    SGST = b.SgstAmount,
                    Cess = 0m
                }),
                ["B2CL (Table 5)"] = report.B2cLargeInvoices.Select(i => new
                {
                    Invoice_Number = i.InvoiceNumber,
                    Invoice_Date = i.InvoiceDate.ToString("dd-MM-yyyy"),
                    Invoice_Value = i.GrandTotal,
                    Place_of_Supply = i.PlaceOfSupply,
                    Taxable_Value = Math.Max(0m, i.Subtotal - i.DiscountTotal),
                    IGST = i.TaxTotal,
                    Cess = 0m
                }),
                ["B2CS (Table 7)"] = report.B2cOtherRows.Select(c => new
                {
                    Type = c.Type,
                    Place_of_Supply = c.PlaceOfSupply,
                    Rate_Percent = c.TaxRate,
                    Taxable_Value = c.TaxableValue,
                    IGST = c.IgstAmount,
                    CGST = c.CgstAmount,
                    SGST = c.SgstAmount,
                    Gross_Value = c.GrossValue,
                    Cess = 0m
                }),
                ["HSN Summary (Table 12)"] = report.HsnSummaryRows.Select(h => new
                {
                    Supply_Scope = h.SupplyScope,
                    HSN_SAC = h.HsnSacCode,
                    Description = h.Description,
                    UQC = h.Uqc,
                    Total_Quantity = h.TotalQuantity,
                    Total_Value = h.TotalValue,
                    Rate_Percent = h.TaxRate,
                    Taxable_Value = h.TaxableValue,
                    IGST = h.IgstAmount,
                    CGST = h.CgstAmount,
                    SGST = h.SgstAmount,
                    Cess = 0m
                }),
                ["Doc Summary (Table 13)"] = new[]
                {
                    new
                    {
                        Nature_of_Document = "Invoices for outward supply (GST Tax Invoices Only)",
                        Sr_No_From = report.FirstInvoiceNumber,
                        Sr_No_To = report.LastInvoiceNumber,
                        Total_Number = report.GstInvoices.Count,
                        Cancelled = report.CancelledGstInvoiceCount,
                        Net_Issued = report.ActiveGstInvoiceCount
                    }
                },
                ["Credit Notes (Table 9B)"] = report.CreditNotes.Select(cn => new
                {
                    Credit_Note_Number = cn.CreditNoteNumber,
                    Issue_Date = cn.IssueDate.ToString("dd-MM-yyyy"),
                    Original_Invoice_Number = cn.OriginalInvoiceNumber,
                    Recipient_GSTIN = cn.RecipientGstin,
                    Customer_Name = cn.CustomerName,
                    Place_of_Supply = cn.PlaceOfSupply,
                    Credit_Note_Amount = cn.Amount,
                    Reason = cn.Reason
                }),
                ["All GST Invoices"] = report.GstInvoices.Select(i => new
                {
                    InvoiceNumber = i.InvoiceNumber,
                    Status = i.Status.ToString(),
                    Date = i.InvoiceDate.ToString("dd-MM-yyyy"),
                    Customer = i.CustomerNameSnapshot,
                    CustomerGSTIN = i.CustomerGstinSnapshot,
                    PlaceOfSupply = i.PlaceOfSupply,
                    SupplyType = i.IsInterState ? "Inter-State" : "Intra-State",
                    TaxableValue = Math.Max(0m, i.Subtotal - i.DiscountTotal),
                    IGST = i.IsInterState ? i.TaxTotal : 0m,
                    CGST = i.IsInterState ? 0m : Math.Round(i.TaxTotal / 2m, 2, MidpointRounding.AwayFromZero),
                    SGST = i.IsInterState ? 0m : i.TaxTotal - Math.Round(i.TaxTotal / 2m, 2, MidpointRounding.AwayFromZero),
                    TotalTax = i.TaxTotal,
                    GrandTotal = i.GrandTotal
                })
            };

            MiniExcel.SaveAs(outputPath, sheets, overwriteFile: true);
        }

        public void ExportCaGstReportToPdf(CaGstReportData report, BusinessSettings settings, string outputPath)
        {
            if (report == null) throw new ArgumentNullException(nameof(report));
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));

            var doc = new PdfDocument();
            var page = doc.AddPage();
            page.Size = PdfSharp.PageSize.A4;
            var gfx = XGraphics.FromPdfPage(page);

            var margin = 32.0;
            var width = page.Width.Point - (margin * 2);
            var y = margin;

            var fontTitle = new XFont("Arial", 14, XFontStyle.Bold);
            var fontBold = new XFont("Arial", 9.5, XFontStyle.Bold);
            var fontBody = new XFont("Arial", 8.3, XFontStyle.Regular);

            void EnsureSpace(double needed)
            {
                if (y + needed > page.Height.Point - 40)
                {
                    page = doc.AddPage();
                    page.Size = PdfSharp.PageSize.A4;
                    gfx = XGraphics.FromPdfPage(page);
                    y = margin;
                }
            }

            gfx.DrawString($"{settings.BusinessName} — CA GST Return Summary (GSTR-1 & GSTR-3B)", fontTitle, XBrushes.Black, new XRect(margin, y, width, 18), XStringFormats.TopLeft);
            y += 18;
            gfx.DrawString($"GSTIN: {settings.GSTIN}   |   State: {settings.BusinessStateCodeAndName}   |   Period: {report.FromDate:dd-MM-yyyy} to {report.ToDate:dd-MM-yyyy}", fontBody, XBrushes.Black, new XRect(margin, y, width, 13), XStringFormats.TopLeft);
            y += 13;
            gfx.DrawString("Note: Strictly GST Tax Invoices Only (Non-GST / Kachha Bills are excluded).", fontBold, XBrushes.DarkRed, new XRect(margin, y, width, 13), XStringFormats.TopLeft);
            y += 18;

            gfx.DrawString("1. GSTR-3B Outward Taxable Summary", fontBold, XBrushes.Black, new XRect(margin, y, width, 13), XStringFormats.TopLeft);
            y += 13;
            gfx.DrawString($"Active GST Invoices: {report.ActiveGstInvoiceCount}   |   Cancelled: {report.CancelledGstInvoiceCount}   |   Range: {report.FirstInvoiceNumber} to {report.LastInvoiceNumber}", fontBody, XBrushes.Black, new XRect(margin, y, width, 13), XStringFormats.TopLeft);
            y += 13;
            gfx.DrawString($"Taxable Value: Rs. {report.TotalTaxableValue:0.00}   |   IGST: Rs. {report.TotalIgst:0.00}   |   CGST: Rs. {report.TotalCgst:0.00}   |   SGST: Rs. {report.TotalSgst:0.00}   |   Total: Rs. {report.TotalInvoiceValue:0.00}", fontBold, XBrushes.Black, new XRect(margin, y, width, 13), XStringFormats.TopLeft);
            y += 18;

            gfx.DrawString("2. HSN / SAC Summary (GSTR-1 Table 12)", fontBold, XBrushes.Black, new XRect(margin, y, width, 13), XStringFormats.TopLeft);
            y += 13;
            foreach (var h in report.HsnSummaryRows)
            {
                EnsureSpace(14);
                var line = $"{h.SupplyScope,-3}  HSN: {h.HsnSacCode,-10}  UQC: {h.Uqc,-11}  Qty: {h.TotalQuantity,6:0.##}  Rate: {h.TaxRate,4:0.#}%  Taxable: {h.TaxableValue,10:0.00}  CGST: {h.CgstAmount,8:0.00}  SGST: {h.SgstAmount,8:0.00}  IGST: {h.IgstAmount,8:0.00}";
                gfx.DrawString(line, fontBody, XBrushes.Black, new XRect(margin, y, width, 12), XStringFormats.TopLeft);
                y += 12;
            }
            y += 10;

            EnsureSpace(26);
            gfx.DrawString("3. GST Invoices Register", fontBold, XBrushes.Black, new XRect(margin, y, width, 13), XStringFormats.TopLeft);
            y += 13;
            foreach (var inv in report.GstInvoices)
            {
                EnsureSpace(14);
                var taxable = Math.Max(0m, inv.Subtotal - inv.DiscountTotal);
                var line = $"{inv.InvoiceNumber,-14}  {inv.InvoiceDate:dd-MM-yy}  {inv.CustomerNameSnapshot,-22}  GSTIN:{(string.IsNullOrWhiteSpace(inv.CustomerGstinSnapshot) ? "Unreg" : inv.CustomerGstinSnapshot),-15}  Taxable:{taxable,9:0.00}  Tax:{inv.TaxTotal,8:0.00}  Total:{inv.GrandTotal,9:0.00} ({inv.Status})";
                gfx.DrawString(line, fontBody, XBrushes.Black, new XRect(margin, y, width, 12), XStringFormats.TopLeft);
                y += 12;
            }

            doc.Save(outputPath);
        }

        public void ExportSalesReportToPdf(SalesReportData report, BusinessSettings settings, string outputPath)
        {
            if (report == null) throw new ArgumentNullException(nameof(report));
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));

            var doc = new PdfDocument();
            var page = doc.AddPage();
            page.Size = PdfSharp.PageSize.A4;
            var gfx = XGraphics.FromPdfPage(page);

            var margin = 32.0;
            var width = page.Width.Point - (margin * 2);
            var y = margin;

            var fontTitle = new XFont("Arial", 15, XFontStyle.Bold);
            var fontBold = new XFont("Arial", 9.5, XFontStyle.Bold);
            var fontBody = new XFont("Arial", 8.5, XFontStyle.Regular);

            gfx.DrawString($"{settings.BusinessName} — Sales & GST Report", fontTitle, XBrushes.Black, new XRect(margin, y, width, 20), XStringFormats.TopLeft);
            y += 20;
            gfx.DrawString($"Period: {report.FromDate:dd-MM-yyyy} to {report.ToDate:dd-MM-yyyy}", fontBody, XBrushes.DimGray, new XRect(margin, y, width, 14), XStringFormats.TopLeft);
            y += 18;

            gfx.DrawString($"Total Active Bills: {report.TotalBills} (Estimates: {report.EstimateCount}, GST Invoices: {report.TaxInvoiceCount}, Cancelled: {report.CancelledCount})", fontBold, XBrushes.Black, new XRect(margin, y, width, 14), XStringFormats.TopLeft);
            y += 14;
            gfx.DrawString($"Estimates Total: Rs. {report.EstimateTotal:0.00}   |   GST Invoices Total: Rs. {report.TaxInvoiceTotal:0.00}   |   Grand Total: Rs. {report.GrandTotal:0.00}", fontBold, XBrushes.Black, new XRect(margin, y, width, 14), XStringFormats.TopLeft);
            y += 14;
            gfx.DrawString($"Total Tax: Rs. {report.TaxTotal:0.00}   |   Collected: Rs. {report.TotalCollected:0.00}   |   Outstanding: Rs. {report.TotalOutstanding:0.00}", fontBody, XBrushes.Black, new XRect(margin, y, width, 14), XStringFormats.TopLeft);
            y += 20;

            gfx.DrawString("Bills List", fontBold, XBrushes.Black, new XRect(margin, y, width, 14), XStringFormats.TopLeft);
            y += 14;

            foreach (var inv in report.Invoices)
            {
                if (y > page.Height.Point - 50)
                {
                    page = doc.AddPage();
                    page.Size = PdfSharp.PageSize.A4;
                    gfx = XGraphics.FromPdfPage(page);
                    y = margin;
                }

                var line = $"{inv.InvoiceNumber,-14}  {inv.InvoiceDate:dd-MM-yy}  {inv.BillType,-10}  {inv.CustomerNameSnapshot,-24}  {inv.VehicleNumberSnapshot,-12}  Rs. {inv.GrandTotal:0.00} ({inv.Status})";
                gfx.DrawString(line, fontBody, XBrushes.Black, new XRect(margin, y, width, 13), XStringFormats.TopLeft);
                y += 13;
            }

            doc.Save(outputPath);
        }

        public void ExportCustomerStatementPdf(CustomerLedgerSummary ledger, BusinessSettings settings, string outputPath)
        {
            if (ledger == null) throw new ArgumentNullException(nameof(ledger));
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));

            var doc = new PdfDocument();
            var page = doc.AddPage();
            page.Size = PdfSharp.PageSize.A4;
            var gfx = XGraphics.FromPdfPage(page);

            var margin = 32.0;
            var width = page.Width.Point - (margin * 2);
            var y = margin;

            var fontTitle = new XFont("Arial", 15, XFontStyle.Bold);
            var fontBold = new XFont("Arial", 9.5, XFontStyle.Bold);
            var fontBody = new XFont("Arial", 9.0, XFontStyle.Regular);

            gfx.DrawString($"{settings.BusinessName} — Customer Statement", fontTitle, XBrushes.Black, new XRect(margin, y, width, 20), XStringFormats.TopLeft);
            y += 22;
            gfx.DrawString($"Customer: {ledger.Name}   |   Phone: {ledger.Phone}", fontBold, XBrushes.Black, new XRect(margin, y, width, 14), XStringFormats.TopLeft);
            y += 15;
            gfx.DrawString($"Total Billed: Rs. {ledger.TotalBilled:0.00}   |   Total Paid: Rs. {ledger.TotalPaid:0.00}   |   Balance Due: Rs. {ledger.OutstandingBalance:0.00}", fontBold, XBrushes.DarkRed, new XRect(margin, y, width, 14), XStringFormats.TopLeft);
            y += 22;

            foreach (var inv in ledger.Invoices)
            {
                if (y > page.Height.Point - 50)
                {
                    page = doc.AddPage();
                    page.Size = PdfSharp.PageSize.A4;
                    gfx = XGraphics.FromPdfPage(page);
                    y = margin;
                }

                var row = $"{inv.InvoiceNumber,-14}  {inv.InvoiceDate:dd-MM-yyyy}  Veh: {inv.VehicleNumberSnapshot,-12}  Total: {inv.GrandTotal,9:0.00}  Paid: {inv.AmountPaid,9:0.00}  Bal: {inv.BalanceDue,9:0.00}";
                gfx.DrawString(row, fontBody, XBrushes.Black, new XRect(margin, y, width, 13), XStringFormats.TopLeft);
                y += 14;
            }

            doc.Save(outputPath);
        }
    }
}
