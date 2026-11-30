using System;
using System.IO;
using System.Linq;
using MohitRkMotors.Billing.Core.Models;
using MohitRkMotors.Billing.Core.Services;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace MohitRkMotors.Billing.App.Printing
{
    public static class InvoicePdfExporter
    {
        public static void ExportToPdf(Invoice invoice, BusinessSettings settings, string outputPath)
        {
            if (invoice == null) throw new ArgumentNullException(nameof(invoice));
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (string.IsNullOrWhiteSpace(outputPath)) throw new ArgumentException("Output path is required.");

            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));

            var document = new PdfDocument();
            document.Info.Title = $"{(invoice.BillType == BillType.Estimate ? "Estimate" : "Invoice")} {invoice.InvoiceNumber}";
            document.Info.Author = settings.BusinessName;

            var page = document.AddPage();
            ConfigurePageSize(page, settings.PaperSize);

            var gfx = XGraphics.FromPdfPage(page);
            var isThermal = settings.PaperSize == PaperSizeOption.Thermal80mm || settings.PaperSize == PaperSizeOption.Thermal58mm;
            var isA5 = settings.PaperSize == PaperSizeOption.A5;
            var isEstimate = invoice.BillType == BillType.Estimate;

            var margin = isThermal ? 10.0 : (isA5 ? 18.0 : 28.0);
            var width = page.Width.Point - (margin * 2);
            double y = margin + 4;

            var fontBusiness = new XFont("Arial", isThermal ? 12 : (isA5 ? 16 : 20), XFontStyle.Bold);
            var fontSub = new XFont("Arial", isThermal ? 7 : (isA5 ? 7.8 : 9), XFontStyle.Regular);
            var fontBold = new XFont("Arial", isThermal ? 7.5 : (isA5 ? 8.2 : 9.5), XFontStyle.Bold);
            var fontBody = new XFont("Arial", isThermal ? 7 : (isA5 ? 8 : 9), XFontStyle.Regular);
            var fontTitle = new XFont("Arial", isThermal ? 8.5 : (isA5 ? 9.5 : 11), XFontStyle.Bold | XFontStyle.Underline);

            var boxTop = margin;
            var innerPad = isThermal ? 0.0 : 6.0;
            var xLeft = margin + innerPad;
            var innerW = width - (innerPad * 2);

            // Top contacts + Invocation + Title
            if (!isThermal)
            {
                gfx.DrawString(settings.LeftContactName ?? string.Empty, fontBold, XBrushes.Black, new XRect(xLeft, y, innerW, 12), XStringFormats.TopLeft);
                gfx.DrawString(settings.InvocationText ?? string.Empty, fontSub, XBrushes.Black, new XRect(xLeft, y, innerW, 12), XStringFormats.TopCenter);
                gfx.DrawString(settings.RightContactName ?? string.Empty, fontBold, XBrushes.Black, new XRect(xLeft, y, innerW, 12), XStringFormats.TopRight);
                y += 10;

                gfx.DrawString(settings.LeftContactPhone ?? string.Empty, fontSub, XBrushes.Black, new XRect(xLeft, y, innerW, 12), XStringFormats.TopLeft);
                var docTitle = isEstimate ? (string.IsNullOrWhiteSpace(settings.DocumentTitle) ? "Estimate" : settings.DocumentTitle) : "TAX INVOICE";
                gfx.DrawString(docTitle, fontTitle, XBrushes.Black, new XRect(xLeft, y, innerW, 14), XStringFormats.TopCenter);
                gfx.DrawString(settings.RightContactPhone ?? string.Empty, fontSub, XBrushes.Black, new XRect(xLeft, y, innerW, 12), XStringFormats.TopRight);
                y += 14;
            }
            else
            {
                gfx.DrawString(isEstimate ? "ESTIMATE" : "TAX INVOICE", fontTitle, XBrushes.Black, new XRect(xLeft, y, innerW, 12), XStringFormats.TopCenter);
                y += 13;
            }

            gfx.DrawString(settings.BusinessName, fontBusiness, XBrushes.Black, new XRect(xLeft, y, innerW, 20), XStringFormats.TopCenter);
            y += isA5 ? 18 : 22;

            if (!string.IsNullOrWhiteSpace(settings.BusinessTagline))
            {
                gfx.DrawString(settings.BusinessTagline, fontSub, XBrushes.Black, new XRect(xLeft, y, innerW, 12), XStringFormats.TopCenter);
                y += 10;
            }

            if (!string.IsNullOrWhiteSpace(settings.Address))
            {
                gfx.DrawString(settings.Address, fontBold, XBrushes.Black, new XRect(xLeft, y, innerW, 12), XStringFormats.TopCenter);
                y += 11;
            }

            if (!isEstimate)
            {
                var pos = string.IsNullOrWhiteSpace(invoice.PlaceOfSupply) ? settings.BusinessStateCodeAndName : invoice.PlaceOfSupply;
                gfx.DrawString($"GSTIN: {settings.GSTIN}  |  Place of Supply: {pos}  |  Reverse Charge: No", fontBold, XBrushes.Black, new XRect(xLeft, y, innerW, 12), XStringFormats.TopCenter);
                y += 11;
            }

            y += 4;

            // Structured boxed header rows: Bill No. & Date | M/s. & Mob. | Veh. No., K. M., Veh. Name
            var hdrH = 14.0;
            var colHalf = innerW * 0.58;
            var colRight = innerW - colHalf;

            gfx.DrawRectangle(XPens.Black, xLeft, y, colHalf, hdrH);
            gfx.DrawString($"{(isEstimate ? "Bill No. :" : "Invoice No. :")} {invoice.InvoiceNumber}", fontBold, XBrushes.DarkRed, new XRect(xLeft + 3, y + 2, colHalf - 6, hdrH), XStringFormats.TopLeft);
            gfx.DrawRectangle(XPens.Black, xLeft + colHalf, y, colRight, hdrH);
            gfx.DrawString($"Date : {invoice.InvoiceDate.ToString(settings.DateFormat)}", fontBold, XBrushes.Black, new XRect(xLeft + colHalf + 3, y + 2, colRight - 6, hdrH), XStringFormats.TopLeft);
            y += hdrH;

            gfx.DrawRectangle(XPens.Black, xLeft, y, colHalf, hdrH);
            gfx.DrawString($"M/s. : {invoice.CustomerNameSnapshot}", fontBold, XBrushes.Black, new XRect(xLeft + 3, y + 2, colHalf - 6, hdrH), XStringFormats.TopLeft);
            gfx.DrawRectangle(XPens.Black, xLeft + colHalf, y, colRight, hdrH);
            gfx.DrawString($"Mob. : {invoice.CustomerPhoneSnapshot}", fontBody, XBrushes.Black, new XRect(xLeft + colHalf + 3, y + 2, colRight - 6, hdrH), XStringFormats.TopLeft);
            y += hdrH;

            var cVeh = innerW * 0.37;
            var cKm = innerW * 0.25;
            var cVName = innerW - cVeh - cKm;
            var vehStr = string.IsNullOrWhiteSpace(invoice.VehicleNumberSnapshot) ? "-" : invoice.VehicleNumberSnapshot;
            var kmStr = string.IsNullOrWhiteSpace(invoice.KilometersSnapshot) ? "-" : invoice.KilometersSnapshot;
            var vNameStr = string.IsNullOrWhiteSpace(invoice.VehicleNameSnapshot) ? "-" : invoice.VehicleNameSnapshot;

            gfx.DrawRectangle(XPens.Black, xLeft, y, cVeh, hdrH);
            gfx.DrawString($"Veh. No. : {vehStr}", fontBody, XBrushes.Black, new XRect(xLeft + 3, y + 2, cVeh - 6, hdrH), XStringFormats.TopLeft);
            gfx.DrawRectangle(XPens.Black, xLeft + cVeh, y, cKm, hdrH);
            gfx.DrawString($"K. M. : {kmStr}", fontBody, XBrushes.Black, new XRect(xLeft + cVeh + 3, y + 2, cKm - 6, hdrH), XStringFormats.TopLeft);
            gfx.DrawRectangle(XPens.Black, xLeft + cVeh + cKm, y, cVName, hdrH);
            gfx.DrawString($"Veh. Name : {vNameStr}", fontBody, XBrushes.Black, new XRect(xLeft + cVeh + cKm + 3, y + 2, cVName - 6, hdrH), XStringFormats.TopLeft);
            y += hdrH;

            if (!isEstimate || !string.IsNullOrWhiteSpace(invoice.CustomerAddressSnapshot))
            {
                if (!isEstimate)
                {
                    gfx.DrawRectangle(XPens.Black, xLeft, y, colHalf, hdrH);
                    gfx.DrawString($"Address : {invoice.CustomerAddressSnapshot}", fontSub, XBrushes.Black, new XRect(xLeft + 3, y + 2, colHalf - 6, hdrH), XStringFormats.TopLeft);
                    gfx.DrawRectangle(XPens.Black, xLeft + colHalf, y, colRight, hdrH);
                    gfx.DrawString($"Customer GSTIN : {invoice.CustomerGstinSnapshot}", fontSub, XBrushes.Black, new XRect(xLeft + colHalf + 3, y + 2, colRight - 6, hdrH), XStringFormats.TopLeft);
                }
                else
                {
                    gfx.DrawRectangle(XPens.Black, xLeft, y, innerW, hdrH);
                    gfx.DrawString($"Address : {invoice.CustomerAddressSnapshot}", fontSub, XBrushes.Black, new XRect(xLeft + 3, y + 2, innerW - 6, hdrH), XStringFormats.TopLeft);
                }
                y += hdrH;
            }
            y += 4;

            var rowH = isA5 ? 14.0 : 16.0;
            if (isEstimate)
            {
                var cSNo = 24.0;
                var cQty = 32.0;
                var cRate = 44.0;
                var cRs = 48.0;
                var cP = 20.0;
                var cDesc = innerW - (cSNo + cQty + cRate + cRs + cP);

                DrawEstimateHeader(gfx, xLeft, y, rowH, cSNo, cDesc, cQty, cRate, cRs, cP, fontBold);
                y += rowH;

                var minRows = isThermal ? invoice.Items.Count : (isA5 ? 11 : 14);
                var rowCount = Math.Max(minRows, invoice.Items.Count);
                for (var i = 0; i < rowCount; i++)
                {
                    if (i < invoice.Items.Count)
                    {
                        var item = invoice.Items[i];
                        var rs = (long)Math.Floor(item.LineTotal);
                        var p = (int)Math.Round((item.LineTotal - rs) * 100m, 0);
                        DrawEstimateRow(gfx, xLeft, y, rowH, cSNo, cDesc, cQty, cRate, cRs, cP,
                            (i + 1).ToString(), Truncate(item.DescriptionSnapshot, 42), $"{item.Quantity:0.##}", $"{item.UnitPrice:0.00}", rs.ToString(), $"{p:00}", fontBody);
                    }
                    else
                    {
                        DrawEstimateRow(gfx, xLeft, y, rowH, cSNo, cDesc, cQty, cRate, cRs, cP, "", "", "", "", "", "", fontBody);
                    }
                    y += rowH;
                }

                var itemsTotal = invoice.Items.Sum(i => i.LineTotal);
                DrawEstimateSummary(gfx, xLeft, y, rowH, cSNo + cDesc + cQty, cRate, cRs, cP, "Total", itemsTotal, fontBold, false);
                y += rowH;
                DrawEstimateSummary(gfx, xLeft, y, rowH, cSNo + cDesc + cQty, cRate, cRs, cP, "Paid Service", invoice.PaidServiceAmount, fontBold, false);
                y += rowH;
                DrawEstimateSummary(gfx, xLeft, y, rowH, cSNo + cDesc + cQty, cRate, cRs, cP, "G.Total", invoice.GrandTotal, fontBold, true);
                y += rowH + 6;
            }
            else
            {
                var cIdx = 18.0;
                var cHsn = 38.0;
                var cQty = 30.0;
                var cRate = 44.0;
                var cDisc = 32.0;
                var cTax = 32.0;
                var cTot = 52.0;
                var cDesc = innerW - (cIdx + cHsn + cQty + cRate + cDisc + cTax + cTot);

                gfx.DrawRectangle(XPens.Black, new XSolidBrush(XColor.FromArgb(243, 244, 246)), xLeft, y, innerW, rowH);
                var x = xLeft;
                gfx.DrawString("#", fontBold, XBrushes.Black, new XRect(x, y + 2, cIdx, rowH), XStringFormats.TopCenter); x += cIdx;
                gfx.DrawString("Particular's", fontBold, XBrushes.Black, new XRect(x + 3, y + 2, cDesc, rowH), XStringFormats.TopLeft); x += cDesc;
                gfx.DrawString("HSN", fontBold, XBrushes.Black, new XRect(x, y + 2, cHsn, rowH), XStringFormats.TopCenter); x += cHsn;
                gfx.DrawString("Qty", fontBold, XBrushes.Black, new XRect(x, y + 2, cQty - 2, rowH), XStringFormats.TopRight); x += cQty;
                gfx.DrawString("Rate", fontBold, XBrushes.Black, new XRect(x, y + 2, cRate - 2, rowH), XStringFormats.TopRight); x += cRate;
                gfx.DrawString("Disc", fontBold, XBrushes.Black, new XRect(x, y + 2, cDisc - 2, rowH), XStringFormats.TopRight); x += cDisc;
                gfx.DrawString("GST%", fontBold, XBrushes.Black, new XRect(x, y + 2, cTax - 2, rowH), XStringFormats.TopRight); x += cTax;
                gfx.DrawString("Total", fontBold, XBrushes.Black, new XRect(x, y + 2, cTot - 2, rowH), XStringFormats.TopRight);
                y += rowH;

                for (var i = 0; i < invoice.Items.Count; i++)
                {
                    var item = invoice.Items[i];
                    gfx.DrawRectangle(XPens.Black, xLeft, y, innerW, rowH);
                    x = xLeft;
                    gfx.DrawString((i + 1).ToString(), fontBody, XBrushes.Black, new XRect(x, y + 2, cIdx, rowH), XStringFormats.TopCenter); x += cIdx;
                    gfx.DrawString(Truncate(item.DescriptionSnapshot, 30), fontBody, XBrushes.Black, new XRect(x + 3, y + 2, cDesc, rowH), XStringFormats.TopLeft); x += cDesc;
                    gfx.DrawString(string.IsNullOrWhiteSpace(item.HsnSacSnapshot) ? "-" : Truncate(item.HsnSacSnapshot, 8), fontBody, XBrushes.Black, new XRect(x, y + 2, cHsn, rowH), XStringFormats.TopCenter); x += cHsn;
                    gfx.DrawString($"{item.Quantity:0.##}", fontBody, XBrushes.Black, new XRect(x, y + 2, cQty - 2, rowH), XStringFormats.TopRight); x += cQty;
                    gfx.DrawString($"{item.UnitPrice:0.00}", fontBody, XBrushes.Black, new XRect(x, y + 2, cRate - 2, rowH), XStringFormats.TopRight); x += cRate;
                    gfx.DrawString(item.DiscountAmount > 0 ? $"{item.DiscountAmount:0.00}" : "-", fontBody, XBrushes.Black, new XRect(x, y + 2, cDisc - 2, rowH), XStringFormats.TopRight); x += cDisc;
                    gfx.DrawString($"{item.TaxRate:0.#}%", fontBody, XBrushes.Black, new XRect(x, y + 2, cTax - 2, rowH), XStringFormats.TopRight); x += cTax;
                    gfx.DrawString($"{item.LineTotal:0.00}", fontBody, XBrushes.Black, new XRect(x, y + 2, cTot - 2, rowH), XStringFormats.TopRight);
                    y += rowH;
                }

                y += 6;
                var cur = string.Equals(settings.CurrencySymbol, "₹") ? "Rs. " : settings.CurrencySymbol;
                gfx.DrawString($"Taxable / Subtotal: {cur}{invoice.Subtotal:0.00}", fontBody, XBrushes.Black, new XRect(xLeft, y, innerW, 12), XStringFormats.TopRight); y += 11;
                if (invoice.DiscountTotal > 0)
                {
                    gfx.DrawString($"Discount: -{cur}{invoice.DiscountTotal:0.00}", fontBody, XBrushes.Black, new XRect(xLeft, y, innerW, 12), XStringFormats.TopRight); y += 11;
                }
                if (invoice.IsInterState)
                {
                    gfx.DrawString($"IGST Total: {cur}{invoice.TaxTotal:0.00}", fontBody, XBrushes.Black, new XRect(xLeft, y, innerW, 12), XStringFormats.TopRight); y += 11;
                }
                else
                {
                    var cgst = Math.Round(invoice.TaxTotal / 2m, 2, MidpointRounding.AwayFromZero);
                    var sgst = invoice.TaxTotal - cgst;
                    gfx.DrawString($"CGST: {cur}{cgst:0.00}   |   SGST: {cur}{sgst:0.00}", fontBody, XBrushes.Black, new XRect(xLeft, y, innerW, 12), XStringFormats.TopRight); y += 11;
                }
                if (invoice.PaidServiceAmount > 0)
                {
                    gfx.DrawString($"Paid Service (SAC {settings.DefaultServiceSacCode}): {cur}{invoice.PaidServiceAmount:0.00}", fontBody, XBrushes.Black, new XRect(xLeft, y, innerW, 12), XStringFormats.TopRight); y += 11;
                }
                gfx.DrawString($"Grand Total: {cur}{invoice.GrandTotal:0.00}", fontBold, XBrushes.Black, new XRect(xLeft, y, innerW, 14), XStringFormats.TopRight); y += 14;
                gfx.DrawString($"Amount in Words: {NumberToWordsConverter.ToIndianCurrencyWords(invoice.GrandTotal)}", fontSub, XBrushes.Black, new XRect(xLeft, y, innerW, 12), XStringFormats.TopLeft);
                y += 14;

                if (!isThermal && invoice.Items.Count > 0)
                {
                    var hsnGroups = invoice.Items
                        .GroupBy(i => new
                        {
                            Hsn = string.IsNullOrWhiteSpace(i.HsnSacSnapshot) ? "-" : i.HsnSacSnapshot.Trim(),
                            Rate = i.TaxRate
                        })
                        .Select(g => new
                        {
                            g.Key.Hsn,
                            g.Key.Rate,
                            Taxable = g.Sum(x => Math.Max(0m, x.LineTotal - x.TaxAmount)),
                            Tax = g.Sum(x => x.TaxAmount)
                        })
                        .OrderBy(x => x.Hsn)
                        .ThenBy(x => x.Rate)
                        .ToList();

                    gfx.DrawString("HSN / SAC Tax Breakup Summary:", fontBold, XBrushes.Black, new XRect(xLeft, y, innerW, 11), XStringFormats.TopLeft);
                    y += 11;
                    foreach (var g in hsnGroups)
                    {
                        string hsnLine;
                        if (invoice.IsInterState)
                        {
                            hsnLine = $"HSN {g.Hsn}  |  Taxable: {cur}{g.Taxable:0.00}  |  IGST ({g.Rate:0.#}%): {cur}{g.Tax:0.00}  |  Total Tax: {cur}{g.Tax:0.00}";
                        }
                        else
                        {
                            var halfRate = g.Rate / 2m;
                            var cgst = Math.Round(g.Tax / 2m, 2, MidpointRounding.AwayFromZero);
                            var sgst = g.Tax - cgst;
                            hsnLine = $"HSN {g.Hsn}  |  Taxable: {cur}{g.Taxable:0.00}  |  CGST ({halfRate:0.##}%): {cur}{cgst:0.00}  |  SGST ({halfRate:0.##}%): {cur}{sgst:0.00}";
                        }
                        gfx.DrawString(hsnLine, fontSub, XBrushes.Black, new XRect(xLeft, y, innerW, 10), XStringFormats.TopLeft);
                        y += 10;
                    }
                    y += 4;
                }
            }

            // Terms & Signatory
            var termLines = (settings.TermsAndConditions ?? string.Empty).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var line in termLines)
            {
                gfx.DrawString(line, fontSub, XBrushes.Black, new XRect(xLeft, y, innerW * 0.70, 11), XStringFormats.TopLeft);
                y += 9;
            }

            gfx.DrawString($"For : {settings.BusinessName}", fontBold, XBrushes.Black, new XRect(xLeft, Math.Max(y - 10, boxTop + 20), innerW, 14), XStringFormats.TopRight);

            if (!isThermal)
            {
                gfx.DrawRectangle(XPens.Black, margin, boxTop, width, (y + 10) - boxTop);
            }

            document.Save(outputPath);
        }

        private static void DrawEstimateHeader(XGraphics gfx, double x, double y, double h, double c1, double c2, double c3, double c4, double c5, double c6, XFont font)
        {
            var bg = new XSolidBrush(XColor.FromArgb(243, 244, 246));
            double[] cols = { c1, c2, c3, c4, c5, c6 };
            string[] titles = { "S.No", "Particular's", "Qty.", "Rate", "Rs.", "P." };
            var cx = x;
            for (var i = 0; i < cols.Length; i++)
            {
                gfx.DrawRectangle(XPens.Black, bg, cx, y, cols[i], h);
                gfx.DrawString(titles[i], font, XBrushes.Black, new XRect(cx, y + 2, cols[i], h), XStringFormats.TopCenter);
                cx += cols[i];
            }
        }

        private static void DrawEstimateRow(XGraphics gfx, double x, double y, double h, double c1, double c2, double c3, double c4, double c5, double c6,
            string v1, string v2, string v3, string v4, string v5, string v6, XFont font)
        {
            double[] cols = { c1, c2, c3, c4, c5, c6 };
            string[] vals = { v1, v2, v3, v4, v5, v6 };
            var cx = x;
            for (var i = 0; i < cols.Length; i++)
            {
                gfx.DrawRectangle(XPens.Black, cx, y, cols[i], h);
                var fmt = i == 1 ? XStringFormats.TopLeft : (i == 0 || i == 5 ? XStringFormats.TopCenter : XStringFormats.TopRight);
                gfx.DrawString(vals[i] ?? string.Empty, font, XBrushes.Black, new XRect(cx + 2, y + 2, cols[i] - 4, h), fmt);
                cx += cols[i];
            }
        }

        private static void DrawEstimateSummary(XGraphics gfx, double x, double y, double h, double leftSpan, double cRate, double cRs, double cP,
            string label, decimal amount, XFont font, bool showZero)
        {
            gfx.DrawRectangle(XPens.Black, x, y, leftSpan, h);
            gfx.DrawRectangle(XPens.Black, x + leftSpan, y, cRate, h);
            gfx.DrawString(label, font, XBrushes.Black, new XRect(x + leftSpan, y + 2, cRate - 3, h), XStringFormats.TopRight);

            var whole = (long)Math.Floor(amount);
            var paise = (int)Math.Round((amount - whole) * 100m, 0);
            var rsStr = amount == 0m && !showZero ? string.Empty : whole.ToString();
            var pStr = amount == 0m && !showZero ? string.Empty : $"{paise:00}";

            gfx.DrawRectangle(XPens.Black, x + leftSpan + cRate, y, cRs, h);
            gfx.DrawString(rsStr, font, XBrushes.Black, new XRect(x + leftSpan + cRate, y + 2, cRs - 3, h), XStringFormats.TopRight);

            gfx.DrawRectangle(XPens.Black, x + leftSpan + cRate + cRs, y, cP, h);
            gfx.DrawString(pStr, font, XBrushes.Black, new XRect(x + leftSpan + cRate + cRs, y + 2, cP, h), XStringFormats.TopCenter);
        }

        private static void ConfigurePageSize(PdfPage page, PaperSizeOption size)
        {
            switch (size)
            {
                case PaperSizeOption.A3:
                    page.Size = PdfSharp.PageSize.A3;
                    break;
                case PaperSizeOption.A5:
                    page.Size = PdfSharp.PageSize.A5;
                    break;
                case PaperSizeOption.Thermal80mm:
                    page.Width = XUnit.FromMillimeter(80);
                    page.Height = XUnit.FromMillimeter(297);
                    break;
                case PaperSizeOption.Thermal58mm:
                    page.Width = XUnit.FromMillimeter(58);
                    page.Height = XUnit.FromMillimeter(297);
                    break;
                default:
                    page.Size = PdfSharp.PageSize.A4;
                    break;
            }
        }

        private static string Truncate(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s) || s.Length <= maxLen) return s ?? string.Empty;
            return s.Substring(0, maxLen - 2) + "..";
        }
    }
}
