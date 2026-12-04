using System;
using System.Collections.Generic;
using System.Linq;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using MohitRkMotors.Billing.Core.Models;
using MohitRkMotors.Billing.Core.Services;

namespace MohitRkMotors.Billing.App.Printing
{
    public static class InsuranceQuotationDocumentBuilder
    {
        public static List<UIElement> BuildPreviewPages(InsuranceQuotation quote, BusinessSettings settings, out Size pageSizeDip)
        {
            if (quote == null) throw new ArgumentNullException(nameof(quote));
            if (settings == null) settings = new BusinessSettings();

            InsuranceQuotationCalculator.Calculate(quote);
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
            pageSizeDip = InvoiceDocumentBuilder.GetPageSizeDip(effectiveSize, effectiveOrient);

            var isCompact = effectiveSize == PaperSizeOption.A5 || effectiveSize == PaperSizeOption.HalfLetter ||
                            effectiveOrient == PageOrientationOption.Landscape ||
                            effectiveSize == PaperSizeOption.B5;

            var margin = (isCompact || effectiveOrient == PageOrientationOption.Landscape) ? 14.0 : 22.0;
            var contentWidth = Math.Max(200.0, pageSizeDip.Width - (margin * 2));
            var contentHeight = Math.Max(200.0, pageSizeDip.Height - (margin * 2));
            const double pt = 96.0 / 72.0;

            var isA3 = effectiveSize == PaperSizeOption.A3 || effectiveSize == PaperSizeOption.B4 || effectiveSize == PaperSizeOption.Legal;
            var denseMode = quote.Items != null && quote.Items.Count > 12;
            var fontSize = (isCompact ? (denseMode ? 6.8 : 7.6) : (isA3 ? 10.5 : (denseMode ? 8.2 : 8.8))) * pt;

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
            var pages = new List<UIElement>();
            decimal bfParts = 0m, bfOpen = 0m, bfDent = 0m, bfPaint = 0m;

            for (var p = 0; p < totalPages; p++)
            {
                var chunk = pageChunks[p];
                var isFirst = p == 0;
                var isLast = p == totalPages - 1;

                var cfParts = bfParts + chunk.Sum(x => x.PartsAmount);
                var cfOpen = bfOpen + chunk.Sum(x => x.OpeningFittingAmount);
                var cfDent = bfDent + chunk.Sum(x => x.DentingCuttingAmount);
                var cfPaint = bfPaint + chunk.Sum(x => x.PaintingAmount);

                var root = new StackPanel
                {
                    Width = contentWidth,
                    Background = Brushes.White
                };

                // Centered Document Title above Main Box (exact Real_1 style)
                var topTitleGrid = new Grid { Margin = new Thickness(0, 0, 0, 4) };
                var titleLabel = quote.EstimateStage == InsuranceEstimateStage.Supplementary
                    ? "SUPPLEMENTARY INSURANCE QUOTATION"
                    : "INSURANCE QUOTATION / ESTIMATE";
                topTitleGrid.Children.Add(new TextBlock
                {
                    Text = titleLabel,
                    FontSize = fontSize + 4.0,
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center
                });
                topTitleGrid.Children.Add(new TextBlock
                {
                    Text = totalPages > 1 ? $"Page {p + 1} of {totalPages}" : "Insurance Survey Estimate",
                    FontSize = fontSize - 1.0,
                    FontStyle = FontStyles.Italic,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Bottom
                });
                root.Children.Add(topTitleGrid);

                // Single Connected Outer Box (exact Real_1 GST & Non-GST bill philosophy)
                var mainBox = new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0.9) };
                var boxStack = new StackPanel();

                if (isFirst)
                {
                    AppendConnectedHeaderBoxes(boxStack, quote, settings, fontSize);
                }
                else
                {
                    AppendContinuationMetaStrip(boxStack, quote, settings, fontSize, p + 1, totalPages);
                }

                AppendConnectedItemsTable(
                    boxStack, quote, settings, chunk, fontSize, isCompact, isA3,
                    effectiveOrient == PageOrientationOption.Landscape, contentHeight, denseMode,
                    isFirst && isLast,
                    showBf: !isFirst, bfParts, bfOpen, bfDent, bfPaint,
                    showCf: !isLast, cfParts, cfOpen, cfDent, cfPaint,
                    showTotalsRow: isLast);

                if (isLast)
                {
                    AppendConnectedFooterRow(boxStack, quote, settings, fontSize);
                }

                mainBox.Child = boxStack;
                root.Children.Add(mainBox);

                if (isLast)
                {
                    var sigGrid = new Grid { Margin = new Thickness(6, 8, 6, 0) };
                    sigGrid.Children.Add(new TextBlock
                    {
                        Text = "Customer / Surveyor Signature",
                        FontSize = fontSize - 0.8,
                        VerticalAlignment = VerticalAlignment.Bottom,
                        Margin = new Thickness(0, 22, 0, 0)
                    });
                    var authPanel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
                    authPanel.Children.Add(new TextBlock
                    {
                        Text = $"For : {settings.BusinessName}",
                        FontSize = fontSize + 1.0,
                        FontWeight = FontWeights.Bold,
                        HorizontalAlignment = HorizontalAlignment.Right
                    });
                    authPanel.Children.Add(new TextBlock
                    {
                        Text = "Authorised Signatory",
                        FontSize = fontSize - 0.8,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Margin = new Thickness(0, 18, 0, 0)
                    });
                    sigGrid.Children.Add(authPanel);
                    root.Children.Add(sigGrid);
                }

                root.Measure(new Size(contentWidth, double.PositiveInfinity));
                UIElement fitted = root;
                if (root.DesiredSize.Height > contentHeight)
                {
                    fitted = new Viewbox
                    {
                        Width = contentWidth,
                        Height = contentHeight,
                        Stretch = Stretch.Uniform,
                        StretchDirection = StretchDirection.DownOnly,
                        Child = root
                    };
                }

                var pageHost = new Grid
                {
                    Width = pageSizeDip.Width,
                    Height = pageSizeDip.Height,
                    Background = Brushes.White
                };
                pageHost.Children.Add(new Border
                {
                    Padding = new Thickness(margin),
                    Background = Brushes.White,
                    Child = fitted
                });

                pages.Add(pageHost);

                bfParts = cfParts;
                bfOpen = cfOpen;
                bfDent = cfDent;
                bfPaint = cfPaint;
            }

            return pages;
        }

        public static FixedDocument BuildFixedDocument(InsuranceQuotation quote, BusinessSettings settings)
        {
            var pages = BuildPreviewPages(quote, settings, out var pageSize);

            var doc = new FixedDocument();
            doc.DocumentPaginator.PageSize = pageSize;

            foreach (var pageElement in pages)
            {
                var fixedPage = new FixedPage
                {
                    Width = pageSize.Width,
                    Height = pageSize.Height,
                    Background = Brushes.White
                };
                fixedPage.Children.Add(pageElement);
                fixedPage.Measure(pageSize);
                fixedPage.Arrange(new Rect(new Point(0, 0), pageSize));
                fixedPage.UpdateLayout();

                var content = new PageContent();
                ((IAddChild)content).AddChild(fixedPage);
                doc.Pages.Add(content);
            }

            return doc;
        }

        public static bool PrintQuotation(InsuranceQuotation quote, BusinessSettings settings, bool showDialog = false, string overridePrinterName = null, int copies = 1)
        {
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
            var effectiveSettings = CloneSettingsForPrint(settings, effectiveSize, effectiveOrient);
            var doc = BuildFixedDocument(quote, effectiveSettings);

            var dialog = new PrintDialog();
            var targetPrinter = !string.IsNullOrWhiteSpace(overridePrinterName) ? overridePrinterName : effectiveSettings.DefaultPrinter;
            if (!string.IsNullOrWhiteSpace(targetPrinter))
            {
                try
                {
                    using (var server = new LocalPrintServer())
                    {
                        var queue = server.GetPrintQueues().FirstOrDefault(q =>
                            string.Equals(q.FullName, targetPrinter, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(q.Name, targetPrinter, StringComparison.OrdinalIgnoreCase));
                        if (queue != null)
                            dialog.PrintQueue = queue;
                    }
                }
                catch { }
            }

            try
            {
                var ticket = dialog.PrintTicket ?? new PrintTicket();
                ticket.PageOrientation = effectiveSettings.PaperOrientation == PageOrientationOption.Landscape
                    ? PageOrientation.Landscape
                    : PageOrientation.Portrait;
                ticket.PageMediaSize = MapMediaSize(effectiveSize);
                ticket.CopyCount = Math.Max(1, copies);
                if (dialog.PrintQueue != null)
                {
                    var baseTicket = dialog.PrintQueue.UserPrintTicket ?? dialog.PrintQueue.DefaultPrintTicket;
                    var validated = dialog.PrintQueue.MergeAndValidatePrintTicket(baseTicket, ticket);
                    dialog.PrintTicket = validated.ValidatedPrintTicket ?? ticket;
                }
                else
                {
                    dialog.PrintTicket = ticket;
                }
            }
            catch { }

            if (showDialog && dialog.ShowDialog() != true)
                return false;

            dialog.PrintDocument(doc.DocumentPaginator, $"Quotation-{quote.QuotationNumber}");
            return true;
        }

        private static void AppendConnectedHeaderBoxes(StackPanel boxStack, InsuranceQuotation quote, BusinessSettings settings, double fontSize)
        {
            // Row 1: Seller (58%) | Quotation & Insurance Meta (42%) — exact Real_1 layout preserving GSTIN, State, Phone, Address
            var r1 = new Grid();
            r1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.58, GridUnitType.Star) });
            r1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.42, GridUnitType.Star) });

            var sellerStack = new StackPanel { Margin = new Thickness(6, 5, 6, 5) };
            sellerStack.Children.Add(new TextBlock { Text = (settings.BusinessName ?? "R. K. MOTORS").ToUpperInvariant(), FontSize = fontSize + 4.0, FontWeight = FontWeights.Bold });
            if (!string.IsNullOrWhiteSpace(settings.BusinessTagline))
                sellerStack.Children.Add(new TextBlock { Text = settings.BusinessTagline, FontSize = fontSize - 0.8, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) });
            if (!string.IsNullOrWhiteSpace(settings.Address))
                sellerStack.Children.Add(new TextBlock { Text = settings.Address, FontSize = fontSize - 0.3, TextWrapping = TextWrapping.Wrap });
            if (!string.IsNullOrWhiteSpace(settings.Phone))
                sellerStack.Children.Add(new TextBlock { Text = $"Phone: {settings.Phone}", FontSize = fontSize - 0.3 });

            var gstStateLine = !string.IsNullOrWhiteSpace(settings.GSTIN)
                ? $"GSTIN: {settings.GSTIN}   |   State: {settings.BusinessStateCodeAndName}"
                : $"State: {settings.BusinessStateCodeAndName}";
            sellerStack.Children.Add(new TextBlock { Text = gstStateLine, FontSize = fontSize - 0.2, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 2, 0, 0) });

            var sellerBorder = new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0, 0, 0.8, 0.8), Child = sellerStack };
            Grid.SetColumn(sellerBorder, 0);
            r1.Children.Add(sellerBorder);

            var metaStack = new StackPanel { Margin = new Thickness(6, 5, 6, 5) };
            AddKvRow(metaStack, "Quotation No.:", quote.QuotationNumber, fontSize, true);
            AddKvRow(metaStack, "Date:", quote.QuotationDate.ToString(settings.DateFormat), fontSize, true);
            AddKvRow(metaStack, "Estimate Type:", quote.EstimateStage == InsuranceEstimateStage.Supplementary ? "Supplementary" : "Initial Survey", fontSize - 0.2, false);
            AddKvRow(metaStack, "Policy No.:", string.IsNullOrWhiteSpace(quote.PolicyNumber) ? "-" : quote.PolicyNumber, fontSize - 0.2, true);
            if (!string.IsNullOrWhiteSpace(quote.ClaimNumber))
                AddKvRow(metaStack, "Claim No.:", quote.ClaimNumber, fontSize - 0.3, false);

            var metaBorder = new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0, 0, 0, 0.8), Child = metaStack };
            Grid.SetColumn(metaBorder, 1);
            r1.Children.Add(metaBorder);
            boxStack.Children.Add(r1);

            // Row 2: INSURED / CUSTOMER & INSURER (58%) | VEHICLE DETAILS (42%)
            var r2 = new Grid();
            r2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.58, GridUnitType.Star) });
            r2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.42, GridUnitType.Star) });

            var custStack = new StackPanel { Margin = new Thickness(6, 5, 6, 5) };
            custStack.Children.Add(new TextBlock { Text = "INSURED / CUSTOMER:", FontSize = fontSize - 0.8, FontWeight = FontWeights.Bold });
            custStack.Children.Add(new TextBlock { Text = $"M/s: {quote.CustomerName?.ToUpperInvariant()}", FontSize = fontSize + 0.8, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });

            var phoneJoined = string.Join(" / ", new[] { quote.Mobile, quote.Phone }.Where(x => !string.IsNullOrWhiteSpace(x)));
            var addrPhone = string.Join("   |   ", new[]
            {
                quote.Address,
                string.IsNullOrWhiteSpace(phoneJoined) ? null : $"Mob: {phoneJoined}"
            }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (!string.IsNullOrWhiteSpace(addrPhone))
                custStack.Children.Add(new TextBlock { Text = addrPhone, FontSize = fontSize - 0.3, TextWrapping = TextWrapping.Wrap });

            if (!string.IsNullOrWhiteSpace(quote.InsuranceCompany))
                custStack.Children.Add(new TextBlock { Text = $"Ins. at: {quote.InsuranceCompany}", FontSize = fontSize - 0.2, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) });
            if (!string.IsNullOrWhiteSpace(quote.SurveyorName) || !string.IsNullOrWhiteSpace(quote.SurveyorPhone))
            {
                var surv = string.Join(" - ", new[] { quote.SurveyorName, quote.SurveyorPhone }.Where(x => !string.IsNullOrWhiteSpace(x)));
                custStack.Children.Add(new TextBlock { Text = $"Surveyor: {surv}", FontSize = fontSize - 0.5, TextWrapping = TextWrapping.Wrap });
            }

            var custBorder = new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0, 0, 0.8, 0.8), Child = custStack };
            Grid.SetColumn(custBorder, 0);
            r2.Children.Add(custBorder);

            var vehStack = new StackPanel { Margin = new Thickness(6, 5, 6, 5) };
            vehStack.Children.Add(new TextBlock { Text = "VEHICLE DETAILS:", FontSize = fontSize - 0.8, FontWeight = FontWeights.Bold });
            AddKvRow(vehStack, "Reg. No:", string.IsNullOrWhiteSpace(quote.VehicleRegNumber) ? "-" : quote.VehicleRegNumber, fontSize + 0.3, true);
            AddKvRow(vehStack, "Model:", string.IsNullOrWhiteSpace(quote.VehicleModel) ? "-" : quote.VehicleModel, fontSize - 0.2, false);
            AddKvRow(vehStack, "Odometer:", string.IsNullOrWhiteSpace(quote.Kilometers) ? "-" : $"{quote.Kilometers} km", fontSize - 0.2, false);
            if (!string.IsNullOrWhiteSpace(quote.ChassisNumber))
                AddKvRow(vehStack, "Ch. No.:", quote.ChassisNumber, fontSize - 0.5, false);
            if (!string.IsNullOrWhiteSpace(quote.EngineNumber))
                AddKvRow(vehStack, "Engine No.:", quote.EngineNumber, fontSize - 0.5, false);

            var vehBorder = new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0, 0, 0, 0.8), Child = vehStack };
            Grid.SetColumn(vehBorder, 1);
            r2.Children.Add(vehBorder);
            boxStack.Children.Add(r2);
        }

        private static void AppendContinuationMetaStrip(StackPanel boxStack, InsuranceQuotation quote, BusinessSettings settings, double fontSize, int pageNo, int totalPages)
        {
            var g = new Grid { Margin = new Thickness(6, 4, 6, 4) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new TextBlock
            {
                Text = $"{(settings.BusinessName ?? "R. K. MOTORS").ToUpperInvariant()}  |  Quotation #{quote.QuotationNumber}  |  M/s: {quote.CustomerName}  |  Reg: {quote.VehicleRegNumber}",
                FontSize = fontSize - 0.2,
                FontWeight = FontWeights.Bold
            });
            var pg = new TextBlock { Text = $"Page {pageNo} of {totalPages}", FontSize = fontSize - 0.2, FontWeight = FontWeights.Bold };
            Grid.SetColumn(pg, 1);
            g.Children.Add(pg);

            boxStack.Children.Add(new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0, 0, 0, 0.8),
                Background = new SolidColorBrush(Color.FromRgb(243, 244, 246)),
                Child = g
            });
        }

        private static void AppendConnectedItemsTable(
            StackPanel boxStack, InsuranceQuotation quote, BusinessSettings settings,
            List<InsuranceQuotationItem> rows, double fontSize, bool isCompact, bool isA3,
            bool isLandscape, double availableHeight, bool denseMode, bool isSinglePage,
            bool showBf, decimal bfParts, decimal bfOpen, decimal bfDent, decimal bfPaint,
            bool showCf, decimal cfParts, decimal cfOpen, decimal cfDent, decimal cfPaint,
            bool showTotalsRow)
        {
            const double pt = 96.0 / 72.0;
            var tbl = new Grid();
            tbl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((isCompact ? 22 : 28) * pt) });
            tbl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tbl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((isCompact ? 30 : 38) * pt) });
            tbl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((isCompact ? 54 : 68) * pt) });
            tbl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((isCompact ? 48 : 60) * pt) });
            tbl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((isCompact ? 50 : 62) * pt) });
            tbl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((isCompact ? 50 : 62) * pt) });

            // Clean light-gray Real_1 Header rows (#F3F4F6 background, crisp black borders, NO dark black fill)
            tbl.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            tbl.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            AddHdrCell(tbl, 0, 2, 0, 1, "#", fontSize, isLast: false);
            AddHdrCell(tbl, 0, 2, 1, 1, "Particulars", fontSize, isLast: false);
            AddHdrCell(tbl, 0, 2, 2, 1, "Qty", fontSize, isLast: false);
            AddHdrCell(tbl, 0, 2, 3, 1, "Parts Amt", fontSize, isLast: false);

            AddHdrCell(tbl, 0, 1, 4, 3, "LABOUR CHARGES", fontSize - 0.6, isLast: true);
            AddHdrCell(tbl, 1, 1, 4, 1, "Ope./Fitt", fontSize - 0.5, isLast: false);
            AddHdrCell(tbl, 1, 1, 5, 1, "Dent/Cutt.", fontSize - 0.5, isLast: false);
            AddHdrCell(tbl, 1, 1, 6, 1, "Painting", fontSize - 0.5, isLast: true);

            var rowIdx = 2;
            var vPad = denseMode ? 1.4 : 2.2;

            if (showBf)
            {
                AddSummaryBandRow(tbl, rowIdx++, "Brought Forward (B/F) from Previous Page", bfParts, bfOpen, bfDent, bfPaint, fontSize - 0.5, bottomBorder: 0.6);
            }

            foreach (var it in rows)
            {
                tbl.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var desc = string.IsNullOrWhiteSpace(it.PartMaterialType)
                    ? it.Particulars
                    : $"{it.Particulars} [{it.PartMaterialType}]";
                var qtyText = (it.PartsAmount > 0m || it.PartRate > 0m || it.Quantity != 1m) ? $"{it.Quantity:0.##}" : "-";

                AddDataCell(tbl, rowIdx, 0, it.SerialNo.ToString(), fontSize, TextAlignment.Center, bold: false, isLast: false, vPad);
                AddDataCell(tbl, rowIdx, 1, (desc ?? string.Empty).ToUpperInvariant(), fontSize, TextAlignment.Left, bold: true, isLast: false, vPad);
                AddDataCell(tbl, rowIdx, 2, qtyText, fontSize, TextAlignment.Center, bold: false, isLast: false, vPad);
                AddDataCell(tbl, rowIdx, 3, FmtAmt(it.PartsAmount), fontSize, TextAlignment.Right, bold: it.PartsAmount > 0m, isLast: false, vPad);
                AddDataCell(tbl, rowIdx, 4, FmtAmt(it.OpeningFittingAmount), fontSize, TextAlignment.Right, bold: false, isLast: false, vPad);
                AddDataCell(tbl, rowIdx, 5, FmtAmt(it.DentingCuttingAmount), fontSize, TextAlignment.Right, bold: false, isLast: false, vPad);
                AddDataCell(tbl, rowIdx, 6, FmtAmt(it.PaintingAmount), fontSize, TextAlignment.Right, bold: false, isLast: true, vPad);
                rowIdx++;
            }

            // Clean vertical-bordered spacer keeping page height crisp (exact Real_1 pattern)
            if (isSinglePage)
            {
                var remainingSlots = Math.Max(0, 22 - rows.Count);
                var perSlotHeight = isLandscape ? 4.5 : (isCompact ? 8.0 : (isA3 ? 18.0 : 12.5));
                var maxSpacer = Math.Max(8.0, availableHeight * (isLandscape ? 0.16 : 0.34));
                var spacerHeight = Math.Min(maxSpacer, Math.Max(6.0, remainingSlots * perSlotHeight));
                tbl.RowDefinitions.Add(new RowDefinition { Height = new GridLength(spacerHeight) });
                for (var c = 0; c < 7; c++)
                {
                    var spCell = new Border
                    {
                        BorderBrush = Brushes.Black,
                        BorderThickness = new Thickness(0, 0, c == 6 ? 0 : 0.6, 0.8)
                    };
                    Grid.SetRow(spCell, rowIdx);
                    Grid.SetColumn(spCell, c);
                    tbl.Children.Add(spCell);
                }
                rowIdx++;
            }

            if (showCf)
            {
                AddSummaryBandRow(tbl, rowIdx++, "Carried Forward (C/F) to Next Page", cfParts, cfOpen, cfDent, cfPaint, fontSize - 0.5, bottomBorder: 0);
            }

            if (showTotalsRow)
            {
                AddSummaryBandRow(tbl, rowIdx++, $"Column Totals ({settings.CurrencySymbol})", quote.PartsTotal, quote.OpenFitTotal, quote.DentCutTotal, quote.PaintingTotal, fontSize - 0.2, bottomBorder: 0.8);
            }

            boxStack.Children.Add(tbl);
        }

        private static void AppendConnectedFooterRow(StackPanel boxStack, InsuranceQuotation quote, BusinessSettings settings, double fontSize)
        {
            var cur = settings.CurrencySymbol;
            var r4 = new Grid();
            r4.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.58, GridUnitType.Star) });
            r4.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.42, GridUnitType.Star) });

            var wordsStack = new StackPanel { Margin = new Thickness(6, 5, 6, 5) };
            wordsStack.Children.Add(new TextBlock { Text = "ESTIMATED AMOUNT IN WORDS:", FontSize = fontSize - 0.8, FontWeight = FontWeights.Bold });
            wordsStack.Children.Add(new TextBlock
            {
                Text = $"INR {NumberToWordsConverter.ToIndianCurrencyWords(quote.GrandTotal)}",
                FontSize = fontSize,
                FontWeight = FontWeights.Bold,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 1, 0, 5)
            });

            var terms = string.IsNullOrWhiteSpace(quote.TermsAndConditions)
                ? settings.InsuranceQuotationTerms
                : quote.TermsAndConditions;
            if (!string.IsNullOrWhiteSpace(terms))
            {
                wordsStack.Children.Add(new TextBlock { Text = "TERMS & CONDITIONS:", FontSize = fontSize - 1.0, FontWeight = FontWeights.Bold });
                wordsStack.Children.Add(new TextBlock { Text = terms, FontSize = fontSize - 1.2, TextWrapping = TextWrapping.Wrap });
            }

            if (!string.IsNullOrWhiteSpace(quote.Notes))
            {
                wordsStack.Children.Add(new TextBlock
                {
                    Text = $"Remarks: {quote.Notes}",
                    FontSize = fontSize - 1.0,
                    FontStyle = FontStyles.Italic,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 3, 0, 0)
                });
            }

            var wordsBorder = new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0, 0, 0.8, 0), Child = wordsStack };
            Grid.SetColumn(wordsBorder, 0);
            r4.Children.Add(wordsBorder);

            var totStack = new StackPanel { Margin = new Thickness(6, 5, 6, 5) };
            AddKvRow(totStack, "Parts Total:", $"{cur}{quote.PartsTotal:N2}", fontSize, true);
            AddKvRow(totStack, "Labour Total (Ope/Dent/Paint):", $"{cur}{quote.LabourTotal:N2}", fontSize, true);
            if (quote.IncludeGst)
            {
                AddKvRow(totStack, $"Parts GST ({quote.PartsGstRate:0.##}%):", $"{cur}{quote.PartsGstAmount:N2}", fontSize - 0.2, false);
                AddKvRow(totStack, $"Labour GST ({quote.LabourGstRate:0.##}%):", $"{cur}{quote.LabourGstAmount:N2}", fontSize - 0.2, false);
            }

            var grandBorder = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0, 0.9, 0, 0),
                Margin = new Thickness(0, 4, 0, 0),
                Padding = new Thickness(0, 4, 0, 0)
            };
            var grandRow = new Grid();
            grandRow.Children.Add(new TextBlock
            {
                Text = quote.IncludeGst ? "G.Total (Parts + Labour + GST):" : "G.Total (Parts + Labour):",
                FontSize = fontSize + 0.8,
                FontWeight = FontWeights.Bold
            });
            grandRow.Children.Add(new TextBlock
            {
                Text = $"{cur}{quote.GrandTotal:N2}",
                FontSize = fontSize + 1.8,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Right
            });
            grandBorder.Child = grandRow;
            totStack.Children.Add(grandBorder);

            Grid.SetColumn(totStack, 1);
            r4.Children.Add(totStack);
            boxStack.Children.Add(r4);
        }

        private static void AddKvRow(StackPanel stack, string label, string value, double fontSize, bool boldValue)
        {
            var g = new Grid { Margin = new Thickness(0, 1, 0, 1) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(new TextBlock { Text = label + " ", FontSize = fontSize - 0.2 });
            var val = new TextBlock
            {
                Text = value ?? string.Empty,
                FontSize = fontSize - 0.2,
                FontWeight = boldValue ? FontWeights.Bold : FontWeights.Normal,
                TextAlignment = TextAlignment.Right,
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetColumn(val, 1);
            g.Children.Add(val);
            stack.Children.Add(g);
        }

        private static void AddHdrCell(Grid grid, int row, int rowSpan, int col, int colSpan, string text, double fontSize, bool isLast)
        {
            var b = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0, 0, isLast ? 0 : 0.7, 0.8),
                Background = new SolidColorBrush(Color.FromRgb(243, 244, 246)),
                Padding = new Thickness(3, 3, 3, 3),
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = fontSize - 0.4,
                    FontWeight = FontWeights.Bold,
                    TextAlignment = TextAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetRow(b, row);
            Grid.SetRowSpan(b, rowSpan);
            Grid.SetColumn(b, col);
            Grid.SetColumnSpan(b, colSpan);
            grid.Children.Add(b);
        }

        private static void AddDataCell(Grid grid, int row, int col, string text, double fontSize, TextAlignment align, bool bold, bool isLast, double vPad)
        {
            var b = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0, 0, isLast ? 0 : 0.6, 0),
                Padding = new Thickness(3, vPad, 3, vPad),
                Child = new TextBlock
                {
                    Text = text ?? string.Empty,
                    FontSize = fontSize - 0.3,
                    FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
                    TextAlignment = align,
                    TextWrapping = TextWrapping.Wrap
                }
            };
            Grid.SetRow(b, row);
            Grid.SetColumn(b, col);
            grid.Children.Add(b);
        }

        private static void AddSummaryBandRow(Grid tbl, int row, string label, decimal parts, decimal open, decimal dent, decimal paint, double fontSize, double bottomBorder)
        {
            tbl.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var bg = new SolidColorBrush(Color.FromRgb(243, 244, 246));

            var lblBorder = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0, 0.7, 0.6, bottomBorder),
                Background = bg,
                Padding = new Thickness(5, 3, 5, 3),
                Child = new TextBlock { Text = label, FontSize = fontSize, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Right }
            };
            Grid.SetRow(lblBorder, row);
            Grid.SetColumn(lblBorder, 0);
            Grid.SetColumnSpan(lblBorder, 3);
            tbl.Children.Add(lblBorder);

            decimal[] vals = { parts, open, dent, paint };
            for (var i = 0; i < 4; i++)
            {
                var isLast = i == 3;
                var vb = new Border
                {
                    BorderBrush = Brushes.Black,
                    BorderThickness = new Thickness(0, 0.7, isLast ? 0 : 0.6, bottomBorder),
                    Background = bg,
                    Padding = new Thickness(3, 3, 3, 3),
                    Child = new TextBlock
                    {
                        Text = $"{vals[i]:N2}",
                        FontSize = fontSize,
                        FontWeight = FontWeights.Bold,
                        TextAlignment = TextAlignment.Right
                    }
                };
                Grid.SetRow(vb, row);
                Grid.SetColumn(vb, 3 + i);
                tbl.Children.Add(vb);
            }
        }

        private static string FmtAmt(decimal val) => val > 0.009m ? $"{val:N2}" : string.Empty;

        private static bool IsThermalPaper(PaperSizeOption p)
            => p == PaperSizeOption.Thermal80mm || p == PaperSizeOption.Thermal58mm;

        private static BusinessSettings CloneSettingsForPrint(BusinessSettings s, PaperSizeOption effectivePaper, PageOrientationOption effectiveOrient)
        {
            return new BusinessSettings
            {
                BusinessName = s.BusinessName,
                BusinessTagline = s.BusinessTagline,
                InvocationText = s.InvocationText,
                Address = s.Address,
                Phone = s.Phone,
                GSTIN = s.GSTIN,
                BusinessStateCodeAndName = s.BusinessStateCodeAndName,
                CurrencySymbol = s.CurrencySymbol,
                DateFormat = s.DateFormat,
                PaperSize = effectivePaper,
                PaperOrientation = effectiveOrient,
                DefaultPrinter = s.DefaultPrinter,
                InsuranceQuotationTerms = s.InsuranceQuotationTerms
            };
        }

        private static PageMediaSize MapMediaSize(PaperSizeOption option)
        {
            switch (option)
            {
                case PaperSizeOption.A3: return new PageMediaSize(PageMediaSizeName.ISOA3);
                case PaperSizeOption.A5:
                case PaperSizeOption.A5Landscape: return new PageMediaSize(PageMediaSizeName.ISOA5);
                case PaperSizeOption.Letter: return new PageMediaSize(PageMediaSizeName.NorthAmericaLetter);
                case PaperSizeOption.Legal: return new PageMediaSize(PageMediaSizeName.NorthAmericaLegal);
                case PaperSizeOption.HalfLetter: return new PageMediaSize(PageMediaSizeName.NorthAmericaStatement);
                case PaperSizeOption.B4: return new PageMediaSize(PageMediaSizeName.JISB4);
                case PaperSizeOption.B5: return new PageMediaSize(PageMediaSizeName.JISB5);
                case PaperSizeOption.Executive: return new PageMediaSize(PageMediaSizeName.NorthAmericaExecutive);
                default: return new PageMediaSize(PageMediaSizeName.ISOA4);
            }
        }
    }
}
