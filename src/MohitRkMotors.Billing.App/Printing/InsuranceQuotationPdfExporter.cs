using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using MohitRkMotors.Billing.Core.Models;
using MohitRkMotors.Billing.Core.Services;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace MohitRkMotors.Billing.App.Printing
{
    public static class InsuranceQuotationPdfExporter
    {
        public static void ExportToPdf(InsuranceQuotation quote, BusinessSettings settings, string outputPath)
        {
            if (quote == null) throw new ArgumentNullException(nameof(quote));
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (string.IsNullOrWhiteSpace(outputPath)) throw new ArgumentException("Output path is required.");

            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
            InsuranceQuotationCalculator.Calculate(quote);

            var document = new PdfDocument();
            document.Info.Title = $"Insurance Quotation {quote.QuotationNumber}";
            document.Info.Author = settings.BusinessName;

            var effectiveSize = IsThermalPaper(settings.PaperSize) ? PaperSizeOption.A4 : settings.PaperSize;
            var effectiveOrient = settings.PaperOrientation;
            if (effectiveSize == PaperSizeOption.A4Landscape)
            {
                effectiveSize = PaperSizeOption.A4;
                effectiveOrient = PageOrientationOption.Landscape;
            }
            else if (effectiveSize == PaperSizeOption.A5Landscape)
            {
                effectiveSize = PaperSizeOption.A5;
                effectiveOrient = PageOrientationOption.Landscape;
            }

            var isCompact = effectiveSize == PaperSizeOption.A5 || effectiveSize == PaperSizeOption.HalfLetter ||
                            effectiveOrient == PageOrientationOption.Landscape ||
                            effectiveSize == PaperSizeOption.B5;
            var isA3 = effectiveSize == PaperSizeOption.A3 || effectiveSize == PaperSizeOption.B4 || effectiveSize == PaperSizeOption.Legal;

            var baseFont = isCompact ? 7.4 : (isA3 ? 10.0 : 8.4);
            var fontBusiness = new XFont("Arial", isCompact ? 15 : (isA3 ? 21 : 18), XFontStyle.Bold);
            var fontSub = new XFont("Arial", Math.Max(6.2, baseFont - 1.1), XFontStyle.Regular);
            var fontBold = new XFont("Arial", baseFont, XFontStyle.Bold);
            var fontBody = new XFont("Arial", baseFont, XFontStyle.Regular);
            var fontTitle = new XFont("Arial", baseFont + 1.8, XFontStyle.Bold);
            var fontQNum = new XFont("Arial", baseFont + 1.0, XFontStyle.Bold);
            var fontWatermark = new XFont("Arial", isCompact ? 26 : 36, XFontStyle.Bold);
            var cur = string.Equals(settings.CurrencySymbol, "₹") ? "Rs. " : settings.CurrencySymbol;

            var firstPageCapacity = effectiveOrient == PageOrientationOption.Landscape
                ? (isCompact ? 10 : 14)
                : (isCompact ? 13 : 20);
            var contPageCapacity = effectiveOrient == PageOrientationOption.Landscape
                ? (isCompact ? 15 : 22)
                : (isCompact ? 20 : 30);

            var allItems = quote.Items ?? new List<InsuranceQuotationItem>();
            var pageChunks = new List<List<InsuranceQuotationItem>>();
            if (allItems.Count <= firstPageCapacity)
            {
                pageChunks.Add(allItems);
            }
            else
            {
                pageChunks.Add(allItems.Take(firstPageCapacity).ToList());
                var idx = firstPageCapacity;
                while (idx < allItems.Count)
                {
                    pageChunks.Add(allItems.Skip(idx).Take(contPageCapacity).ToList());
                    idx += contPageCapacity;
                }
            }

            var totalPages = pageChunks.Count;
            decimal bfParts = 0m, bfOpen = 0m, bfDent = 0m, bfPaint = 0m;

            for (var p = 0; p < totalPages; p++)
            {
                var chunk = pageChunks[p];
                var isFirst = p == 0;
                var isLast = p == totalPages - 1;

                var page = document.AddPage();
                ConfigurePageSize(page, effectiveSize, effectiveOrient);
                var gfx = XGraphics.FromPdfPage(page);

                var margin = isCompact ? 16.0 : 24.0;
                var x0 = margin;
                var width = page.Width.Point - (margin * 2);
                var xr = x0 + width;
                var y = margin;

                if (isFirst)
                {
                    y = DrawFullHeaderPdf(gfx, quote, settings, x0, xr, width, y, isCompact, fontBusiness, fontTitle, fontBold, fontBody, fontSub, fontQNum);
                }
                else
                {
                    y = DrawContinuationHeaderPdf(gfx, quote, settings, x0, xr, width, y, p + 1, totalPages, fontBold);
                }

                var cfParts = bfParts + chunk.Sum(x => x.PartsAmount);
                var cfOpen = bfOpen + chunk.Sum(x => x.OpeningFittingAmount);
                var cfDent = bfDent + chunk.Sum(x => x.DentingCuttingAmount);
                var cfPaint = bfPaint + chunk.Sum(x => x.PaintingAmount);

                var footerReserve = isLast ? (quote.IncludeGst ? 148.0 : 124.0) : 22.0;
                var tableBottomLimit = page.Height.Point - margin - footerReserve;

                y = DrawTablePdf(
                    gfx, quote, settings, cur, chunk, x0, xr, width, y, tableBottomLimit, isCompact,
                    fontBold, fontBody, fontSub, fontWatermark,
                    showBf: !isFirst, bfParts, bfOpen, bfDent, bfPaint,
                    showCf: !isLast, cfParts, cfOpen, cfDent, cfPaint,
                    showTotalsRow: isLast);

                if (isLast)
                {
                    DrawFooterPdf(gfx, quote, settings, cur, x0, xr, width, y + 6, page.Height.Point - margin, fontBold, fontBody, fontSub, fontTitle);
                }

                bfParts = cfParts;
                bfOpen = cfOpen;
                bfDent = cfDent;
                bfPaint = cfPaint;
            }

            document.Save(outputPath);
        }

        private static double DrawFullHeaderPdf(
            XGraphics gfx, InsuranceQuotation quote, BusinessSettings settings,
            double x0, double xr, double width, double y, bool isCompact,
            XFont fontBusiness, XFont fontTitle, XFont fontBold, XFont fontBody, XFont fontSub, XFont fontQNum)
        {
            if (!string.IsNullOrWhiteSpace(settings.GSTIN))
                gfx.DrawString($"GSTIN : {settings.GSTIN}", fontBold, XBrushes.Black, new XRect(x0, y + 8, width * 0.35, 11), XStringFormats.TopLeft);

            if (!string.IsNullOrWhiteSpace(settings.InvocationText))
            {
                gfx.DrawString(settings.InvocationText, fontSub, XBrushes.Black, new XRect(x0, y, width, 10), XStringFormats.TopCenter);
                y += 10;
            }
            else
            {
                y += 2;
            }

            var docTitle = quote.EstimateStage == InsuranceEstimateStage.Supplementary
                ? "SUPPLEMENTARY QUOTATION"
                : "QUOTATION";
            gfx.DrawString(docTitle, fontTitle, XBrushes.Black, new XRect(x0, y, width, 14), XStringFormats.TopCenter);

            if (!string.IsNullOrWhiteSpace(settings.Phone))
                gfx.DrawString($"(M) : {settings.Phone}", fontBold, XBrushes.Black, new XRect(x0, y + 1, width, 11), XStringFormats.TopRight);

            y += 14;
            gfx.DrawString((settings.BusinessName ?? "R. K. MOTORS").ToUpperInvariant(), fontBusiness, XBrushes.Black, new XRect(x0, y, width, 20), XStringFormats.TopCenter);
            y += isCompact ? 18 : 22;

            // Two pill/rounded callout boxes
            var leftBoxW = width * 0.52;
            var gap = 10.0;
            var rightBoxX = x0 + leftBoxW + gap;
            var rightBoxW = xr - rightBoxX;
            var boxH = isCompact ? 24.0 : 28.0;

            gfx.DrawRoundedRectangle(XPens.Black, x0, y, leftBoxW, boxH, 10, 10);
            var tagline = string.IsNullOrWhiteSpace(settings.BusinessTagline)
                ? "Car, Jeep & All Kinds of Four Wheeler Denting, Painting & Service etc."
                : settings.BusinessTagline;
            gfx.DrawString(Truncate(tagline, isCompact ? 62 : 76), fontSub, XBrushes.Black, new XRect(x0 + 6, y + 7, leftBoxW - 12, boxH - 10), XStringFormats.TopCenter);

            gfx.DrawRoundedRectangle(XPens.Black, rightBoxX, y, rightBoxW, boxH, 6, 6);
            var addr = string.IsNullOrWhiteSpace(settings.Address)
                ? "Jaisinghpura Mod, Ajmer Road, Bhankrota, Jaipur"
                : settings.Address;
            gfx.DrawString(Truncate(addr, isCompact ? 54 : 68), fontBold, XBrushes.Black, new XRect(rightBoxX + 6, y + 7, rightBoxW - 12, boxH - 10), XStringFormats.TopCenter);

            y += boxH + 6;

            // Customer & Policy 2-column rounded boxes
            var mGap = 6.0;
            var mLeftW = width * 0.51;
            var mRightX = x0 + mLeftW + mGap;
            var mRightW = xr - mRightX;
            var metaH = isCompact ? 56.0 : 62.0;

            gfx.DrawRoundedRectangle(XPens.Black, x0, y, mLeftW, metaH, 5, 5);
            gfx.DrawRoundedRectangle(XPens.Black, mRightX, y, mRightW, metaH, 5, 5);

            var ly = y + 5;
            gfx.DrawString($"M/s. {Truncate(quote.CustomerName?.ToUpperInvariant(), 42)}", fontBold, XBrushes.Black, new XRect(x0 + 6, ly, mLeftW - 12, 12), XStringFormats.TopLeft);
            ly += 13;
            gfx.DrawString($"Address: {Truncate(DashIfEmpty(quote.Address), 46)}", fontSub, XBrushes.Black, new XRect(x0 + 6, ly, mLeftW - 12, 11), XStringFormats.TopLeft);
            ly += 13;
            gfx.DrawString($"Mob.: {Truncate(DashIfEmpty(quote.Mobile), 16)}", fontBody, XBrushes.Black, new XRect(x0 + 6, ly, mLeftW * 0.5, 11), XStringFormats.TopLeft);
            gfx.DrawString($"Ph.: {Truncate(DashIfEmpty(quote.Phone), 16)}", fontBody, XBrushes.Black, new XRect(x0 + mLeftW * 0.52, ly, mLeftW * 0.44, 11), XStringFormats.TopLeft);
            ly += 13;
            gfx.DrawString($"Eng. No.: {Truncate(DashIfEmpty(quote.EngineNumber), 18)}", fontSub, XBrushes.Black, new XRect(x0 + 6, ly, mLeftW * 0.5, 11), XStringFormats.TopLeft);
            gfx.DrawString($"Ch. No.: {Truncate(DashIfEmpty(quote.ChassisNumber), 18)}", fontSub, XBrushes.Black, new XRect(x0 + mLeftW * 0.52, ly, mLeftW * 0.44, 11), XStringFormats.TopLeft);

            var ry = y + 5;
            gfx.DrawString("Quotation No.", fontBody, XBrushes.Black, new XRect(mRightX + 6, ry, 58, 12), XStringFormats.TopLeft);
            var redBrush = new XSolidBrush(XColor.FromArgb(185, 28, 28));
            gfx.DrawString(DashIfEmpty(quote.QuotationNumber), fontQNum, redBrush, new XRect(mRightX + 62, ry - 1, 75, 13), XStringFormats.TopLeft);
            gfx.DrawString($"Date: {quote.QuotationDate.ToString(settings.DateFormat)}", fontBold, XBrushes.Black, new XRect(mRightX, ry, mRightW - 6, 12), XStringFormats.TopRight);
            ry += 13;
            var pol = string.IsNullOrWhiteSpace(quote.ClaimNumber)
                ? $"Policy No.: {DashIfEmpty(quote.PolicyNumber)}"
                : $"Policy: {DashIfEmpty(quote.PolicyNumber)} | Claim: {quote.ClaimNumber}";
            gfx.DrawString(Truncate(pol, 44), fontBold, XBrushes.Black, new XRect(mRightX + 6, ry, mRightW - 12, 11), XStringFormats.TopLeft);
            ry += 13;
            var ins = string.IsNullOrWhiteSpace(quote.SurveyorName)
                ? $"Ins. at: {DashIfEmpty(quote.InsuranceCompany)}"
                : $"Ins. at: {quote.InsuranceCompany} (Surv: {quote.SurveyorName})";
            gfx.DrawString(Truncate(ins, 44), fontBold, XBrushes.Black, new XRect(mRightX + 6, ry, mRightW - 12, 11), XStringFormats.TopLeft);
            ry += 13;
            gfx.DrawString($"Reg. No.: {Truncate(DashIfEmpty(quote.VehicleRegNumber), 16)}", fontBold, XBrushes.Black, new XRect(mRightX + 6, ry, mRightW * 0.5, 11), XStringFormats.TopLeft);
            var modelKm = string.IsNullOrWhiteSpace(quote.Kilometers) ? DashIfEmpty(quote.VehicleModel) : $"{quote.VehicleModel} ({quote.Kilometers}km)";
            gfx.DrawString($"Model: {Truncate(modelKm, 22)}", fontSub, XBrushes.Black, new XRect(mRightX + mRightW * 0.48, ry, mRightW * 0.49, 11), XStringFormats.TopLeft);

            return y + metaH + 6;
        }

        private static double DrawContinuationHeaderPdf(
            XGraphics gfx, InsuranceQuotation quote, BusinessSettings settings,
            double x0, double xr, double width, double y, int pageNo, int totalPages, XFont fontBold)
        {
            gfx.DrawRectangle(XPens.Black, x0, y, width, 18);
            gfx.DrawString($"{(settings.BusinessName ?? "R. K. MOTORS").ToUpperInvariant()} — QUOTATION #{quote.QuotationNumber} | M/s: {quote.CustomerName} | Reg: {quote.VehicleRegNumber}", fontBold, XBrushes.Black, new XRect(x0 + 6, y + 3, width - 80, 12), XStringFormats.TopLeft);
            gfx.DrawString($"Page {pageNo} of {totalPages}", fontBold, XBrushes.Black, new XRect(x0, y + 3, width - 6, 12), XStringFormats.TopRight);
            return y + 22;
        }

        private static double DrawTablePdf(
            XGraphics gfx, InsuranceQuotation quote, BusinessSettings settings, string cur, List<InsuranceQuotationItem> rows,
            double x0, double xr, double width, double y, double bottomLimit, bool isCompact,
            XFont fontBold, XFont fontBody, XFont fontSub, XFont fontWatermark,
            bool showBf, decimal bfParts, decimal bfOpen, decimal bfDent, decimal bfPaint,
            bool showCf, decimal cfParts, decimal cfOpen, decimal cfDent, decimal cfPaint, bool showTotalsRow)
        {
            double cSno = isCompact ? 24 : 30;
            double cQty = isCompact ? 28 : 36;
            double cAmt = isCompact ? 48 : 62;
            double cOpen = isCompact ? 44 : 56;
            double cDent = isCompact ? 46 : 58;
            double cPaint = isCompact ? 46 : 58;
            double cPart = width - (cSno + cQty + cAmt + cOpen + cDent + cPaint);
            double[] cols = { cSno, cPart, cQty, cAmt, cOpen, cDent, cPaint };

            var tblTop = y;
            var hdrH1 = 13.0;
            var hdrH2 = 13.0;
            var hdrTotalH = hdrH1 + hdrH2;

            var hdrBg = new XSolidBrush(XColor.FromArgb(243, 244, 246));
            var darkBg = new XSolidBrush(XColor.FromArgb(31, 41, 55));

            var labourStartX = x0 + cSno + cPart + cQty + cAmt;
            var labourWidth = cOpen + cDent + cPaint;

            // Draw first 4 headers spanning both rows
            gfx.DrawRectangle(XPens.Black, hdrBg, x0, y, cSno + cPart + cQty + cAmt, hdrTotalH);
            gfx.DrawRectangle(XPens.Black, darkBg, labourStartX, y, labourWidth, hdrH1);
            gfx.DrawRectangle(XPens.Black, hdrBg, labourStartX, y + hdrH1, labourWidth, hdrH2);

            gfx.DrawString("S.No.", fontBold, XBrushes.Black, new XRect(x0, y, cSno, hdrTotalH), XStringFormats.Center);
            gfx.DrawString("PARTICULARS", fontBold, XBrushes.Black, new XRect(x0 + cSno, y, cPart, hdrTotalH), XStringFormats.Center);
            gfx.DrawString("Qty.", fontBold, XBrushes.Black, new XRect(x0 + cSno + cPart, y, cQty, hdrTotalH), XStringFormats.Center);
            gfx.DrawString("Amount", fontBold, XBrushes.Black, new XRect(x0 + cSno + cPart + cQty, y + 3, cAmt, 10), XStringFormats.TopCenter);
            gfx.DrawString("(Parts)", fontSub, XBrushes.Black, new XRect(x0 + cSno + cPart + cQty, y + 13, cAmt, 10), XStringFormats.TopCenter);

            gfx.DrawString("LABOUR  |  CHARGE  |  (AMOUNT)", fontSub, XBrushes.White, new XRect(labourStartX, y, labourWidth, hdrH1), XStringFormats.Center);
            gfx.DrawString("Ope./Fitt", fontSub, XBrushes.Black, new XRect(labourStartX, y + hdrH1, cOpen, hdrH2), XStringFormats.Center);
            gfx.DrawString("Dent/Cutt.", fontSub, XBrushes.Black, new XRect(labourStartX + cOpen, y + hdrH1, cDent, hdrH2), XStringFormats.Center);
            gfx.DrawString("Painting", fontSub, XBrushes.Black, new XRect(labourStartX + cOpen + cDent, y + hdrH1, cPaint, hdrH2), XStringFormats.Center);

            y += hdrTotalH;
            var bodyTop = y;
            var rowH = isCompact ? 13.5 : 15.5;
            var extraRows = (showBf ? 1 : 0) + (showCf ? 1 : 0) + (showTotalsRow ? 1 : 0);
            var minBodyBottom = Math.Max(bodyTop + (rows.Count + extraRows) * rowH, bottomLimit);

            // Subtle diagonal watermark inside items body BEFORE item rows
            var bodyMidX = x0 + width / 2.0;
            var bodyMidY = bodyTop + (minBodyBottom - bodyTop) / 2.0;
            var state = gfx.Save();
            gfx.TranslateTransform(bodyMidX, bodyMidY);
            gfx.RotateTransform(-26);
            gfx.DrawString((settings.BusinessName ?? "R. K. MOTORS").ToUpperInvariant(), fontWatermark,
                new XSolidBrush(XColor.FromArgb(232, 235, 239)), new XRect(-200, -25, 400, 50), XStringFormats.Center);
            gfx.Restore(state);

            if (showBf)
            {
                y = DrawSummaryRowPdf(gfx, x0, y, cols, "Brought Forward (B/F) from Previous Page", bfParts, bfOpen, bfDent, bfPaint, hdrBg, fontSub, isTopRule: false);
            }

            var lightRowPen = new XPen(XColor.FromArgb(215, 219, 224), 0.4);
            foreach (var it in rows)
            {
                var desc = string.IsNullOrWhiteSpace(it.PartMaterialType)
                    ? it.Particulars
                    : $"{it.Particulars} [{it.PartMaterialType}]";
                var qtyText = (it.PartsAmount > 0m || it.PartRate > 0m || it.Quantity != 1m) ? $"{it.Quantity:0.##}" : string.Empty;

                double cx = x0;
                gfx.DrawString(it.SerialNo.ToString(), fontBody, XBrushes.Black, new XRect(cx, y + 2, cols[0], rowH), XStringFormats.TopCenter); cx += cols[0];
                gfx.DrawString(Truncate(desc, isCompact ? 34 : 46), fontBody, XBrushes.Black, new XRect(cx + 4, y + 2, cols[1] - 6, rowH), XStringFormats.TopLeft); cx += cols[1];
                gfx.DrawString(qtyText, fontBody, XBrushes.Black, new XRect(cx, y + 2, cols[2], rowH), XStringFormats.TopCenter); cx += cols[2];
                gfx.DrawString(FmtAmt(it.PartsAmount), fontBold, XBrushes.Black, new XRect(cx, y + 2, cols[3] - 4, rowH), XStringFormats.TopRight); cx += cols[3];
                gfx.DrawString(FmtAmt(it.OpeningFittingAmount), fontBody, XBrushes.Black, new XRect(cx, y + 2, cols[4] - 4, rowH), XStringFormats.TopRight); cx += cols[4];
                gfx.DrawString(FmtAmt(it.DentingCuttingAmount), fontBody, XBrushes.Black, new XRect(cx, y + 2, cols[5] - 4, rowH), XStringFormats.TopRight); cx += cols[5];
                gfx.DrawString(FmtAmt(it.PaintingAmount), fontBody, XBrushes.Black, new XRect(cx, y + 2, cols[6] - 4, rowH), XStringFormats.TopRight);

                y += rowH;
                gfx.DrawLine(lightRowPen, x0, y, xr, y);
            }

            var summarySpace = ((showCf ? 1 : 0) + (showTotalsRow ? 1 : 0)) * rowH;
            var tableBodyEndY = Math.Max(y, minBodyBottom - summarySpace);

            if (showCf)
            {
                tableBodyEndY = DrawSummaryRowPdf(gfx, x0, tableBodyEndY, cols, "Carried Forward (C/F) to Next Page", cfParts, cfOpen, cfDent, cfPaint, hdrBg, fontSub, isTopRule: true);
            }
            if (showTotalsRow)
            {
                tableBodyEndY = DrawSummaryRowPdf(gfx, x0, tableBodyEndY, cols, $"Column Sub-Totals ({cur})", quote.PartsTotal, quote.OpenFitTotal, quote.DentCutTotal, quote.PaintingTotal, hdrBg, fontBold, isTopRule: true);
            }

            // Draw full vertical column dividers cleanly from header through bottom of table
            gfx.DrawRectangle(XPens.Black, x0, tblTop, width, tableBodyEndY - tblTop);
            double divX = x0;
            for (var c = 0; c < cols.Length - 1; c++)
            {
                divX += cols[c];
                var startY = (c >= 4) ? (tblTop + hdrH1) : tblTop;
                gfx.DrawLine(XPens.Black, divX, startY, divX, tableBodyEndY);
            }

            return tableBodyEndY;
        }

        private static double DrawSummaryRowPdf(
            XGraphics gfx, double x0, double y, double[] cols, string label,
            decimal parts, decimal open, decimal dent, decimal paint, XBrush bg, XFont font, bool isTopRule)
        {
            var h = 15.0;
            var totalW = cols.Sum();
            gfx.DrawRectangle(bg, x0, y, totalW, h);
            if (isTopRule) gfx.DrawLine(XPens.Black, x0, y, x0 + totalW, y);
            gfx.DrawLine(XPens.Black, x0, y + h, x0 + totalW, y + h);

            var lblW = cols[0] + cols[1] + cols[2];
            gfx.DrawString(label, font, XBrushes.Black, new XRect(x0 + 4, y + 3, lblW - 8, h), XStringFormats.TopRight);

            var cx = x0 + lblW;
            decimal[] vals = { parts, open, dent, paint };
            for (var i = 0; i < 4; i++)
            {
                gfx.DrawString($"{vals[i]:N2}", font, XBrushes.Black, new XRect(cx, y + 3, cols[3 + i] - 4, h), XStringFormats.TopRight);
                cx += cols[3 + i];
            }

            return y + h;
        }

        private static void DrawFooterPdf(
            XGraphics gfx, InsuranceQuotation quote, BusinessSettings settings, string cur,
            double x0, double xr, double width, double y, double maxBottomY,
            XFont fontBold, XFont fontBody, XFont fontSub, XFont fontTitle)
        {
            var leftW = width * 0.56;
            var gap = 10.0;
            var rightX = x0 + leftW + gap;
            var rightW = xr - rightX;

            var ly = y;
            gfx.DrawString($"Amount in Words: INR {NumberToWordsConverter.ToIndianCurrencyWords(quote.GrandTotal)}", fontBold, XBrushes.Black, new XRect(x0, ly, leftW, 20), XStringFormats.TopLeft);
            ly += 18;

            var terms = string.IsNullOrWhiteSpace(quote.TermsAndConditions)
                ? settings.InsuranceQuotationTerms
                : quote.TermsAndConditions;
            if (!string.IsNullOrWhiteSpace(terms))
            {
                gfx.DrawString("Terms & Conditions :", fontBold, XBrushes.Black, new XRect(x0, ly, leftW, 10), XStringFormats.TopLeft);
                ly += 10;
                var lines = terms.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var line in lines.Take(6))
                {
                    if (ly + 9 > maxBottomY) break;
                    gfx.DrawString(Truncate(line, 74), fontSub, XBrushes.Black, new XRect(x0, ly, leftW, 9), XStringFormats.TopLeft);
                    ly += 9;
                }
            }

            var ry = y;
            var boxTop = ry;
            ry += 5;
            gfx.DrawString("Parts Total:", fontBody, XBrushes.Black, new XRect(rightX + 6, ry, rightW * 0.55, 11), XStringFormats.TopLeft);
            gfx.DrawString($"{cur}{quote.PartsTotal:N2}", fontBold, XBrushes.Black, new XRect(rightX, ry, rightW - 6, 11), XStringFormats.TopRight);
            ry += 13;

            gfx.DrawString("Labour Total:", fontBody, XBrushes.Black, new XRect(rightX + 6, ry, rightW * 0.55, 11), XStringFormats.TopLeft);
            gfx.DrawString($"{cur}{quote.LabourTotal:N2}", fontBold, XBrushes.Black, new XRect(rightX, ry, rightW - 6, 11), XStringFormats.TopRight);
            ry += 13;

            if (quote.IncludeGst)
            {
                gfx.DrawString($"Parts GST ({quote.PartsGstRate:0.##}%):", fontSub, XBrushes.Black, new XRect(rightX + 6, ry, rightW * 0.55, 10), XStringFormats.TopLeft);
                gfx.DrawString($"{cur}{quote.PartsGstAmount:N2}", fontSub, XBrushes.Black, new XRect(rightX, ry, rightW - 6, 10), XStringFormats.TopRight);
                ry += 11;
                gfx.DrawString($"Labour GST ({quote.LabourGstRate:0.##}%):", fontSub, XBrushes.Black, new XRect(rightX + 6, ry, rightW * 0.55, 10), XStringFormats.TopLeft);
                gfx.DrawString($"{cur}{quote.LabourGstAmount:N2}", fontSub, XBrushes.Black, new XRect(rightX, ry, rightW - 6, 10), XStringFormats.TopRight);
                ry += 12;
            }

            gfx.DrawLine(XPens.Black, rightX, ry, xr, ry);
            ry += 4;
            gfx.DrawString(quote.IncludeGst ? "G.Total (Parts+Lab+GST)" : "G.Total (Parts + Labour)", fontBold, XBrushes.Black, new XRect(rightX + 6, ry + 1, rightW * 0.55, 13), XStringFormats.TopLeft);
            gfx.DrawString($"{cur}{quote.GrandTotal:N2}", fontTitle, XBrushes.Black, new XRect(rightX, ry, rightW - 6, 14), XStringFormats.TopRight);
            ry += 18;
            gfx.DrawRectangle(XPens.Black, rightX, boxTop, rightW, ry - boxTop);

            gfx.DrawString($"For : {settings.BusinessName}", fontBold, XBrushes.Black, new XRect(rightX, ry + 16, rightW - 2, 13), XStringFormats.TopRight);
        }

        private static string FmtAmt(decimal val) => val > 0.009m ? $"{val:N2}" : string.Empty;
        private static string DashIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? "-" : s.Trim();
        private static bool IsThermalPaper(PaperSizeOption p) => p == PaperSizeOption.Thermal80mm || p == PaperSizeOption.Thermal58mm;

        private static string Truncate(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s) || s.Length <= maxLen) return s ?? string.Empty;
            return s.Substring(0, maxLen - 2) + "..";
        }

        private static void ConfigurePageSize(PdfPage page, PaperSizeOption size, PageOrientationOption orientation)
        {
            switch (size)
            {
                case PaperSizeOption.A3: page.Size = PdfSharp.PageSize.A3; break;
                case PaperSizeOption.A5: page.Size = PdfSharp.PageSize.A5; break;
                case PaperSizeOption.Letter: page.Size = PdfSharp.PageSize.Letter; break;
                case PaperSizeOption.Legal: page.Size = PdfSharp.PageSize.Legal; break;
                case PaperSizeOption.HalfLetter:
                    page.Width = XUnit.FromMillimeter(139.7);
                    page.Height = XUnit.FromMillimeter(215.9);
                    break;
                case PaperSizeOption.B4: page.Size = PdfSharp.PageSize.B4; break;
                case PaperSizeOption.B5: page.Size = PdfSharp.PageSize.B5; break;
                case PaperSizeOption.Executive: page.Size = PdfSharp.PageSize.Executive; break;
                default: page.Size = PdfSharp.PageSize.A4; break;
            }

            if (orientation == PageOrientationOption.Landscape)
                page.Orientation = PdfSharp.PageOrientation.Landscape;
        }
    }
}
