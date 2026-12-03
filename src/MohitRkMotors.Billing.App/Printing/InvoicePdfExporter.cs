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
            ConfigurePageSize(page, settings.PaperSize, settings.PaperOrientation);

            var gfx = XGraphics.FromPdfPage(page);
            var isThermal = settings.PaperSize == PaperSizeOption.Thermal80mm || settings.PaperSize == PaperSizeOption.Thermal58mm;
            var isA5 = settings.PaperSize == PaperSizeOption.A5 || settings.PaperSize == PaperSizeOption.HalfLetter ||
                       settings.PaperSize == PaperSizeOption.A5Landscape || settings.PaperSize == PaperSizeOption.A4Landscape ||
                       settings.PaperSize == PaperSizeOption.B5;
            var isA3 = settings.PaperSize == PaperSizeOption.A3 || settings.PaperSize == PaperSizeOption.B4 || settings.PaperSize == PaperSizeOption.Legal;
            var isEstimate = invoice.BillType == BillType.Estimate;
            var denseMode = invoice.Items.Count > 12;

            var margin = isThermal ? 10.0 : (isA5 ? 14.0 : 22.0);
            var width = page.Width.Point - (margin * 2);
            double y = margin;

            var baseFont = isThermal ? 7.0 : (isA5 ? (denseMode ? 6.6 : 7.4) : (isA3 ? 10.2 : (denseMode ? 7.8 : 8.5)));
            var fontBusiness = new XFont("Arial", isThermal ? 12 : (isA5 ? 13 : (isA3 ? 18 : 16)), XFontStyle.Bold);
            var fontSub = new XFont("Arial", Math.Max(6.5, baseFont - 1.0), XFontStyle.Regular);
            var fontBold = new XFont("Arial", baseFont, XFontStyle.Bold);
            var fontBody = new XFont("Arial", baseFont, XFontStyle.Regular);
            var fontItalic = new XFont("Arial", Math.Max(6.5, baseFont - 1.0), XFontStyle.Italic);
            var fontTitle = new XFont("Arial", baseFont + 3.5, XFontStyle.Bold);

            if (isThermal)
            {
                DrawThermalPdf(gfx, invoice, settings, isEstimate, margin, width, y, fontBold, fontBody);
                document.Save(outputPath);
                return;
            }

            if (!isEstimate)
                DrawReal1GstPdf(gfx, page, invoice, settings, margin, width, y, isA5, fontTitle, fontBusiness, fontBold, fontBody, fontSub, fontItalic);
            else
                DrawReal3NonGstPdf(gfx, page, invoice, settings, margin, width, y, isA5, fontTitle, fontBusiness, fontBold, fontBody, fontSub);

            document.Save(outputPath);
        }

        // REAL_1: Vyapar / myBillBook Pure B&W GST Tax Invoice
        private static void DrawReal1GstPdf(XGraphics gfx, PdfPage page, Invoice invoice, BusinessSettings settings,
            double margin, double width, double y, bool isA5, XFont fontTitle, XFont fontBusiness, XFont fontBold, XFont fontBody, XFont fontSub, XFont fontItalic)
        {
            var cur = string.Equals(settings.CurrencySymbol, "₹") ? "Rs. " : settings.CurrencySymbol;
            var x0 = margin;
            var xr = margin + width;
            var midX = x0 + width * 0.58;

            gfx.DrawString("TAX INVOICE", fontTitle, XBrushes.Black, new XRect(x0, y, width, 16), XStringFormats.TopCenter);
            gfx.DrawString("Original for Recipient", fontItalic, XBrushes.Black, new XRect(x0, y + 3, width, 12), XStringFormats.TopRight);
            y += 18;

            // Row 1: Seller | Invoice Meta
            var r1Top = y;
            var r1H = isA5 ? 58.0 : 66.0;
            gfx.DrawRectangle(XPens.Black, x0, r1Top, width, r1H);
            gfx.DrawLine(XPens.Black, midX, r1Top, midX, r1Top + r1H);

            double ly = r1Top + 5;
            gfx.DrawString(settings.BusinessName.ToUpperInvariant(), fontBusiness, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 16), XStringFormats.TopLeft);
            ly += 16;
            if (!string.IsNullOrWhiteSpace(settings.Address))
            {
                gfx.DrawString(Truncate(settings.Address, 55), fontSub, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 11), XStringFormats.TopLeft);
                ly += 11;
            }
            if (!string.IsNullOrWhiteSpace(settings.Phone))
            {
                gfx.DrawString($"Phone: {settings.Phone}", fontSub, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 11), XStringFormats.TopLeft);
                ly += 11;
            }
            gfx.DrawString($"GSTIN: {settings.GSTIN}   |   State: {settings.BusinessStateCodeAndName}", fontBold, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 12), XStringFormats.TopLeft);

            double ry = r1Top + 6;
            var rw = xr - midX;
            DrawKvPdf(gfx, midX, ry, rw, "Invoice No.:", invoice.InvoiceNumber, fontBody, fontBold); ry += 14;
            DrawKvPdf(gfx, midX, ry, rw, "Date:", invoice.InvoiceDate.ToString(settings.DateFormat), fontBody, fontBold); ry += 14;
            DrawKvPdf(gfx, midX, ry, rw, "Place of Supply:", string.IsNullOrWhiteSpace(invoice.PlaceOfSupply) ? settings.BusinessStateCodeAndName : invoice.PlaceOfSupply, fontBody, fontBody); ry += 14;
            DrawKvPdf(gfx, midX, ry, rw, "Reverse Charge:", invoice.IsReverseCharge ? "Yes" : "No", fontSub, invoice.IsReverseCharge ? fontBold : fontSub);

            y += r1H;

            // Row 2: BILL TO | VEHICLE DETAILS
            var r2H = isA5 ? 56.0 : 64.0;
            gfx.DrawRectangle(XPens.Black, x0, y, width, r2H);
            gfx.DrawLine(XPens.Black, midX, y, midX, y + r2H);

            ly = y + 4;
            gfx.DrawString("BILL TO:", fontSub, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 10), XStringFormats.TopLeft); ly += 11;
            gfx.DrawString(invoice.CustomerNameSnapshot.ToUpperInvariant(), fontBold, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 12), XStringFormats.TopLeft); ly += 12;
            var addrPhone = string.Join("  |  ", new[] { invoice.CustomerAddressSnapshot, string.IsNullOrWhiteSpace(invoice.CustomerPhoneSnapshot) ? null : $"Ph: {invoice.CustomerPhoneSnapshot}" }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (!string.IsNullOrWhiteSpace(addrPhone))
            {
                gfx.DrawString(Truncate(addrPhone, 55), fontSub, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 11), XStringFormats.TopLeft);
                ly += 11;
            }
            gfx.DrawString($"GSTIN: {(string.IsNullOrWhiteSpace(invoice.CustomerGstinSnapshot) ? "Unregistered" : invoice.CustomerGstinSnapshot)}", fontBold, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 11), XStringFormats.TopLeft);

            ry = y + 4;
            gfx.DrawString("VEHICLE DETAILS:", fontSub, XBrushes.Black, new XRect(midX + 6, ry, rw - 12, 10), XStringFormats.TopLeft); ry += 12;
            DrawKvPdf(gfx, midX, ry, rw, "Vehicle No:", string.IsNullOrWhiteSpace(invoice.VehicleNumberSnapshot) ? "-" : invoice.VehicleNumberSnapshot, fontBody, fontBold); ry += 13;
            DrawKvPdf(gfx, midX, ry, rw, "Model:", string.IsNullOrWhiteSpace(invoice.VehicleNameSnapshot) ? "-" : invoice.VehicleNameSnapshot, fontBody, fontBody); ry += 13;
            DrawKvPdf(gfx, midX, ry, rw, "Odometer:", string.IsNullOrWhiteSpace(invoice.KilometersSnapshot) ? "-" : $"{invoice.KilometersSnapshot} km", fontBody, fontBody);
            y += r2H;

            // Row 3: Items Table (# | Item Name | HSN/SAC | Qty | Price/Unit | Taxable | GST% | Amount)
            double cIdx = isA5 ? 18 : 22;
            double cHsn = isA5 ? 40 : 52;
            double cQty = isA5 ? 36 : 44;
            double cRate = isA5 ? 44 : 56;
            double cTaxable = isA5 ? 46 : 60;
            double cGst = isA5 ? 32 : 38;
            double cAmt = isA5 ? 52 : 68;
            double cDesc = width - (cIdx + cHsn + cQty + cRate + cTaxable + cGst + cAmt);

            var hdrBg = new XSolidBrush(XColor.FromArgb(243, 244, 246));
            var hdrH = 18.0;
            gfx.DrawRectangle(XPens.Black, hdrBg, x0, y, width, hdrH);
            double[] cols = { cIdx, cDesc, cHsn, cQty, cRate, cTaxable, cGst, cAmt };
            string[] titles = { "#", "Item Name", "HSN/SAC", "Qty", "Price/Unit", "Taxable", "GST%", "Amount" };
            double cx = x0;
            for (var i = 0; i < cols.Length; i++)
            {
                gfx.DrawString(titles[i], fontBold, XBrushes.Black, new XRect(cx + 2, y + 3, cols[i] - 4, hdrH - 4), XStringFormats.TopCenter);
                cx += cols[i];
                if (i < cols.Length - 1)
                    gfx.DrawLine(XPens.Black, cx, y, cx, y + hdrH);
            }
            y += hdrH;
            var bodyTop = y;

            var rowH = isA5 ? (invoice.Items.Count > 12 ? 12.0 : 14.0) : (invoice.Items.Count > 12 ? 14.0 : 16.0);
            for (var i = 0; i < invoice.Items.Count; i++)
            {
                var item = invoice.Items[i];
                var taxable = Math.Max(0m, item.LineTotal - item.TaxAmount);
                var unit = string.IsNullOrWhiteSpace(item.Unit) ? "P" : item.Unit;
                cx = x0;

                gfx.DrawString((i + 1).ToString(), fontBody, XBrushes.Black, new XRect(cx, y + 2, cIdx, rowH), XStringFormats.TopCenter); cx += cIdx;
                gfx.DrawString(Truncate(item.DescriptionSnapshot.ToUpperInvariant(), 32), fontBold, XBrushes.Black, new XRect(cx + 3, y + 2, cDesc - 6, rowH), XStringFormats.TopLeft); cx += cDesc;
                gfx.DrawString(string.IsNullOrWhiteSpace(item.HsnSacSnapshot) ? "-" : item.HsnSacSnapshot, fontBody, XBrushes.Black, new XRect(cx, y + 2, cHsn, rowH), XStringFormats.TopCenter); cx += cHsn;
                gfx.DrawString($"{item.Quantity:0.##} {unit}", fontBody, XBrushes.Black, new XRect(cx, y + 2, cQty - 3, rowH), XStringFormats.TopRight); cx += cQty;
                gfx.DrawString($"{item.UnitPrice:N2}", fontBody, XBrushes.Black, new XRect(cx, y + 2, cRate - 3, rowH), XStringFormats.TopRight); cx += cRate;
                gfx.DrawString($"{taxable:N2}", fontBody, XBrushes.Black, new XRect(cx, y + 2, cTaxable - 3, rowH), XStringFormats.TopRight); cx += cTaxable;
                gfx.DrawString($"{item.TaxRate:0.#}%", fontBody, XBrushes.Black, new XRect(cx, y + 2, cGst - 3, rowH), XStringFormats.TopRight); cx += cGst;
                gfx.DrawString($"{item.LineTotal:N2}", fontBold, XBrushes.Black, new XRect(cx, y + 2, cAmt - 3, rowH), XStringFormats.TopRight);
                y += rowH;
            }

            var extraPayH = Math.Max(0, BuildPdfPaymentDisplayLines(invoice, settings, cur).Count - 3) * 13;
            y = Math.Max(y + 16, page.Height.Point - margin - (isA5 ? 145 : 170) - extraPayH);
            gfx.DrawRectangle(XPens.Black, x0, bodyTop, width, y - bodyTop);
            cx = x0;
            for (var i = 0; i < cols.Length - 1; i++)
            {
                cx += cols[i];
                gfx.DrawLine(XPens.Black, cx, bodyTop, cx, y);
            }

            // Row 4: Bottom Words/Terms | Totals
            var sumTop = y;
            var taxableSub = Math.Max(0m, invoice.GrandTotal - invoice.RoundOffAmount - invoice.TaxTotal);
            ry = sumTop + 6;
            DrawKvPdf(gfx, midX, ry, rw, "Taxable Value:", $"{cur}{taxableSub:N2}", fontBody, fontBold); ry += 13;
            if (invoice.DiscountTotal > 0) { DrawKvPdf(gfx, midX, ry, rw, "Discount:", $"-{cur}{invoice.DiscountTotal:N2}", fontBody, fontBody); ry += 13; }
            if (invoice.PaidServiceAmount > 0) { DrawKvPdf(gfx, midX, ry, rw, $"Paid Service (SAC {settings.DefaultServiceSacCode}):", $"{cur}{invoice.PaidServiceAmount:N2}", fontBody, fontBody); ry += 13; }

            if (invoice.IsInterState)
            {
                DrawKvPdf(gfx, midX, ry, rw, "IGST:", $"{cur}{invoice.TaxTotal:N2}", fontBody, fontBold); ry += 13;
            }
            else
            {
                var cgst = Math.Round(invoice.TaxTotal / 2m, 2, MidpointRounding.AwayFromZero);
                var sgst = invoice.TaxTotal - cgst;
                DrawKvPdf(gfx, midX, ry, rw, "CGST:", $"{cur}{cgst:N2}", fontBody, fontBold); ry += 13;
                DrawKvPdf(gfx, midX, ry, rw, "SGST:", $"{cur}{sgst:N2}", fontBody, fontBold); ry += 13;
            }
            if (Math.Abs(invoice.RoundOffAmount) > 0.001m)
            {
                var sign = invoice.RoundOffAmount >= 0 ? "+" : "-";
                DrawKvPdf(gfx, midX, ry, rw, "Round Off:", $"{sign}{cur}{Math.Abs(invoice.RoundOffAmount):N2}", fontSub, fontSub); ry += 12;
            }

            gfx.DrawLine(XPens.Black, midX, ry + 2, xr, ry + 2);
            ry += 6;
            gfx.DrawString("Total:", fontTitle, XBrushes.Black, new XRect(midX + 6, ry, rw * 0.4, 14), XStringFormats.TopLeft);
            gfx.DrawString($"{cur}{invoice.GrandTotal:N2}", fontTitle, XBrushes.Black, new XRect(midX, ry, rw - 6, 14), XStringFormats.TopRight);
            ry += 18;
            ry = DrawPdfPaymentRows(gfx, midX, ry, rw, cur, invoice, settings, fontBody, fontBold);

            ly = sumTop + 6;
            gfx.DrawString("INVOICE AMOUNT IN WORDS:", fontSub, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 10), XStringFormats.TopLeft); ly += 11;
            gfx.DrawString($"INR {NumberToWordsConverter.ToIndianCurrencyWords(invoice.GrandTotal)}", fontBold, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 22), XStringFormats.TopLeft); ly += 22;
            var bankParts = new[]
            {
                string.IsNullOrWhiteSpace(settings.BankName) ? null : settings.BankName.Trim(),
                string.IsNullOrWhiteSpace(settings.BankAccountNumber) ? null : $"A/C: {settings.BankAccountNumber.Trim()}",
                string.IsNullOrWhiteSpace(settings.BankIfsc) ? null : $"IFSC: {settings.BankIfsc.Trim()}",
                string.IsNullOrWhiteSpace(settings.UpiId) ? null : $"UPI: {settings.UpiId.Trim()}"
            }.Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
            if (bankParts.Length > 0)
            {
                gfx.DrawString($"BANK: {Truncate(string.Join(" | ", bankParts), 62)}", fontSub, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 10), XStringFormats.TopLeft);
                ly += 11;
            }
            gfx.DrawString("TERMS & CONDITIONS:", fontSub, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 10), XStringFormats.TopLeft); ly += 10;
            var termLines = (settings.TermsAndConditions ?? string.Empty).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var line in termLines.Take(3))
            {
                gfx.DrawString(Truncate(line, 58), fontSub, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 10), XStringFormats.TopLeft);
                ly += 9;
            }

            var sumH = Math.Max(ry - sumTop, (ly + 4) - sumTop);
            gfx.DrawRectangle(XPens.Black, x0, sumTop, width, sumH);
            gfx.DrawLine(XPens.Black, midX, sumTop, midX, sumTop + sumH);
            y = sumTop + sumH;

            gfx.DrawString($"For : {settings.BusinessName}", fontBold, XBrushes.Black, new XRect(x0, y + 8, width - 6, 13), XStringFormats.TopRight);
            gfx.DrawString("Authorised Signatory", fontSub, XBrushes.Black, new XRect(x0, y + 32, width - 6, 11), XStringFormats.TopRight);
        }

        // REAL_3: Busy / Marg Auto Garage Pure B&W Non-GST / Kachha Bill
        private static void DrawReal3NonGstPdf(XGraphics gfx, PdfPage page, Invoice invoice, BusinessSettings settings,
            double margin, double width, double y, bool isA5, XFont fontTitle, XFont fontBusiness, XFont fontBold, XFont fontBody, XFont fontSub)
        {
            var cur = string.Equals(settings.CurrencySymbol, "₹") ? "Rs. " : settings.CurrencySymbol;
            var x0 = margin;
            var xr = margin + width;
            var boxTop = y;

            var docTitle = string.IsNullOrWhiteSpace(settings.DocumentTitle) ? "ESTIMATE / CASH MEMO (NON-GST)" : $"{settings.DocumentTitle.ToUpperInvariant()} / CASH MEMO (NON-GST)";
            y += 6;
            gfx.DrawString(docTitle, fontBold, XBrushes.Black, new XRect(x0, y, width, 12), XStringFormats.TopCenter); y += 13;
            gfx.DrawString(settings.BusinessName.ToUpperInvariant(), fontBusiness, XBrushes.Black, new XRect(x0, y, width, 18), XStringFormats.TopCenter); y += 18;
            var contactLine = string.Join("   |   ", new[] { settings.Address, string.IsNullOrWhiteSpace(settings.Phone) ? null : $"Mob: {settings.Phone}" }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (!string.IsNullOrWhiteSpace(contactLine))
            {
                gfx.DrawString(Truncate(contactLine, 82), fontSub, XBrushes.Black, new XRect(x0 + 6, y, width - 12, 11), XStringFormats.TopCenter);
                y += 12;
            }
            y += 4;
            gfx.DrawLine(XPens.Black, x0, y, xr, y);

            // Customer & Vehicle 2-box
            var midX = x0 + width * 0.54;
            var r2H = isA5 ? 52.0 : 58.0;
            gfx.DrawLine(XPens.Black, midX, y, midX, y + r2H);

            double ly = y + 5;
            gfx.DrawString("CUSTOMER DETAILS", fontSub, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 10), XStringFormats.TopLeft); ly += 11;
            gfx.DrawString($"M/s: {invoice.CustomerNameSnapshot.ToUpperInvariant()}", fontBold, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 12), XStringFormats.TopLeft); ly += 12;
            if (!string.IsNullOrWhiteSpace(invoice.CustomerPhoneSnapshot)) { gfx.DrawString($"Phone: {invoice.CustomerPhoneSnapshot}", fontBody, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 11), XStringFormats.TopLeft); ly += 11; }
            if (!string.IsNullOrWhiteSpace(invoice.CustomerAddressSnapshot)) { gfx.DrawString($"Address: {Truncate(invoice.CustomerAddressSnapshot, 42)}", fontSub, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 11), XStringFormats.TopLeft); }

            double ry = y + 5;
            var rw = xr - midX;
            gfx.DrawString("BILL & VEHICLE DETAILS", fontSub, XBrushes.Black, new XRect(midX + 6, ry, rw - 12, 10), XStringFormats.TopLeft); ry += 12;
            DrawKvPdf(gfx, midX, ry, rw, "Bill No. / Date:", $"{invoice.InvoiceNumber} | {invoice.InvoiceDate.ToString(settings.DateFormat)}", fontBody, fontBold); ry += 13;
            DrawKvPdf(gfx, midX, ry, rw, "Vehicle No.:", string.IsNullOrWhiteSpace(invoice.VehicleNumberSnapshot) ? "-" : invoice.VehicleNumberSnapshot, fontBody, fontBold); ry += 13;
            var modelKm = string.Join(" | ", new[] { invoice.VehicleNameSnapshot, string.IsNullOrWhiteSpace(invoice.KilometersSnapshot) ? null : $"{invoice.KilometersSnapshot} km" }.Where(x => !string.IsNullOrWhiteSpace(x)));
            DrawKvPdf(gfx, midX, ry, rw, "Model / KM:", string.IsNullOrWhiteSpace(modelKm) ? "-" : modelKm, fontSub, fontSub);

            y += r2H;
            gfx.DrawLine(XPens.Black, x0, y, xr, y);

            // Section header bar: SPARE PARTS / ITEMS
            var hdrBg = new XSolidBrush(XColor.FromArgb(243, 244, 246));
            gfx.DrawRectangle(XPens.Black, hdrBg, x0, y, width, 18);
            double cQty = 58, cRate = 68, cAmt = 80;
            double cDesc = width - (cQty + cRate + cAmt);
            gfx.DrawString("SPARE PARTS / ITEMS", fontBold, XBrushes.Black, new XRect(x0 + 6, y + 3, cDesc - 10, 13), XStringFormats.TopLeft);
            gfx.DrawString("Qty", fontBold, XBrushes.Black, new XRect(x0 + cDesc, y + 3, cQty - 4, 13), XStringFormats.TopRight);
            gfx.DrawString("Rate", fontBold, XBrushes.Black, new XRect(x0 + cDesc + cQty, y + 3, cRate - 4, 13), XStringFormats.TopRight);
            gfx.DrawString("Amount", fontBold, XBrushes.Black, new XRect(x0 + cDesc + cQty + cRate, y + 3, cAmt - 6, 13), XStringFormats.TopRight);
            y += 22;

            var itemRowH = isA5 ? (invoice.Items.Count > 12 ? 12.0 : 14.0) : (invoice.Items.Count > 12 ? 14.0 : 16.0);
            for (var i = 0; i < invoice.Items.Count; i++)
            {
                var item = invoice.Items[i];
                var unit = string.IsNullOrWhiteSpace(item.Unit) ? "Pcs" : item.Unit;
                gfx.DrawString($"{i + 1}.  {Truncate(item.DescriptionSnapshot.ToUpperInvariant(), 42)}", fontBold, XBrushes.Black, new XRect(x0 + 8, y, cDesc - 12, itemRowH), XStringFormats.TopLeft);
                gfx.DrawString($"{item.Quantity:0.##} {unit}", fontBody, XBrushes.Black, new XRect(x0 + cDesc, y, cQty - 4, itemRowH), XStringFormats.TopRight);
                gfx.DrawString($"{item.UnitPrice:N2}", fontBody, XBrushes.Black, new XRect(x0 + cDesc + cQty, y, cRate - 4, itemRowH), XStringFormats.TopRight);
                gfx.DrawString($"{item.LineTotal:N2}", fontBold, XBrushes.Black, new XRect(x0 + cDesc + cQty + cRate, y, cAmt - 6, itemRowH), XStringFormats.TopRight);
                y += itemRowH;
            }

            var extraPayH = Math.Max(0, BuildPdfPaymentDisplayLines(invoice, settings, cur).Count - 3) * 13;
            y = Math.Max(y + 16, page.Height.Point - margin - (isA5 ? 140 : 165) - extraPayH);
            gfx.DrawLine(XPens.Black, x0, y, xr, y);

            // Bottom Connected Summary
            var sumTop = y;
            ry = sumTop + 6;
            DrawKvPdf(gfx, midX, ry, rw, "Parts Subtotal:", $"{cur}{invoice.Subtotal:N2}", fontBody, fontBold); ry += 13;
            if (invoice.PaidServiceAmount > 0) { DrawKvPdf(gfx, midX, ry, rw, "Paid Service / Labour:", $"{cur}{invoice.PaidServiceAmount:N2}", fontBody, fontBold); ry += 13; }
            if (invoice.DiscountTotal > 0) { DrawKvPdf(gfx, midX, ry, rw, "Discount:", $"-{cur}{invoice.DiscountTotal:N2}", fontBody, fontBody); ry += 13; }
            if (Math.Abs(invoice.RoundOffAmount) > 0.001m)
            {
                var sign = invoice.RoundOffAmount >= 0 ? "+" : "-";
                DrawKvPdf(gfx, midX, ry, rw, "Round Off:", $"{sign}{cur}{Math.Abs(invoice.RoundOffAmount):N2}", fontSub, fontSub); ry += 12;
            }

            gfx.DrawLine(XPens.Black, midX, ry + 2, xr, ry + 2);
            ry += 6;
            gfx.DrawString("Grand Total:", fontTitle, XBrushes.Black, new XRect(midX + 6, ry, rw * 0.48, 14), XStringFormats.TopLeft);
            gfx.DrawString($"{cur}{invoice.GrandTotal:N2}", fontTitle, XBrushes.Black, new XRect(midX, ry, rw - 6, 14), XStringFormats.TopRight);
            ry += 18;
            ry = DrawPdfPaymentRows(gfx, midX, ry, rw, cur, invoice, settings, fontBody, fontBold);

            ly = sumTop + 6;
            gfx.DrawString("AMOUNT IN WORDS:", fontSub, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 10), XStringFormats.TopLeft); ly += 11;
            gfx.DrawString($"INR {NumberToWordsConverter.ToIndianCurrencyWords(invoice.GrandTotal)}", fontBold, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 22), XStringFormats.TopLeft); ly += 24;
            gfx.DrawString("Note: Non-GST Estimate / Cash Memo.", fontSub, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 10), XStringFormats.TopLeft); ly += 10;
            var termLines = (settings.TermsAndConditions ?? string.Empty).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var line in termLines.Take(2))
            {
                gfx.DrawString(Truncate(line, 56), fontSub, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 10), XStringFormats.TopLeft);
                ly += 9;
            }

            var sumBottom = Math.Max(ry, ly + 4);
            gfx.DrawLine(XPens.Black, midX, sumTop, midX, sumBottom);
            gfx.DrawLine(XPens.Black, x0, sumBottom, xr, sumBottom);

            // Customer Signature & Authorised Signatory
            gfx.DrawString("Customer Signature", fontSub, XBrushes.Black, new XRect(x0 + 8, sumBottom + 32, 140, 12), XStringFormats.TopLeft);
            gfx.DrawString($"For : {settings.BusinessName}", fontBold, XBrushes.Black, new XRect(x0, sumBottom + 8, width - 8, 13), XStringFormats.TopRight);
            gfx.DrawString("Authorised Signatory", fontSub, XBrushes.Black, new XRect(x0, sumBottom + 32, width - 8, 12), XStringFormats.TopRight);

            var boxBottom = sumBottom + 50;
            gfx.DrawRectangle(XPens.Black, x0, boxTop, width, boxBottom - boxTop);
        }

        private static void DrawKvPdf(XGraphics gfx, double x, double y, double w, string label, string value, XFont labelFont, XFont valFont)
        {
            gfx.DrawString(label, labelFont, XBrushes.Black, new XRect(x + 6, y, w * 0.45, 12), XStringFormats.TopLeft);
            gfx.DrawString(Truncate(value ?? string.Empty, 28), valFont, XBrushes.Black, new XRect(x, y, w - 6, 12), XStringFormats.TopRight);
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
            y += 14;
            var thermalPayRows = BuildPdfPaymentDisplayLines(invoice, settings, cur, unlimitedInstallments: true);
            foreach (var row in thermalPayRows)
            {
                gfx.DrawString($"{row.Label} {row.Value}", row.Bold ? fontBold : fontBody, XBrushes.Black, new XRect(x, y, w, 11), XStringFormats.TopLeft);
                y += 11;
            }
        }

        private static void ConfigurePageSize(PdfPage page, PaperSizeOption size, PageOrientationOption orientation)
        {
            switch (size)
            {
                case PaperSizeOption.A3:
                    page.Size = PdfSharp.PageSize.A3;
                    break;
                case PaperSizeOption.A4Landscape:
                    page.Size = PdfSharp.PageSize.A4;
                    orientation = PageOrientationOption.Landscape;
                    break;
                case PaperSizeOption.A5:
                    page.Size = PdfSharp.PageSize.A5;
                    break;
                case PaperSizeOption.A5Landscape:
                    page.Size = PdfSharp.PageSize.A5;
                    orientation = PageOrientationOption.Landscape;
                    break;
                case PaperSizeOption.Letter:
                    page.Size = PdfSharp.PageSize.Letter;
                    break;
                case PaperSizeOption.Legal:
                    page.Size = PdfSharp.PageSize.Legal;
                    break;
                case PaperSizeOption.HalfLetter:
                    page.Width = XUnit.FromMillimeter(139.7);
                    page.Height = XUnit.FromMillimeter(215.9);
                    break;
                case PaperSizeOption.B4:
                    page.Size = PdfSharp.PageSize.B4;
                    break;
                case PaperSizeOption.B5:
                    page.Size = PdfSharp.PageSize.B5;
                    break;
                case PaperSizeOption.Executive:
                    page.Size = PdfSharp.PageSize.Executive;
                    break;
                case PaperSizeOption.Thermal80mm:
                    page.Width = XUnit.FromMillimeter(80);
                    page.Height = XUnit.FromMillimeter(297);
                    return;
                case PaperSizeOption.Thermal58mm:
                    page.Width = XUnit.FromMillimeter(58);
                    page.Height = XUnit.FromMillimeter(297);
                    return;
                default:
                    page.Size = PdfSharp.PageSize.A4;
                    break;
            }

            if (orientation == PageOrientationOption.Landscape)
            {
                page.Orientation = PdfSharp.PageOrientation.Landscape;
            }
        }

        private sealed class PdfPayLine
        {
            public string Label { get; set; }
            public string Value { get; set; }
            public bool Bold { get; set; }
        }

        private static System.Collections.Generic.List<PdfPayLine> BuildPdfPaymentDisplayLines(Invoice invoice, BusinessSettings settings, string cur, bool unlimitedInstallments = false)
        {
            var lines = new System.Collections.Generic.List<PdfPayLine>();
            var showPay = invoice.ShowPaymentOnBill ?? settings.EnablePaymentTracking;
            if (!showPay) return lines;
            if (invoice.BalanceDue <= 0.009m && invoice.AmountPaid <= 0.009m) return lines;

            if (invoice.Payments != null && invoice.Payments.Count > 1)
            {
                if (unlimitedInstallments || invoice.Payments.Count <= 4)
                {
                    for (var i = 0; i < invoice.Payments.Count; i++)
                    {
                        var p = invoice.Payments[i];
                        var pMode = string.IsNullOrWhiteSpace(p.PaymentMode) ? "Cash" : p.PaymentMode;
                        lines.Add(new PdfPayLine { Label = $"Pay #{i + 1} ({p.PaymentDate.ToLocalTime():dd-MM}, {pMode}):", Value = $"{cur}{p.Amount:N2}", Bold = false });
                    }
                }
                else
                {
                    for (var i = 0; i < 3; i++)
                    {
                        var p = invoice.Payments[i];
                        var pMode = string.IsNullOrWhiteSpace(p.PaymentMode) ? "Cash" : p.PaymentMode;
                        lines.Add(new PdfPayLine { Label = $"Pay #{i + 1} ({p.PaymentDate.ToLocalTime():dd-MM}, {pMode}):", Value = $"{cur}{p.Amount:N2}", Bold = false });
                    }
                    var remSum = invoice.Payments.Skip(3).Sum(p => p.Amount);
                    lines.Add(new PdfPayLine { Label = $"+{invoice.Payments.Count - 3} more payments:", Value = $"{cur}{remSum:N2}", Bold = false });
                }

                lines.Add(new PdfPayLine { Label = "Total Paid:", Value = $"{cur}{invoice.AmountPaid:N2}", Bold = false });
            }
            else
            {
                var mode = string.IsNullOrWhiteSpace(invoice.PaymentMode) ? "Cash" : invoice.PaymentMode;
                lines.Add(new PdfPayLine { Label = "Payment Mode:", Value = invoice.AmountPaid > 0.009m ? mode : $"{mode} (Unpaid)", Bold = false });
                lines.Add(new PdfPayLine { Label = "Paid Amount:", Value = $"{cur}{invoice.AmountPaid:N2}", Bold = false });
            }

            if (invoice.BalanceDue > 0.009m)
                lines.Add(new PdfPayLine { Label = "Pending / Balance Due:", Value = $"{cur}{invoice.BalanceDue:N2}", Bold = true });
            else
                lines.Add(new PdfPayLine { Label = "Balance Due:", Value = $"{cur}0.00 (Paid)", Bold = false });

            return lines;
        }

        private static double DrawPdfPaymentRows(XGraphics gfx, double midX, double ry, double rw, string cur, Invoice invoice, BusinessSettings settings, XFont fontBody, XFont fontBold)
        {
            foreach (var row in BuildPdfPaymentDisplayLines(invoice, settings, cur))
            {
                var f = row.Bold ? fontBold : fontBody;
                DrawKvPdf(gfx, midX, ry, rw, row.Label, row.Value, f, f);
                ry += 13;
            }
            return ry;
        }

        private static string Truncate(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s) || s.Length <= maxLen) return s ?? string.Empty;
            return s.Substring(0, maxLen - 2) + "..";
        }
    }
}
