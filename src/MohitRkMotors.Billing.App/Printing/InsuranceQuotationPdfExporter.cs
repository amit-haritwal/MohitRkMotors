using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
            var denseMode = quote.Items != null && quote.Items.Count > 12;

            var baseFont = isCompact ? (denseMode ? 6.6 : 7.4) : (isA3 ? 10.2 : (denseMode ? 7.8 : 8.5));
            var fontBusiness = new XFont("Arial", isCompact ? 13 : (isA3 ? 18 : 16), XFontStyle.Bold);
            var fontSub = new XFont("Arial", Math.Max(6.4, baseFont - 1.0), XFontStyle.Regular);
            var fontBold = new XFont("Arial", baseFont, XFontStyle.Bold);
            var fontBody = new XFont("Arial", baseFont, XFontStyle.Regular);
            var fontItalic = new XFont("Arial", Math.Max(6.4, baseFont - 1.0), XFontStyle.Italic);
            var fontTitle = new XFont("Arial", baseFont + 3.0, XFontStyle.Bold);
            var cur = string.Equals(settings.CurrencySymbol, "₹") ? "Rs. " : settings.CurrencySymbol;

            var firstPageCapacity = effectiveOrient == PageOrientationOption.Landscape
                ? (isCompact ? 11 : 16)
                : (isCompact ? 15 : 22);
            var contPageCapacity = effectiveOrient == PageOrientationOption.Landscape
                ? (isCompact ? 16 : 24)
                : (isCompact ? 22 : 32);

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

                var margin = isCompact ? 14.0 : 22.0;
                var x0 = margin;
                var width = page.Width.Point - (margin * 2);
                var xr = x0 + width;
                var midX = x0 + width * 0.58;
                var rw = xr - midX;
                var y = margin;

                // Top centered Title above outer box (exact Real_1 layout)
                var titleLabel = quote.EstimateStage == InsuranceEstimateStage.Supplementary
                    ? "SUPPLEMENTARY INSURANCE QUOTATION"
                    : "INSURANCE QUOTATION / ESTIMATE";
                gfx.DrawString(titleLabel, fontTitle, XBrushes.Black, new XRect(x0, y, width, 16), XStringFormats.TopCenter);
                gfx.DrawString(totalPages > 1 ? $"Page {p + 1} of {totalPages}" : "Insurance Survey Estimate", fontItalic, XBrushes.Black, new XRect(x0, y + 3, width, 12), XStringFormats.TopRight);
                y += 18;

                if (isFirst)
                {
                    y = DrawConnectedHeaderBoxesPdf(gfx, quote, settings, x0, xr, midX, rw, width, y, isCompact, fontBusiness, fontBold, fontBody, fontSub);
                }
                else
                {
                    y = DrawContinuationStripPdf(gfx, quote, settings, x0, width, y, p + 1, totalPages, fontBold);
                }

                var cfParts = bfParts + chunk.Sum(x => x.PartsAmount);
                var cfOpen = bfOpen + chunk.Sum(x => x.OpeningFittingAmount);
                var cfDent = bfDent + chunk.Sum(x => x.DentingCuttingAmount);
                var cfPaint = bfPaint + chunk.Sum(x => x.PaintingAmount);

                var sumReserve = isLast ? (isCompact ? 138.0 : 162.0) : 34.0;
                var bodyTargetBottom = page.Height.Point - margin - sumReserve;

                y = DrawConnectedTablePdf(
                    gfx, settings, cur, chunk, x0, xr, width, y, bodyTargetBottom, isCompact,
                    fontBold, fontBody, fontSub,
                    showBf: !isFirst, bfParts, bfOpen, bfDent, bfPaint,
                    showCf: !isLast, cfParts, cfOpen, cfDent, cfPaint,
                    showTotalsRow: isLast);

                if (isLast)
                {
                    DrawConnectedFooterAndSignatoryPdf(gfx, quote, settings, cur, x0, xr, midX, rw, width, y, fontTitle, fontBold, fontBody, fontSub);
                }

                bfParts = cfParts;
                bfOpen = cfOpen;
                bfDent = cfDent;
                bfPaint = cfPaint;
            }

            document.Save(outputPath);
        }

        private static double DrawConnectedHeaderBoxesPdf(
            XGraphics gfx, InsuranceQuotation quote, BusinessSettings settings,
            double x0, double xr, double midX, double rw, double width, double y, bool isCompact,
            XFont fontBusiness, XFont fontBold, XFont fontBody, XFont fontSub)
        {
            // Row 1: Seller (58%) | Meta (42%) — preserves GSTIN, State, Phone, Address just like Real_1
            var r1Top = y;
            var r1H = isCompact ? 64.0 : 72.0;
            gfx.DrawRectangle(XPens.Black, x0, r1Top, width, r1H);
            gfx.DrawLine(XPens.Black, midX, r1Top, midX, r1Top + r1H);

            double ly = r1Top + 5;
            gfx.DrawString((settings.BusinessName ?? "R. K. MOTORS").ToUpperInvariant(), fontBusiness, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 16), XStringFormats.TopLeft);
            ly += 15;
            if (!string.IsNullOrWhiteSpace(settings.BusinessTagline))
            {
                gfx.DrawString(Truncate(settings.BusinessTagline, 64), fontSub, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 10), XStringFormats.TopLeft);
                ly += 10;
            }
            if (!string.IsNullOrWhiteSpace(settings.Address))
            {
                gfx.DrawString(Truncate(settings.Address, 58), fontSub, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 10), XStringFormats.TopLeft);
                ly += 10;
            }
            if (!string.IsNullOrWhiteSpace(settings.Phone))
            {
                gfx.DrawString($"Phone: {settings.Phone}", fontSub, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 10), XStringFormats.TopLeft);
                ly += 10;
            }
            var gstState = !string.IsNullOrWhiteSpace(settings.GSTIN)
                ? $"GSTIN: {settings.GSTIN}   |   State: {settings.BusinessStateCodeAndName}"
                : $"State: {settings.BusinessStateCodeAndName}";
            gfx.DrawString(gstState, fontBold, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 11), XStringFormats.TopLeft);

            double ry = r1Top + 5;
            DrawKvPdf(gfx, midX, ry, rw, "Quotation No.:", quote.QuotationNumber, fontBody, fontBold); ry += 13;
            DrawKvPdf(gfx, midX, ry, rw, "Date:", quote.QuotationDate.ToString(settings.DateFormat), fontBody, fontBold); ry += 13;
            DrawKvPdf(gfx, midX, ry, rw, "Estimate Type:", quote.EstimateStage == InsuranceEstimateStage.Supplementary ? "Supplementary" : "Initial Survey", fontBody, fontBody); ry += 13;
            DrawKvPdf(gfx, midX, ry, rw, "Policy No.:", DashIfEmpty(quote.PolicyNumber), fontBody, fontBold); ry += 12;
            if (!string.IsNullOrWhiteSpace(quote.ClaimNumber))
                DrawKvPdf(gfx, midX, ry, rw, "Claim No.:", quote.ClaimNumber, fontSub, fontSub);

            y += r1H;

            // Row 2: INSURED / CUSTOMER (58%) | VEHICLE DETAILS (42%)
            var r2H = isCompact ? 62.0 : 68.0;
            gfx.DrawRectangle(XPens.Black, x0, y, width, r2H);
            gfx.DrawLine(XPens.Black, midX, y, midX, y + r2H);

            ly = y + 4;
            gfx.DrawString("INSURED / CUSTOMER:", fontSub, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 10), XStringFormats.TopLeft); ly += 11;
            gfx.DrawString($"M/s: {Truncate(quote.CustomerName?.ToUpperInvariant(), 48)}", fontBold, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 12), XStringFormats.TopLeft); ly += 12;
            var phoneJoined = string.Join(" / ", new[] { quote.Mobile, quote.Phone }.Where(x => !string.IsNullOrWhiteSpace(x)));
            var addrPhone = string.Join("  |  ", new[] { quote.Address, string.IsNullOrWhiteSpace(phoneJoined) ? null : $"Mob: {phoneJoined}" }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (!string.IsNullOrWhiteSpace(addrPhone))
            {
                gfx.DrawString(Truncate(addrPhone, 58), fontSub, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 10), XStringFormats.TopLeft);
                ly += 11;
            }
            if (!string.IsNullOrWhiteSpace(quote.InsuranceCompany))
            {
                gfx.DrawString($"Ins. at: {Truncate(quote.InsuranceCompany, 48)}", fontBold, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 11), XStringFormats.TopLeft);
                ly += 11;
            }
            if (!string.IsNullOrWhiteSpace(quote.SurveyorName) || !string.IsNullOrWhiteSpace(quote.SurveyorPhone))
            {
                var surv = string.Join(" - ", new[] { quote.SurveyorName, quote.SurveyorPhone }.Where(x => !string.IsNullOrWhiteSpace(x)));
                gfx.DrawString($"Surveyor: {Truncate(surv, 46)}", fontSub, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 10), XStringFormats.TopLeft);
            }

            ry = y + 4;
            gfx.DrawString("VEHICLE DETAILS:", fontSub, XBrushes.Black, new XRect(midX + 6, ry, rw - 12, 10), XStringFormats.TopLeft); ry += 11;
            DrawKvPdf(gfx, midX, ry, rw, "Reg. No:", DashIfEmpty(quote.VehicleRegNumber), fontBody, fontBold); ry += 12;
            DrawKvPdf(gfx, midX, ry, rw, "Model:", DashIfEmpty(quote.VehicleModel), fontBody, fontBody); ry += 12;
            DrawKvPdf(gfx, midX, ry, rw, "Odometer:", string.IsNullOrWhiteSpace(quote.Kilometers) ? "-" : $"{quote.Kilometers} km", fontSub, fontSub); ry += 11;
            var engCh = string.Join(" / ", new[] { quote.ChassisNumber, quote.EngineNumber }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (!string.IsNullOrWhiteSpace(engCh))
                DrawKvPdf(gfx, midX, ry, rw, "Ch./Eng.:", engCh, fontSub, fontSub);

            return y + r2H;
        }

        private static double DrawContinuationStripPdf(
            XGraphics gfx, InsuranceQuotation quote, BusinessSettings settings,
            double x0, double width, double y, int pageNo, int totalPages, XFont fontBold)
        {
            var bg = new XSolidBrush(XColor.FromArgb(243, 244, 246));
            gfx.DrawRectangle(XPens.Black, bg, x0, y, width, 18);
            gfx.DrawString($"{(settings.BusinessName ?? "R. K. MOTORS").ToUpperInvariant()}  |  Quotation #{quote.QuotationNumber}  |  M/s: {quote.CustomerName}  |  Reg: {quote.VehicleRegNumber}",
                fontBold, XBrushes.Black, new XRect(x0 + 6, y + 3, width - 80, 12), XStringFormats.TopLeft);
            gfx.DrawString($"Page {pageNo} of {totalPages}", fontBold, XBrushes.Black, new XRect(x0, y + 3, width - 6, 12), XStringFormats.TopRight);
            return y + 18;
        }

        private static double DrawConnectedTablePdf(
            XGraphics gfx, BusinessSettings settings, string cur, List<InsuranceQuotationItem> rows,
            double x0, double xr, double width, double y, double bodyTargetBottom, bool isCompact,
            XFont fontBold, XFont fontBody, XFont fontSub,
            bool showBf, decimal bfParts, decimal bfOpen, decimal bfDent, decimal bfPaint,
            bool showCf, decimal cfParts, decimal cfOpen, decimal cfDent, decimal cfPaint,
            bool showTotalsRow)
        {
            double cIdx = isCompact ? 20 : 26;
            double cQty = isCompact ? 28 : 36;
            double cParts = isCompact ? 50 : 64;
            double cOpen = isCompact ? 46 : 58;
            double cDent = isCompact ? 48 : 60;
            double cPaint = isCompact ? 48 : 60;
            double cDesc = width - (cIdx + cQty + cParts + cOpen + cDent + cPaint);
            double[] cols = { cIdx, cDesc, cQty, cParts, cOpen, cDent, cPaint };

            var hdrBg = new XSolidBrush(XColor.FromArgb(243, 244, 246));
            var hdrH1 = 12.0;
            var hdrH2 = 12.0;
            var hdrTotalH = hdrH1 + hdrH2;

            gfx.DrawRectangle(XPens.Black, hdrBg, x0, y, width, hdrTotalH);

            var labourStartX = x0 + cIdx + cDesc + cQty + cParts;
            gfx.DrawLine(XPens.Black, labourStartX, y + hdrH1, xr, y + hdrH1);

            gfx.DrawString("#", fontBold, XBrushes.Black, new XRect(x0, y, cIdx, hdrTotalH), XStringFormats.Center);
            gfx.DrawString("Particulars", fontBold, XBrushes.Black, new XRect(x0 + cIdx, y, cDesc, hdrTotalH), XStringFormats.Center);
            gfx.DrawString("Qty", fontBold, XBrushes.Black, new XRect(x0 + cIdx + cDesc, y, cQty, hdrTotalH), XStringFormats.Center);
            gfx.DrawString("Parts Amt", fontBold, XBrushes.Black, new XRect(x0 + cIdx + cDesc + cQty, y, cParts, hdrTotalH), XStringFormats.Center);

            gfx.DrawString("LABOUR CHARGES", fontSub, XBrushes.Black, new XRect(labourStartX, y, cOpen + cDent + cPaint, hdrH1), XStringFormats.Center);
            gfx.DrawString("Ope./Fitt", fontSub, XBrushes.Black, new XRect(labourStartX, y + hdrH1, cOpen, hdrH2), XStringFormats.Center);
            gfx.DrawString("Dent/Cutt.", fontSub, XBrushes.Black, new XRect(labourStartX + cOpen, y + hdrH1, cDent, hdrH2), XStringFormats.Center);
            gfx.DrawString("Painting", fontSub, XBrushes.Black, new XRect(labourStartX + cOpen + cDent, y + hdrH1, cPaint, hdrH2), XStringFormats.Center);

            double hx = x0;
            for (var i = 0; i < cols.Length - 1; i++)
            {
                hx += cols[i];
                var topLineY = (i >= 4) ? (y + hdrH1) : y;
                gfx.DrawLine(XPens.Black, hx, topLineY, hx, y + hdrTotalH);
            }

            y += hdrTotalH;
            var bodyTop = y;

            if (showBf)
            {
                y = DrawSummaryRowPdf(gfx, x0, y, cols, "Brought Forward (B/F) from Previous Page", bfParts, bfOpen, bfDent, bfPaint, hdrBg, fontSub);
            }

            var rowH = isCompact ? 13.0 : 15.0;
            foreach (var it in rows)
            {
                var desc = string.IsNullOrWhiteSpace(it.PartMaterialType)
                    ? it.Particulars
                    : $"{it.Particulars} [{it.PartMaterialType}]";
                var qtyText = (it.PartsAmount > 0m || it.PartRate > 0m || it.Quantity != 1m) ? $"{it.Quantity:0.##}" : "-";

                double cx = x0;
                gfx.DrawString(it.SerialNo.ToString(), fontBody, XBrushes.Black, new XRect(cx, y + 2, cols[0], rowH), XStringFormats.TopCenter); cx += cols[0];
                gfx.DrawString(Truncate((desc ?? string.Empty).ToUpperInvariant(), isCompact ? 34 : 44), fontBold, XBrushes.Black, new XRect(cx + 3, y + 2, cols[1] - 6, rowH), XStringFormats.TopLeft); cx += cols[1];
                gfx.DrawString(qtyText, fontBody, XBrushes.Black, new XRect(cx, y + 2, cols[2], rowH), XStringFormats.TopCenter); cx += cols[2];
                gfx.DrawString(FmtAmt(it.PartsAmount), fontBold, XBrushes.Black, new XRect(cx, y + 2, cols[3] - 3, rowH), XStringFormats.TopRight); cx += cols[3];
                gfx.DrawString(FmtAmt(it.OpeningFittingAmount), fontBody, XBrushes.Black, new XRect(cx, y + 2, cols[4] - 3, rowH), XStringFormats.TopRight); cx += cols[4];
                gfx.DrawString(FmtAmt(it.DentingCuttingAmount), fontBody, XBrushes.Black, new XRect(cx, y + 2, cols[5] - 3, rowH), XStringFormats.TopRight); cx += cols[5];
                gfx.DrawString(FmtAmt(it.PaintingAmount), fontBody, XBrushes.Black, new XRect(cx, y + 2, cols[6] - 3, rowH), XStringFormats.TopRight);
                y += rowH;
            }

            var footerBandReserve = (showCf || showTotalsRow) ? 16.0 : 0.0;
            var bodyEnd = Math.Max(y + 10.0, bodyTargetBottom - footerBandReserve);

            gfx.DrawRectangle(XPens.Black, x0, bodyTop, width, bodyEnd - bodyTop);
            double divX = x0;
            for (var c = 0; c < cols.Length - 1; c++)
            {
                divX += cols[c];
                gfx.DrawLine(XPens.Black, divX, bodyTop, divX, bodyEnd);
            }

            if (showCf)
            {
                bodyEnd = DrawSummaryRowPdf(gfx, x0, bodyEnd, cols, "Carried Forward (C/F) to Next Page", cfParts, cfOpen, cfDent, cfPaint, hdrBg, fontSub);
            }
            if (showTotalsRow)
            {
                bodyEnd = DrawSummaryRowPdf(gfx, x0, bodyEnd, cols, $"Column Totals ({cur})", quote.PartsTotal, quote.OpenFitTotal, quote.DentCutTotal, quote.PaintingTotal, hdrBg, fontBold);
            }

            return bodyEnd;
        }

        private static double DrawSummaryRowPdf(
            XGraphics gfx, double x0, double y, double[] cols, string label,
            decimal parts, decimal open, decimal dent, decimal paint, XBrush bg, XFont font)
        {
            var h = 16.0;
            var totalW = cols.Sum();
            gfx.DrawRectangle(XPens.Black, bg, x0, y, totalW, h);

            var lblW = cols[0] + cols[1] + cols[2];
            gfx.DrawString(label, font, XBrushes.Black, new XRect(x0 + 4, y + 3, lblW - 8, h), XStringFormats.TopRight);

            var cx = x0 + lblW;
            decimal[] vals = { parts, open, dent, paint };
            for (var i = 0; i < 4; i++)
            {
                gfx.DrawLine(XPens.Black, cx, y, cx, y + h);
                gfx.DrawString($"{vals[i]:N2}", font, XBrushes.Black, new XRect(cx, y + 3, cols[3 + i] - 3, h), XStringFormats.TopRight);
                cx += cols[3 + i];
            }

            return y + h;
        }

        private static void DrawConnectedFooterAndSignatoryPdf(
            XGraphics gfx, InsuranceQuotation quote, BusinessSettings settings, string cur,
            double x0, double xr, double midX, double rw, double width, double sumTop,
            XFont fontTitle, XFont fontBold, XFont fontBody, XFont fontSub)
        {
            var ry = sumTop + 6;
            DrawKvPdf(gfx, midX, ry, rw, "Parts Total:", $"{cur}{quote.PartsTotal:N2}", fontBody, fontBold); ry += 13;
            DrawKvPdf(gfx, midX, ry, rw, "Labour Total:", $"{cur}{quote.LabourTotal:N2}", fontBody, fontBold); ry += 13;

            if (quote.IncludeGst)
            {
                DrawKvPdf(gfx, midX, ry, rw, $"Parts GST ({quote.PartsGstRate:0.##}%):", $"{cur}{quote.PartsGstAmount:N2}", fontBody, fontBody); ry += 12;
                DrawKvPdf(gfx, midX, ry, rw, $"Labour GST ({quote.LabourGstRate:0.##}%):", $"{cur}{quote.LabourGstAmount:N2}", fontBody, fontBody); ry += 12;
            }

            gfx.DrawLine(XPens.Black, midX, ry + 2, xr, ry + 2);
            ry += 6;
            gfx.DrawString(quote.IncludeGst ? "G.Total (Incl. GST):" : "G.Total (Parts + Labour):", fontBold, XBrushes.Black, new XRect(midX + 6, ry + 1, rw * 0.55, 13), XStringFormats.TopLeft);
            gfx.DrawString($"{cur}{quote.GrandTotal:N2}", fontTitle, XBrushes.Black, new XRect(midX, ry, rw - 6, 14), XStringFormats.TopRight);
            ry += 18;

            var ly = sumTop + 6;
            gfx.DrawString("ESTIMATED AMOUNT IN WORDS:", fontSub, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 10), XStringFormats.TopLeft); ly += 11;
            gfx.DrawString($"INR {NumberToWordsConverter.ToIndianCurrencyWords(quote.GrandTotal)}", fontBold, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 22), XStringFormats.TopLeft); ly += 22;

            var terms = string.IsNullOrWhiteSpace(quote.TermsAndConditions)
                ? settings.InsuranceQuotationTerms
                : quote.TermsAndConditions;
            if (!string.IsNullOrWhiteSpace(terms))
            {
                gfx.DrawString("TERMS & CONDITIONS:", fontSub, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 10), XStringFormats.TopLeft); ly += 10;
                var termLines = terms.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var line in termLines.Take(5))
                {
                    gfx.DrawString(Truncate(line, 66), fontSub, XBrushes.Black, new XRect(x0 + 6, ly, (midX - x0) - 12, 9), XStringFormats.TopLeft);
                    ly += 9;
                }
            }

            if (!string.IsNullOrWhiteSpace(quote.Notes))
            {
                gfx.DrawString($"Remarks: {Truncate(quote.Notes, 58)}", fontSub, XBrushes.Black, new XRect(x0 + 6, ly + 1, (midX - x0) - 12, 10), XStringFormats.TopLeft);
                ly += 11;
            }

            var sumH = Math.Max(ry - sumTop, (ly + 4) - sumTop);
            gfx.DrawRectangle(XPens.Black, x0, sumTop, width, sumH);
            gfx.DrawLine(XPens.Black, midX, sumTop, midX, sumTop + sumH);
            var y = sumTop + sumH;

            gfx.DrawString("Customer / Surveyor Signature", fontSub, XBrushes.Black, new XRect(x0 + 6, y + 26, 160, 12), XStringFormats.TopLeft);
            gfx.DrawString($"For : {settings.BusinessName}", fontBold, XBrushes.Black, new XRect(x0, y + 8, width - 6, 13), XStringFormats.TopRight);
            gfx.DrawString("Authorised Signatory", fontSub, XBrushes.Black, new XRect(x0, y + 26, width - 6, 11), XStringFormats.TopRight);
        }

        private static void DrawKvPdf(XGraphics gfx, double x, double y, double w, string label, string value, XFont labelFont, XFont valFont)
        {
            gfx.DrawString(label, labelFont, XBrushes.Black, new XRect(x + 6, y, w * 0.45, 12), XStringFormats.TopLeft);
            gfx.DrawString(Truncate(value ?? string.Empty, 28), valFont, XBrushes.Black, new XRect(x, y, w - 6, 12), XStringFormats.TopRight);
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
