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
            double y = margin;

            var baseFontSize = isThermal ? 7.0 : (isA5 ? 7.6 : (isA3 ? 10.5 : 8.6));
            var fontBold = new XFont("Arial", baseFontSize, XFontStyle.Bold);
            var fontBody = new XFont("Arial", baseFontSize, XFontStyle.Regular);
            var fontSmall = new XFont("Arial", Math.Max(6.5, baseFontSize - 1.0), XFontStyle.Regular);
            var fontItalic = new XFont("Arial", baseFontSize, XFontStyle.Italic);
            var fontTitle = new XFont("Arial", baseFontSize + 2.5, XFontStyle.Bold);
            var fontDeclTitle = new XFont("Arial", Math.Max(6.5, baseFontSize - 0.5), XFontStyle.Underline);

            if (isThermal)
            {
                DrawThermalPdf(gfx, invoice, settings, isEstimate, margin, width, y, fontTitle, fontBold, fontBody);
                document.Save(outputPath);
                return;
            }

            // Centered Title above box
            var title = isEstimate
                ? (string.IsNullOrWhiteSpace(settings.DocumentTitle) ? "ESTIMATE" : settings.DocumentTitle.ToUpperInvariant())
                : "TAX INVOICE";
            gfx.DrawString(title, fontTitle, XBrushes.Black, new XRect(margin, y, width, 16), XStringFormats.TopCenter);
            y += 18;

            var boxTop = y;
            var leftW = width * 0.52;
            var rightW = width - leftW;
            var xLeft = margin;
            var xRight = margin + leftW;

            var (bizStateName, bizStateCode) = IndianStates.SplitStateNameAndCode(settings.BusinessStateCodeAndName);
            var (posName, posCode) = IndianStates.SplitStateNameAndCode(string.IsNullOrWhiteSpace(invoice.PlaceOfSupply) ? settings.BusinessStateCodeAndName : invoice.PlaceOfSupply);

            // LEFT COLUMN: Seller + Consignee/Buyer (GST) or Customer (Non-GST)
            double leftY = y;
            double sellerTop = leftY;
            leftY += 4;
            gfx.DrawString(settings.BusinessName.ToUpperInvariant(), fontBold, XBrushes.Black, new XRect(xLeft + 5, leftY, leftW - 10, 12), XStringFormats.TopLeft);
            leftY += 12;
            if (!string.IsNullOrWhiteSpace(settings.Address))
            {
                gfx.DrawString(Truncate(settings.Address, 62), fontBody, XBrushes.Black, new XRect(xLeft + 5, leftY, leftW - 10, 11), XStringFormats.TopLeft);
                leftY += 11;
            }
            if (!isEstimate && !string.IsNullOrWhiteSpace(settings.GSTIN))
            {
                gfx.DrawString($"GSTIN/UIN : {settings.GSTIN}", fontBody, XBrushes.Black, new XRect(xLeft + 5, leftY, leftW - 10, 11), XStringFormats.TopLeft);
                leftY += 11;
            }
            if (!isEstimate)
            {
                gfx.DrawString($"State Name : {bizStateName}, Code : {bizStateCode}", fontBody, XBrushes.Black, new XRect(xLeft + 5, leftY, leftW - 10, 11), XStringFormats.TopLeft);
                leftY += 11;
            }
            if (!string.IsNullOrWhiteSpace(settings.Phone))
            {
                gfx.DrawString($"Contact : {settings.Phone}", fontBody, XBrushes.Black, new XRect(xLeft + 5, leftY, leftW - 10, 11), XStringFormats.TopLeft);
                leftY += 11;
            }
            leftY += 4;
            gfx.DrawLine(XPens.Black, xLeft, leftY, xRight, leftY);

            if (!isEstimate)
            {
                leftY = DrawPartyBlockPdf(gfx, "Consignee (Ship to)", invoice, posName, posCode, xLeft, leftY, leftW, fontSmall, fontBold, fontBody, true);
                gfx.DrawLine(XPens.Black, xLeft, leftY, xRight, leftY);
                leftY = DrawPartyBlockPdf(gfx, "Buyer (Bill to)", invoice, posName, posCode, xLeft, leftY, leftW, fontSmall, fontBold, fontBody, true);
            }
            else
            {
                leftY += 4;
                gfx.DrawString("Customer (M/s.)", fontSmall, XBrushes.DimGray, new XRect(xLeft + 5, leftY, leftW - 10, 10), XStringFormats.TopLeft);
                leftY += 10;
                gfx.DrawString(invoice.CustomerNameSnapshot.ToUpperInvariant(), fontBold, XBrushes.Black, new XRect(xLeft + 5, leftY, leftW - 10, 12), XStringFormats.TopLeft);
                leftY += 12;
                if (!string.IsNullOrWhiteSpace(invoice.CustomerPhoneSnapshot))
                {
                    gfx.DrawString($"Contact : {invoice.CustomerPhoneSnapshot}", fontBody, XBrushes.Black, new XRect(xLeft + 5, leftY, leftW - 10, 11), XStringFormats.TopLeft);
                    leftY += 11;
                }
                if (!string.IsNullOrWhiteSpace(invoice.CustomerAddressSnapshot))
                {
                    gfx.DrawString(Truncate(invoice.CustomerAddressSnapshot, 58), fontBody, XBrushes.Black, new XRect(xLeft + 5, leftY, leftW - 10, 11), XStringFormats.TopLeft);
                    leftY += 11;
                }
                leftY += 6;
            }

            // RIGHT COLUMN: Metadata cells
            double rightY = sellerTop;
            var metaRowH = isA5 ? 24.0 : 28.0;
            var halfR = rightW / 2.0;

            if (!isEstimate)
            {
                DrawMetaRowPdf(gfx, xRight, rightY, halfR, metaRowH, "Invoice No.", invoice.InvoiceNumber, true, "Dated", invoice.InvoiceDate.ToString("dd-MMM-yy"), true, fontSmall, fontBold, fontBody);
                rightY += metaRowH;
                DrawMetaRowPdf(gfx, xRight, rightY, halfR, metaRowH, "Mode/Terms of Payment", invoice.PaymentMode, false, "Motor Vehicle No.", string.IsNullOrWhiteSpace(invoice.VehicleNumberSnapshot) ? "-" : invoice.VehicleNumberSnapshot, true, fontSmall, fontBold, fontBody);
                rightY += metaRowH;
                DrawMetaRowPdf(gfx, xRight, rightY, halfR, metaRowH, "Vehicle Model", string.IsNullOrWhiteSpace(invoice.VehicleNameSnapshot) ? "-" : invoice.VehicleNameSnapshot, false, "Odometer (K.M.)", string.IsNullOrWhiteSpace(invoice.KilometersSnapshot) ? "-" : invoice.KilometersSnapshot, false, fontSmall, fontBold, fontBody);
                rightY += metaRowH;
                DrawMetaRowPdf(gfx, xRight, rightY, halfR, metaRowH, "Place of Supply", string.IsNullOrWhiteSpace(invoice.PlaceOfSupply) ? settings.BusinessStateCodeAndName : invoice.PlaceOfSupply, false, "Tax Type", invoice.IsInterState ? "IGST (Inter-State)" : "CGST + SGST", false, fontSmall, fontBold, fontBody);
                rightY += metaRowH;
                DrawMetaRowPdf(gfx, xRight, rightY, halfR, metaRowH, "Customer Phone", string.IsNullOrWhiteSpace(invoice.CustomerPhoneSnapshot) ? "-" : invoice.CustomerPhoneSnapshot, false, "Reverse Charge", "No", false, fontSmall, fontBold, fontBody);
                rightY += metaRowH;
            }
            else
            {
                DrawMetaRowPdf(gfx, xRight, rightY, halfR, metaRowH, "Bill No.", invoice.InvoiceNumber, true, "Dated", invoice.InvoiceDate.ToString("dd-MMM-yy"), true, fontSmall, fontBold, fontBody);
                rightY += metaRowH;
                DrawMetaRowPdf(gfx, xRight, rightY, halfR, metaRowH, "Motor Vehicle No.", string.IsNullOrWhiteSpace(invoice.VehicleNumberSnapshot) ? "-" : invoice.VehicleNumberSnapshot, true, "Odometer (K.M.)", string.IsNullOrWhiteSpace(invoice.KilometersSnapshot) ? "-" : invoice.KilometersSnapshot, false, fontSmall, fontBold, fontBody);
                rightY += metaRowH;
                DrawMetaRowPdf(gfx, xRight, rightY, halfR, metaRowH, "Vehicle Model", string.IsNullOrWhiteSpace(invoice.VehicleNameSnapshot) ? "-" : invoice.VehicleNameSnapshot, false, "Payment Mode", invoice.PaymentMode, false, fontSmall, fontBold, fontBody);
                rightY += metaRowH;
            }

            y = Math.Max(leftY, rightY);
            gfx.DrawLine(XPens.Black, xRight, sellerTop, xRight, y);
            gfx.DrawLine(XPens.Black, xLeft, y, xLeft + width, y);

            // ITEMS TABLE
            var rowH = isA5 ? 14.0 : 16.0;
            double cIdx = isA5 ? 20 : 24;
            double cHsn = isEstimate ? 0 : (isA5 ? 44 : 56);
            double cQty = isA5 ? 44 : 54;
            double cRate = isA5 ? 46 : 58;
            double cPer = isA5 ? 22 : 26;
            double cAmt = isA5 ? 60 : 76;
            double cDesc = width - (cIdx + cHsn + cQty + cRate + cPer + cAmt);

            // Header row
            double hdrH = 22.0;
            double cx = xLeft;
            DrawColHeader(gfx, cx, y, cIdx, hdrH, "Sl No.", fontSmall); cx += cIdx;
            DrawColHeader(gfx, cx, y, cDesc, hdrH, isEstimate ? "Description of Goods / Services" : "Description of Goods", fontSmall); cx += cDesc;
            if (!isEstimate) { DrawColHeader(gfx, cx, y, cHsn, hdrH, "HSN/SAC", fontSmall); cx += cHsn; }
            DrawColHeader(gfx, cx, y, cQty, hdrH, "Quantity", fontSmall); cx += cQty;
            DrawColHeader(gfx, cx, y, cRate, hdrH, "Rate", fontSmall); cx += cRate;
            DrawColHeader(gfx, cx, y, cPer, hdrH, "per", fontSmall); cx += cPer;
            DrawColHeader(gfx, cx, y, cAmt, hdrH, "Amount", fontSmall, isLast: true);
            y += hdrH;
            gfx.DrawLine(XPens.Black, xLeft, y, xLeft + width, y);

            var tableBodyTop = y;
            decimal totalQty = 0m;
            for (var i = 0; i < invoice.Items.Count; i++)
            {
                var item = invoice.Items[i];
                totalQty += item.Quantity;
                var taxableLine = isEstimate ? item.LineTotal : Math.Max(0m, item.LineTotal - item.TaxAmount);
                var unitLabel = string.IsNullOrWhiteSpace(item.Unit) ? "P" : item.Unit;

                cx = xLeft;
                gfx.DrawString((i + 1).ToString(), fontBody, XBrushes.Black, new XRect(cx, y + 2, cIdx, rowH), XStringFormats.TopCenter); cx += cIdx;
                gfx.DrawString(Truncate(item.DescriptionSnapshot.ToUpperInvariant(), 42), fontBold, XBrushes.Black, new XRect(cx + 3, y + 2, cDesc - 6, rowH), XStringFormats.TopLeft); cx += cDesc;
                if (!isEstimate)
                {
                    gfx.DrawString(string.IsNullOrWhiteSpace(item.HsnSacSnapshot) ? "-" : Truncate(item.HsnSacSnapshot, 10), fontBody, XBrushes.Black, new XRect(cx, y + 2, cHsn, rowH), XStringFormats.TopCenter);
                    cx += cHsn;
                }
                gfx.DrawString($"{item.Quantity:0.##} {unitLabel}", fontBold, XBrushes.Black, new XRect(cx, y + 2, cQty - 3, rowH), XStringFormats.TopRight); cx += cQty;
                gfx.DrawString($"{item.UnitPrice:N2}", fontBody, XBrushes.Black, new XRect(cx, y + 2, cRate - 3, rowH), XStringFormats.TopRight); cx += cRate;
                gfx.DrawString(unitLabel, fontBody, XBrushes.Black, new XRect(cx, y + 2, cPer, rowH), XStringFormats.TopCenter); cx += cPer;
                gfx.DrawString($"{taxableLine:N2}", fontBold, XBrushes.Black, new XRect(cx, y + 2, cAmt - 3, rowH), XStringFormats.TopRight);
                y += rowH;
            }

            // Subtotal & Tax/Discount breakdown inside table
            var amtX = xLeft + cIdx + cDesc + cHsn + cQty + cRate + cPer;
            var rateX = xLeft + cIdx + cDesc + cHsn + cQty;
            var descX = xLeft + cIdx;
            var taxableSubtotal = Math.Max(0m, invoice.Subtotal - invoice.DiscountTotal);

            if (!isEstimate)
            {
                gfx.DrawLine(XPens.Black, amtX, y, amtX + cAmt, y);
                gfx.DrawString($"{taxableSubtotal:N2}", fontBody, XBrushes.Black, new XRect(amtX, y + 2, cAmt - 3, rowH), XStringFormats.TopRight);
                y += rowH;

                if (invoice.PaidServiceAmount > 0)
                {
                    gfx.DrawString("PAID SERVICE CHARGES", fontBold, XBrushes.Black, new XRect(descX, y + 2, cDesc - 4, rowH), XStringFormats.TopRight);
                    gfx.DrawString($"{invoice.PaidServiceAmount:N2}", fontBold, XBrushes.Black, new XRect(amtX, y + 2, cAmt - 3, rowH), XStringFormats.TopRight);
                    y += rowH;
                }

                if (invoice.IsInterState)
                {
                    var effRate = taxableSubtotal > 0 ? Math.Round((invoice.TaxTotal / taxableSubtotal) * 100m, 1) : settings.DefaultTaxRate;
                    gfx.DrawString("IGST A/C", fontItalic, XBrushes.Black, new XRect(descX, y + 2, cDesc - 4, rowH), XStringFormats.TopRight);
                    gfx.DrawString($"{effRate:0.#} %", fontBody, XBrushes.Black, new XRect(rateX, y + 2, cRate - 3, rowH), XStringFormats.TopRight);
                    gfx.DrawString($"{invoice.TaxTotal:N2}", fontBold, XBrushes.Black, new XRect(amtX, y + 2, cAmt - 3, rowH), XStringFormats.TopRight);
                    y += rowH;
                }
                else
                {
                    var cgst = Math.Round(invoice.TaxTotal / 2m, 2, MidpointRounding.AwayFromZero);
                    var sgst = invoice.TaxTotal - cgst;
                    var halfRate = taxableSubtotal > 0 ? Math.Round(((invoice.TaxTotal / 2m) / taxableSubtotal) * 100m, 1) : (settings.DefaultTaxRate / 2m);

                    gfx.DrawString("CGST A/C", fontItalic, XBrushes.Black, new XRect(descX, y + 2, cDesc - 4, rowH), XStringFormats.TopRight);
                    gfx.DrawString($"{halfRate:0.#} %", fontBody, XBrushes.Black, new XRect(rateX, y + 2, cRate - 3, rowH), XStringFormats.TopRight);
                    gfx.DrawString($"{cgst:N2}", fontBold, XBrushes.Black, new XRect(amtX, y + 2, cAmt - 3, rowH), XStringFormats.TopRight);
                    y += rowH;

                    gfx.DrawString("SGST A/C", fontItalic, XBrushes.Black, new XRect(descX, y + 2, cDesc - 4, rowH), XStringFormats.TopRight);
                    gfx.DrawString($"{halfRate:0.#} %", fontBody, XBrushes.Black, new XRect(rateX, y + 2, cRate - 3, rowH), XStringFormats.TopRight);
                    gfx.DrawString($"{sgst:N2}", fontBold, XBrushes.Black, new XRect(amtX, y + 2, cAmt - 3, rowH), XStringFormats.TopRight);
                    y += rowH;
                }
            }
            else if (invoice.DiscountTotal > 0 || invoice.PaidServiceAmount > 0)
            {
                gfx.DrawLine(XPens.Black, amtX, y, amtX + cAmt, y);
                gfx.DrawString("SUBTOTAL", fontBody, XBrushes.Black, new XRect(descX, y + 2, cDesc - 4, rowH), XStringFormats.TopRight);
                gfx.DrawString($"{invoice.Subtotal:N2}", fontBody, XBrushes.Black, new XRect(amtX, y + 2, cAmt - 3, rowH), XStringFormats.TopRight);
                y += rowH;
                if (invoice.DiscountTotal > 0)
                {
                    gfx.DrawString("LESS: DISCOUNT", fontBody, XBrushes.Black, new XRect(descX, y + 2, cDesc - 4, rowH), XStringFormats.TopRight);
                    gfx.DrawString($"-{invoice.DiscountTotal:N2}", fontBody, XBrushes.Black, new XRect(amtX, y + 2, cAmt - 3, rowH), XStringFormats.TopRight);
                    y += rowH;
                }
                if (invoice.PaidServiceAmount > 0)
                {
                    gfx.DrawString("PAID SERVICE", fontBold, XBrushes.Black, new XRect(descX, y + 2, cDesc - 4, rowH), XStringFormats.TopRight);
                    gfx.DrawString($"{invoice.PaidServiceAmount:N2}", fontBold, XBrushes.Black, new XRect(amtX, y + 2, cAmt - 3, rowH), XStringFormats.TopRight);
                    y += rowH;
                }
            }

            // Breathing room in table (fill down to reasonable minimum)
            var minTableBottom = page.Height.Point - margin - 145;
            if (y < minTableBottom)
                y = minTableBottom;

            // Vertical column dividers across table body
            double vx = xLeft;
            vx += cIdx; gfx.DrawLine(XPens.Black, vx, tableBodyTop, vx, y);
            vx += cDesc; gfx.DrawLine(XPens.Black, vx, tableBodyTop, vx, y);
            if (!isEstimate) { vx += cHsn; gfx.DrawLine(XPens.Black, vx, tableBodyTop, vx, y); }
            vx += cQty; gfx.DrawLine(XPens.Black, vx, tableBodyTop, vx, y);
            vx += cRate; gfx.DrawLine(XPens.Black, vx, tableBodyTop, vx, y);
            vx += cPer; gfx.DrawLine(XPens.Black, vx, tableBodyTop, vx, y);

            // TOTAL ROW
            gfx.DrawLine(XPens.Black, xLeft, y, xLeft + width, y);
            var totH = 18.0;
            gfx.DrawString("Total", fontBody, XBrushes.Black, new XRect(descX, y + 3, cDesc - 4, totH), XStringFormats.TopRight);
            gfx.DrawString($"{totalQty:0.00}", fontBold, XBrushes.Black, new XRect(descX + cDesc + cHsn, y + 3, cQty - 3, totH), XStringFormats.TopRight);
            var cur = string.Equals(settings.CurrencySymbol, "₹") ? "Rs. " : settings.CurrencySymbol;
            gfx.DrawString($"{cur}{invoice.GrandTotal:N2}", fontBold, XBrushes.Black, new XRect(amtX, y + 3, cAmt - 3, totH), XStringFormats.TopRight);

            // Column lines through Total row
            vx = xLeft;
            vx += cIdx; gfx.DrawLine(XPens.Black, vx, y, vx, y + totH);
            vx += cDesc; gfx.DrawLine(XPens.Black, vx, y, vx, y + totH);
            if (!isEstimate) { vx += cHsn; gfx.DrawLine(XPens.Black, vx, y, vx, y + totH); }
            vx += cQty; gfx.DrawLine(XPens.Black, vx, y, vx, y + totH);
            vx += cRate; gfx.DrawLine(XPens.Black, vx, y, vx, y + totH);
            vx += cPer; gfx.DrawLine(XPens.Black, vx, y, vx, y + totH);

            y += totH;
            gfx.DrawLine(XPens.Black, xLeft, y, xLeft + width, y);

            // AMOUNT IN WORDS + E.&O.E
            y += 4;
            gfx.DrawString(isEstimate ? "Amount (in words)" : "Amount Chargeable (in words)", fontSmall, XBrushes.DimGray, new XRect(xLeft + 5, y, width - 80, 10), XStringFormats.TopLeft);
            gfx.DrawString("E. & O.E", fontItalic, XBrushes.Black, new XRect(xLeft, y, width - 5, 10), XStringFormats.TopRight);
            y += 11;
            gfx.DrawString($"INR {NumberToWordsConverter.ToIndianCurrencyWords(invoice.GrandTotal)}", fontBold, XBrushes.Black, new XRect(xLeft + 5, y, width - 10, 14), XStringFormats.TopLeft);
            y += 16;

            if (settings.EnablePaymentTracking && invoice.AmountPaid > 0)
            {
                gfx.DrawString($"Paid ({invoice.PaymentMode}): {cur}{invoice.AmountPaid:N2}   |   Balance Due: {cur}{invoice.BalanceDue:N2}", fontBold, XBrushes.Black, new XRect(xLeft + 5, y, width - 10, 11), XStringFormats.TopLeft);
                y += 12;
            }

            // DECLARATION & SIGNATORY BOX
            var footerTop = y;
            var signX = xLeft + width * 0.56;
            var declW = (width * 0.56) - 10;

            if (!isEstimate)
            {
                gfx.DrawString("Declaration", fontDeclTitle, XBrushes.Black, new XRect(xLeft + 5, y + 4, declW, 10), XStringFormats.TopLeft);
                gfx.DrawString("We declare that this invoice shows the actual price of the goods", fontSmall, XBrushes.Black, new XRect(xLeft + 5, y + 15, declW, 10), XStringFormats.TopLeft);
                gfx.DrawString("described and that all particulars are true and correct.", fontSmall, XBrushes.Black, new XRect(xLeft + 5, y + 24, declW, 10), XStringFormats.TopLeft);
            }
            else
            {
                var termLines = (settings.TermsAndConditions ?? string.Empty).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                var ty = y + 4;
                foreach (var line in termLines.Take(4))
                {
                    gfx.DrawString(Truncate(line, 62), fontSmall, XBrushes.Black, new XRect(xLeft + 5, ty, declW, 10), XStringFormats.TopLeft);
                    ty += 9;
                }
            }

            var boxBottom = Math.Max(y + 46, page.Height.Point - margin - 20);
            gfx.DrawRectangle(XPens.Black, signX, footerTop, (xLeft + width) - signX, boxBottom - footerTop);
            gfx.DrawString($"for {settings.BusinessName.ToUpperInvariant()}", fontBold, XBrushes.Black, new XRect(signX, footerTop + 4, (xLeft + width) - signX - 6, 12), XStringFormats.TopRight);
            gfx.DrawString("Authorised Signatory", fontSmall, XBrushes.Black, new XRect(signX, boxBottom - 13, (xLeft + width) - signX - 6, 12), XStringFormats.TopRight);

            // Outer Frame
            gfx.DrawRectangle(XPens.Black, xLeft, boxTop, width, boxBottom - boxTop);

            gfx.DrawString(isEstimate ? "This is a Computer Generated Estimate" : "This is a Computer Generated Invoice", fontSmall, XBrushes.Black, new XRect(xLeft, boxBottom + 4, width, 12), XStringFormats.TopCenter);

            document.Save(outputPath);
        }

        private static double DrawPartyBlockPdf(XGraphics gfx, string heading, Invoice invoice, string posName, string posCode,
            double x, double y, double w, XFont fontSmall, XFont fontBold, XFont fontBody, bool includeGstin)
        {
            y += 4;
            gfx.DrawString(heading, fontSmall, XBrushes.DimGray, new XRect(x + 5, y, w - 10, 10), XStringFormats.TopLeft);
            y += 10;
            gfx.DrawString(invoice.CustomerNameSnapshot.ToUpperInvariant(), fontBold, XBrushes.Black, new XRect(x + 5, y, w - 10, 12), XStringFormats.TopLeft);
            y += 12;
            if (!string.IsNullOrWhiteSpace(invoice.CustomerAddressSnapshot))
            {
                gfx.DrawString(Truncate(invoice.CustomerAddressSnapshot, 58), fontBody, XBrushes.Black, new XRect(x + 5, y, w - 10, 11), XStringFormats.TopLeft);
                y += 11;
            }
            if (includeGstin && !string.IsNullOrWhiteSpace(invoice.CustomerGstinSnapshot))
            {
                gfx.DrawString($"GSTIN/UIN  : {invoice.CustomerGstinSnapshot}", fontBody, XBrushes.Black, new XRect(x + 5, y, w - 10, 11), XStringFormats.TopLeft);
                y += 11;
            }
            gfx.DrawString($"State Name : {posName}, Code : {posCode}", fontBody, XBrushes.Black, new XRect(x + 5, y, w - 10, 11), XStringFormats.TopLeft);
            y += 13;
            return y;
        }

        private static void DrawMetaRowPdf(XGraphics gfx, double x, double y, double colW, double rowH,
            string lbl1, string val1, bool bold1, string lbl2, string val2, bool bold2, XFont fontSmall, XFont fontBold, XFont fontBody)
        {
            gfx.DrawRectangle(XPens.Black, x, y, colW, rowH);
            gfx.DrawString(lbl1, fontSmall, XBrushes.DimGray, new XRect(x + 4, y + 2, colW - 8, 10), XStringFormats.TopLeft);
            gfx.DrawString(Truncate(val1 ?? string.Empty, 28), bold1 ? fontBold : fontBody, XBrushes.Black, new XRect(x + 4, y + 12, colW - 8, 12), XStringFormats.TopLeft);

            gfx.DrawRectangle(XPens.Black, x + colW, y, colW, rowH);
            gfx.DrawString(lbl2, fontSmall, XBrushes.DimGray, new XRect(x + colW + 4, y + 2, colW - 8, 10), XStringFormats.TopLeft);
            gfx.DrawString(Truncate(val2 ?? string.Empty, 28), bold2 ? fontBold : fontBody, XBrushes.Black, new XRect(x + colW + 4, y + 12, colW - 8, 12), XStringFormats.TopLeft);
        }

        private static void DrawColHeader(XGraphics gfx, double x, double y, double w, double h, string title, XFont font, bool isLast = false)
        {
            if (!isLast)
                gfx.DrawLine(XPens.Black, x + w, y, x + w, y + h);
            gfx.DrawString(title, font, XBrushes.Black, new XRect(x + 2, y + 5, w - 4, h - 6), XStringFormats.TopCenter);
        }

        private static void DrawThermalPdf(XGraphics gfx, Invoice invoice, BusinessSettings settings, bool isEstimate, double x, double w, double y, XFont fontTitle, XFont fontBold, XFont fontBody)
        {
            gfx.DrawString(settings.BusinessName, fontTitle, XBrushes.Black, new XRect(x, y, w, 14), XStringFormats.TopCenter); y += 14;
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
