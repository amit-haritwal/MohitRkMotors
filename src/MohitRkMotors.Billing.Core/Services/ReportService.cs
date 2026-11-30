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
                           AmountPaid, BalanceDue, BillType, Status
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
            }

            report.TaxBreakdown = taxGroups.Values.OrderBy(t => t.TaxRate).ToList();
            report.ItemBreakdown = itemGroups.Values.OrderByDescending(i => i.TotalRevenue).ToList();
            return report;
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
