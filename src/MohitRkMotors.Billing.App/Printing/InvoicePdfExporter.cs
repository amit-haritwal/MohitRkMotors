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
            document.Info.Title = $"{(invoice.BillType == BillType.Estimate ? "Estimate" : "Tax Invoice")} {invoice.InvoiceNumber}";
            document.Info.Author = settings.BusinessName;

            var page = document.AddPage();
            ConfigurePageSize(page, settings.PaperSize);

            var gfx = XGraphics.FromPdfPage(page);
            var isThermal = settings.PaperSize == PaperSizeOption.Thermal80mm || settings.PaperSize == PaperSizeOption.Thermal58mm;
            var isA5 = settings.PaperSize == PaperSizeOption.A5;
            var isA3 = settings.PaperSize == PaperSizeOption.A3;
            var isEstimate = invoice.BillType == BillType.Estimate;

            var margin = isThermal ? 10.0 : (isA5 ? 18.0 : 28.0);
            var width = page.Width.Point - (margin * 2);
            double y = margin + 4;

            var baseFont = isThermal ? 7.0 : (isA5 ? 7.8 : (isA3 ? 10.5 : 8.8));
            var fontBusiness = new XFont("Arial", isThermal ? 12 : (isA5 ? 16 : (isA3 ? 22 : 20)), XFontStyle.Bold);
            var fontSub = new XFont("Arial", Math.Max(6.5, baseFont - 1.0), XFontStyle.Regular);
            var fontBold = new XFont("Arial", baseFont, XFontStyle.Bold);
            var fontBody = new XFont("Arial", baseFont, XFontStyle.Regular);
            var fontTitle = new XFont("Arial", baseFont + 1.5, XFontStyle.Bold | XFontStyle.Underline);

            if (isThermal)
            {
                DrawThermalPdf(gfx, invoice, settings, isEstimate, margin, width, y, fontBold, fontBody);
                document.Save(outputPath);
                return;
            }

            var boxTop = margin;
            var innerPad = 6.0;
            var xLeft = margin + innerPad;
            var innerW = width - (innerPad * 2);

            // 1. CLEAN STRUCTURED TOP HEADER
            gfx.DrawString(settings.LeftContactName ?? string.Empty, fontSub, XBrushes.Black, new XRect(xLeft, y, innerW * 0.3, 10), XStringFormats.TopLeft);
            gfx.DrawString(settings.InvocationText ?? string.Empty, fontSub, XBrushes.Black, new XRect(xLeft, y, innerW, 10), XStringFormats.TopCenter);
            gfx.DrawString(settings.RightContactName ?? string.Empty, fontSub, XBrushes.Black, new XRect(xLeft, y, innerW, 10), XStringFormats.TopRight);
            y += 10;

            gfx.DrawString(settings.LeftContactPhone ?? string.Empty, fontSub, XBrushes.Black, new XRect(xLeft, y, innerW * 0.3, 10), XStringFormats.TopLeft);
            var docTitle = isEstimate
                ? (string.IsNullOrWhiteSpace(settings.DocumentTitle) ? "Estimate" : settings.DocumentTitle)
                : "TAX INVOICE";
            gfx.DrawString(docTitle, fontTitle, XBrushes.Black, new XRect(xLeft, y, innerW, 14), XStringFormats.TopCenter);
            gfx.DrawString(settings.RightContactPhone ?? string.Empty, fontSub, XBrushes.Black, new XRect(xLeft, y, innerW, 10), XStringFormats.TopRight);
            y += 14;

            gfx.DrawString(settings.BusinessName, fontBusiness, XBrushes.Black, new XRect(xLeft, y, innerW, 24), XStringFormats.TopCenter);
            y += isA5 ? 19 : 23;

            if (!string.IsNullOrWhiteSpace(settings.BusinessTagline))
            {
                gfx.DrawString(settings.BusinessTagline, fontSub, XBrushes.Black, new XRect(xLeft, y, innerW, 12), XStringFormats.TopCenter);
                y += 11;
            }
            if (!string.IsNullOrWhiteSpace(settings.Address))
            {
                gfx.DrawString(settings.Address, fontBold, XBrushes.Black, new XRect(xLeft, y, innerW, 12), XStringFormats.TopCenter);
                y += 11;
            }
            if (!isEstimate)
            {
                var pos = string.IsNullOrWhiteSpace(invoice.PlaceOfSupply) ? settings.BusinessStateCodeAndName : invoice.PlaceOfSupply;
                gfx.DrawString($"GSTIN: {settings.GSTIN}   |   Place of Supply: {pos}   |   {(invoice.IsInterState ? "IGST" : "CGST + SGST")}", fontBold, XBrushes.Black, new XRect(xLeft, y, innerW, 12), XStringFormats.TopCenter);
                y += 12;
            }
            y += 4;

            // 3-Row Boxed Customer / Vehicle Info Grid
            var metaH = isA5 ? 15.0 : 17.0;
            var r1c1 = innerW * 0.58;
            var r1c2 = innerW - r1c1;
            DrawCell(gfx, xLeft, y, r1c1, metaH, $"{(isEstimate ? "Bill No." : "Invoice No.")} : {invoice.InvoiceNumber}", fontBold, XBrushes.DarkRed);
            DrawCell(gfx, xLeft + r1c1, y, r1c2, metaH, $"Date : {invoice.InvoiceDate.ToString(settings.DateFormat)}", fontBold, XBrushes.Black);
            y += metaH;

            DrawCell(gfx, xLeft, y, r1c1, metaH, $"M/s. : {invoice.CustomerNameSnapshot}", fontBold, XBrushes.Black);
            DrawCell(gfx, xLeft + r1c1, y, r1c2, metaH, $"Mob. : {(string.IsNullOrWhiteSpace(invoice.CustomerPhoneSnapshot) ? "-" : invoice.CustomerPhoneSnapshot)}", fontBody, XBrushes.Black);
            y += metaH;

            var r3c1 = innerW * 0.37;
            var r3c2 = innerW * 0.25;
            var r3c3 = innerW - r3c1 - r3c2;
            DrawCell(gfx, xLeft, y, r3c1, metaH, $"Veh. No. : {(string.IsNullOrWhiteSpace(invoice.VehicleNumberSnapshot) ? "-" : invoice.VehicleNumberSnapshot)}", fontBody, XBrushes.Black);
            DrawCell(gfx, xLeft + r3c1, y, r3c2, metaH, $"K. M. : {(string.IsNullOrWhiteSpace(invoice.KilometersSnapshot) ? "-" : invoice.KilometersSnapshot)}", fontBody, XBrushes.Black);
            DrawCell(gfx, xLeft + r3c1 + r3c2, y, r3c3, metaH, $"Veh. Name : {(string.IsNullOrWhiteSpace(invoice.VehicleNameSnapshot) ? "-" : invoice.VehicleNameSnapshot)}", fontBody, XBrushes.Black);
            y += metaH;

            if (!isEstimate || !string.IsNullOrWhiteSpace(invoice.CustomerAddressSnapshot))
            {
                if (!isEstimate)
                {
                    DrawCell(gfx, xLeft, y, r1c1, metaH, $"Address : {(string.IsNullOrWhiteSpace(invoice.CustomerAddressSnapshot) ? "-" : Truncate(invoice.CustomerAddressSnapshot, 42))}", fontSub, XBrushes.Black);
                    DrawCell(gfx, xLeft + r1c1, y, r1c2, metaH, $"Customer GSTIN : {(string.IsNullOrWhiteSpace(invoice.CustomerGstinSnapshot) ? "Unregistered" : invoice.CustomerGstinSnapshot)}", fontSub, XBrushes.Black);
                }
                else
                {
                    DrawCell(gfx, xLeft, y, innerW, metaH, $"Address : {Truncate(invoice.CustomerAddressSnapshot, 72)}", fontSub, XBrushes.Black);
                }
                y += metaH;
            }
            y += 6;

            // 2. MID SECTION: CRISP TALLY-STYLE ITEMS TABLE
            var rowH = isA5 ? 14.0 : 16.0;
            double cIdx = isA5 ? 20 : 24;
            double cHsn = isEstimate ? 0 : (isA5 ? 42 : 54);
            double cQty = isA5 ? 44 : 54;
            double cRate = isA5 ? 46 : 58;
            double cPer = isA5 ? 22 : 26;
            double cAmt = isA5 ? 60 : 76;
            double cDesc = innerW - (cIdx + cHsn + cQty + cRate + cPer + cAmt);

            var hdrBg = new XSolidBrush(XColor.FromArgb(243, 244, 246));
            var hdrH = 18.0;
            double cx = xLeft;
            DrawHeaderBox(gfx, hdrBg, cx, y, cIdx, hdrH, "Sl No.", fontBold); cx += cIdx;
            DrawHeaderBox(gfx, hdrBg, cx, y, cDesc, hdrH, isEstimate ? "Particular's / Description" : "Description of Goods / Services", fontBold); cx += cDesc;
            if (!isEstimate) { DrawHeaderBox(gfx, hdrBg, cx, y, cHsn, hdrH, "HSN/SAC", fontBold); cx += cHsn; }
            DrawHeaderBox(gfx, hdrBg, cx, y, cQty, hdrH, "Quantity", fontBold); cx += cQty;
            DrawHeaderBox(gfx, hdrBg, cx, y, cRate, hdrH, "Rate", fontBold); cx += cRate;
            DrawHeaderBox(gfx, hdrBg, cx, y, cPer, hdrH, "per", fontBold); cx += cPer;
            DrawHeaderBox(gfx, hdrBg, cx, y, cAmt, hdrH, "Amount", fontBold);
            y += hdrH;

            var minRows = isA5 ? 7 : 10;
            var totalRows = Math.Max(minRows, invoice.Items.Count);
            for (var i = 0; i < totalRows; i++)
            {
                cx = xLeft;
                if (i < invoice.Items.Count)
                {
                    var item = invoice.Items[i];
                    var lineAmt = isEstimate ? item.LineTotal : Math.Max(0m, item.LineTotal - item.TaxAmount);
                    var unitLabel = string.IsNullOrWhiteSpace(item.Unit) ? "P" : item.Unit;

                    DrawBoxText(gfx, cx, y, cIdx, rowH, (i + 1).ToString(), fontBody, XStringFormats.TopCenter); cx += cIdx;
                    DrawBoxText(gfx, cx, y, cDesc, rowH, Truncate(item.DescriptionSnapshot, 40), fontBold, XStringFormats.TopLeft); cx += cDesc;
                    if (!isEstimate) { DrawBoxText(gfx, cx, y, cHsn, rowH, string.IsNullOrWhiteSpace(item.HsnSacSnapshot) ? "-" : item.HsnSacSnapshot, fontBody, XStringFormats.TopCenter); cx += cHsn; }
                    DrawBoxText(gfx, cx, y, cQty, rowH, $"{item.Quantity:0.##} {unitLabel}", fontBold, XStringFormats.TopRight); cx += cQty;
                    DrawBoxText(gfx, cx, y, cRate, rowH, $"{item.UnitPrice:N2}", fontBody, XStringFormats.TopRight); cx += cRate;
                    DrawBoxText(gfx, cx, y, cPer, rowH, unitLabel, fontBody, XStringFormats.TopCenter); cx += cPer;
                    DrawBoxText(gfx, cx, y, cAmt, rowH, $"{lineAmt:N2}", fontBold, XStringFormats.TopRight);
                }
                else
                {
                    DrawBoxText(gfx, cx, y, cIdx, rowH, "", fontBody, XStringFormats.TopCenter); cx += cIdx;
                    DrawBoxText(gfx, cx, y, cDesc, rowH, "", fontBody, XStringFormats.TopLeft); cx += cDesc;
                    if (!isEstimate) { DrawBoxText(gfx, cx, y, cHsn, rowH, "", fontBody, XStringFormats.TopCenter); cx += cHsn; }
                    DrawBoxText(gfx, cx, y, cQty, rowH, "", fontBody, XStringFormats.TopRight); cx += cQty;
                    DrawBoxText(gfx, cx, y, cRate, rowH, "", fontBody, XStringFormats.TopRight); cx += cRate;
                    DrawBoxText(gfx, cx, y, cPer, rowH, "", fontBody, XStringFormats.TopCenter); cx += cPer;
                    DrawBoxText(gfx, cx, y, cAmt, rowH, "", fontBody, XStringFormats.TopRight);
                }
                y += rowH;
            }

            // 3. BOTTOM SECTION: DEDICATED SUMMARY BOX (Subtotal, Discount, Paid Service, CGST/SGST/IGST, Grand Total)
            var cur = string.Equals(settings.CurrencySymbol, "₹") ? "Rs. " : settings.CurrencySymbol;
            var leftBoxW = innerW * 0.56;
            var rightBoxW = innerW - leftBoxW;
            var sumTop = y;

            // Right Totals Box
            double ry = sumTop + 4;
            var rx = xLeft + leftBoxW;
            gfx.DrawString("Subtotal:", fontBody, XBrushes.Black, new XRect(rx + 6, ry, rightBoxW * 0.55, 11), XStringFormats.TopLeft);
            gfx.DrawString($"{cur}{invoice.Subtotal:N2}", fontBold, XBrushes.Black, new XRect(rx, ry, rightBoxW - 6, 11), XStringFormats.TopRight);
            ry += 12;

            if (invoice.DiscountTotal > 0)
            {
                gfx.DrawString("Less: Discount:", fontBody, XBrushes.Black, new XRect(rx + 6, ry, rightBoxW * 0.55, 11), XStringFormats.TopLeft);
                gfx.DrawString($"-{cur}{invoice.DiscountTotal:N2}", fontBold, XBrushes.Black, new XRect(rx, ry, rightBoxW - 6, 11), XStringFormats.TopRight);
                ry += 12;
            }

            if (invoice.PaidServiceAmount > 0)
            {
                gfx.DrawString(isEstimate ? "Paid Service:" : $"Paid Service (SAC {settings.DefaultServiceSacCode}):", fontBody, XBrushes.Black, new XRect(rx + 6, ry, rightBoxW * 0.6, 11), XStringFormats.TopLeft);
                gfx.DrawString($"{cur}{invoice.PaidServiceAmount:N2}", fontBold, XBrushes.Black, new XRect(rx, ry, rightBoxW - 6, 11), XStringFormats.TopRight);
                ry += 12;
            }

            if (!isEstimate)
            {
                if (invoice.IsInterState)
                {
                    gfx.DrawString("IGST Total:", fontBody, XBrushes.Black, new XRect(rx + 6, ry, rightBoxW * 0.55, 11), XStringFormats.TopLeft);
                    gfx.DrawString($"{cur}{invoice.TaxTotal:N2}", fontBold, XBrushes.Black, new XRect(rx, ry, rightBoxW - 6, 11), XStringFormats.TopRight);
                    ry += 12;
                }
                else
                {
                    var cgst = Math.Round(invoice.TaxTotal / 2m, 2, MidpointRounding.AwayFromZero);
                    var sgst = invoice.TaxTotal - cgst;
                    gfx.DrawString("CGST:", fontBody, XBrushes.Black, new XRect(rx + 6, ry, rightBoxW * 0.55, 11), XStringFormats.TopLeft);
                    gfx.DrawString($"{cur}{cgst:N2}", fontBold, XBrushes.Black, new XRect(rx, ry, rightBoxW - 6, 11), XStringFormats.TopRight);
                    ry += 11;
                    gfx.DrawString("SGST:", fontBody, XBrushes.Black, new XRect(rx + 6, ry, rightBoxW * 0.55, 11), XStringFormats.TopLeft);
                    gfx.DrawString($"{cur}{sgst:N2}", fontBold, XBrushes.Black, new XRect(rx, ry, rightBoxW - 6, 11), XStringFormats.TopRight);
                    ry += 12;
                }
            }

            gfx.DrawLine(XPens.Black, rx + 4, ry, rx + rightBoxW - 4, ry);
            ry += 3;
            gfx.DrawString("Grand Total:", fontBold, XBrushes.Black, new XRect(rx + 6, ry, rightBoxW * 0.5, 13), XStringFormats.TopLeft);
            gfx.DrawString($"{cur}{invoice.GrandTotal:N2}", fontBold, XBrushes.Black, new XRect(rx, ry, rightBoxW - 6, 13), XStringFormats.TopRight);
            ry += 16;

            // Left Amount in Words Box
            double ly = sumTop + 4;
            gfx.DrawString(isEstimate ? "Amount (in words):" : "Amount Chargeable (in words):", fontSub, XBrushes.DimGray, new XRect(xLeft + 5, ly, leftBoxW - 10, 10), XStringFormats.TopLeft);
            ly += 10;
            gfx.DrawString($"INR {NumberToWordsConverter.ToIndianCurrencyWords(invoice.GrandTotal)}", fontBold, XBrushes.Black, new XRect(xLeft + 5, ly, leftBoxW - 10, 22), XStringFormats.TopLeft);
            ly += 22;
            if (settings.EnablePaymentTracking && invoice.AmountPaid > 0)
            {
                gfx.DrawString($"Paid ({invoice.PaymentMode}): {cur}{invoice.AmountPaid:N2}  |  Bal: {cur}{invoice.BalanceDue:N2}", fontSub, XBrushes.Black, new XRect(xLeft + 5, ly, leftBoxW - 10, 10), XStringFormats.TopLeft);
                ly += 11;
            }

            var sumBottom = Math.Max(ly + 4, ry);
            gfx.DrawRectangle(XPens.Black, xLeft, sumTop, leftBoxW, sumBottom - sumTop);
            gfx.DrawRectangle(XPens.Black, rx, sumTop, rightBoxW, sumBottom - sumTop);
            y = sumBottom + 6;

            // Terms / Declaration & Signatory
            if (!isEstimate)
            {
                gfx.DrawString("Declaration: We declare that this invoice shows the actual price of the goods/services described and that all particulars are true and correct.", fontSub, XBrushes.Black, new XRect(xLeft, y, innerW * 0.65, 18), XStringFormats.TopLeft);
                y += 18;
            }
            var termLines = (settings.TermsAndConditions ?? string.Empty).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var line in termLines.Take(4))
            {
                gfx.DrawString(line, fontSub, XBrushes.Black, new XRect(xLeft, y, innerW * 0.68, 10), XStringFormats.TopLeft);
                y += 9;
            }

            gfx.DrawString($"For : {settings.BusinessName}", fontBold, XBrushes.Black, new XRect(xLeft, Math.Max(y - 16, sumBottom + 10), innerW, 13), XStringFormats.TopRight);
            gfx.DrawString("Authorised Signatory", fontSub, XBrushes.Black, new XRect(xLeft, Math.Max(y - 2, sumBottom + 24), innerW, 11), XStringFormats.TopRight);

            gfx.DrawRectangle(XPens.Black, margin, boxTop, width, (y + 12) - boxTop);

            document.Save(outputPath);
        }

        private static void DrawCell(XGraphics gfx, double x, double y, double w, double h, string text, XFont font, XBrush brush)
        {
            gfx.DrawRectangle(XPens.Black, x, y, w, h);
            gfx.DrawString(text ?? string.Empty, font, brush, new XRect(x + 4, y + 3, w - 8, h - 4), XStringFormats.TopLeft);
        }

        private static void DrawHeaderBox(XGraphics gfx, XBrush bg, double x, double y, double w, double h, string text, XFont font)
        {
            gfx.DrawRectangle(XPens.Black, bg, x, y, w, h);
            gfx.DrawString(text, font, XBrushes.Black, new XRect(x + 2, y + 3, w - 4, h - 4), XStringFormats.TopCenter);
        }

        private static void DrawBoxText(XGraphics gfx, double x, double y, double w, double h, string text, XFont font, XStringFormat fmt)
        {
            gfx.DrawRectangle(XPens.Black, x, y, w, h);
            gfx.DrawString(text ?? string.Empty, font, XBrushes.Black, new XRect(x + 3, y + 2, w - 6, h - 3), fmt);
        }

        private static void DrawThermalPdf(XGraphics gfx, Invoice invoice, BusinessSettings settings, bool isEstimate, double x, double w, double y, XFont fontBold, XFont fontBody)
        {
            gfx.DrawString(settings.BusinessName, fontBold, XBrushes.Black, new XRect(x, y, w, 13), XStringFormats.TopCenter); y += 13;
            gfx.DrawString(isEstimate ? "ESTIMATE" : "TAX INVOICE", fontBold, XBrushes.Black, new XRect(x, y, w, 12), XStringFormats.TopCenter); y += 13;
            gfx.DrawString($"{(isEstimate ? "Bill" : "Inv")}: {invoice.InvoiceNumber}  {invoice.InvoiceDate:dd-MM-yy}", fontBody, XBrushes.Black, new XRect(x, y, w, 11), XStringFormats.TopLeft); y += 11;
            gfx.DrawString($"M/s: {invoice.CustomerNameSnapshot}  {invoice.VehicleNumberSnapshot}", fontBody, XBrushes.Black, new XRect(x, y, w, 11), XStringFormats.TopLeft); y += 13;
            var cur = string.Equals(settings.CurrencySymbol, "₹") ? "Rs. " : settings.CurrencySymbol;
            foreach (var item in invoice.Items)
            {
                gfx.DrawString($"{Truncate(item.DescriptionSnapshot, 22)} x{item.Quantity:0.##} = {cur}{item.LineTotal:N2}", fontBody, XBrushes.Black, new XRect(x, y, w, 11), XStringFormats.TopLeft);
                y += 11;
            }
            y += 4;
            gfx.DrawString($"Total: {cur}{invoice.GrandTotal:N2}", fontBold, XBrushes.Black, new XRect(x, y, w, 13), XStringFormats.TopLeft);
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
