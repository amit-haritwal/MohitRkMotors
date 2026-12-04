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

            var margin = isCompact ? 16.0 : 24.0;
            var contentWidth = Math.Max(200.0, pageSizeDip.Width - (margin * 2));
            var contentHeight = Math.Max(200.0, pageSizeDip.Height - (margin * 2));
            const double pt = 96.0 / 72.0;

            var isA3 = effectiveSize == PaperSizeOption.A3 || effectiveSize == PaperSizeOption.B4 || effectiveSize == PaperSizeOption.Legal;
            var fontSize = (isCompact ? 7.6 : (isA3 ? 10.2 : 8.6)) * pt;

            // Chunk rows cleanly across pages so large 25-40 item accident claims never overflow or cram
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
            var pages = new List<UIElement>();
            decimal bfParts = 0m, bfOpen = 0m, bfDent = 0m, bfPaint = 0m;

            for (var p = 0; p < totalPages; p++)
            {
                var chunk = pageChunks[p];
                var isFirst = p == 0;
                var isLast = p == totalPages - 1;

                var root = new StackPanel
                {
                    Width = contentWidth,
                    Background = Brushes.White
                };

                if (isFirst)
                {
                    root.Children.Add(BuildFullHeader(quote, settings, fontSize));
                }
                else
                {
                    root.Children.Add(BuildContinuationHeader(quote, settings, fontSize, p + 1, totalPages));
                }

                var cfParts = bfParts + chunk.Sum(x => x.PartsAmount);
                var cfOpen = bfOpen + chunk.Sum(x => x.OpeningFittingAmount);
                var cfDent = bfDent + chunk.Sum(x => x.DentingCuttingAmount);
                var cfPaint = bfPaint + chunk.Sum(x => x.PaintingAmount);

                var minRows = isFirst && isLast ? (isCompact ? 11 : 17) : (isLast ? 8 : chunk.Count);
                root.Children.Add(BuildItemsTableWithWatermark(
                    quote, settings, chunk, fontSize, isCompact,
                    minRows,
                    showBf: !isFirst, bfParts, bfOpen, bfDent, bfPaint,
                    showCf: !isLast, cfParts, cfOpen, cfDent, cfPaint,
                    showTotalsRow: isLast));

                if (isLast)
                {
                    root.Children.Add(BuildFooterAndTerms(quote, settings, fontSize));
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

        private static UIElement BuildFullHeader(InsuranceQuotation quote, BusinessSettings settings, double fontSize)
        {
            var container = new StackPanel();

            // Top line: GSTIN (Left) | Invocation + QUOTATION (Center) | Mobile (Right)
            var topBar = new Grid { Margin = new Thickness(0, 0, 0, 2) };
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            if (!string.IsNullOrWhiteSpace(settings.GSTIN))
            {
                var gstTxt = new TextBlock
                {
                    Text = $"GSTIN : {settings.GSTIN}",
                    FontSize = fontSize - 0.8,
                    FontWeight = FontWeights.Bold,
                    VerticalAlignment = VerticalAlignment.Bottom
                };
                Grid.SetColumn(gstTxt, 0);
                topBar.Children.Add(gstTxt);
            }

            var centerTop = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            if (!string.IsNullOrWhiteSpace(settings.InvocationText))
            {
                centerTop.Children.Add(new TextBlock
                {
                    Text = settings.InvocationText,
                    FontSize = fontSize - 1.4,
                    HorizontalAlignment = HorizontalAlignment.Center
                });
            }
            var titleText = quote.EstimateStage == InsuranceEstimateStage.Supplementary
                ? "SUPPLEMENTARY QUOTATION"
                : "QUOTATION";
            centerTop.Children.Add(new TextBlock
            {
                Text = titleText,
                FontSize = fontSize + 1.5,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            Grid.SetColumn(centerTop, 1);
            topBar.Children.Add(centerTop);

            if (!string.IsNullOrWhiteSpace(settings.Phone))
            {
                var mobTxt = new TextBlock
                {
                    Text = $"(M) : {settings.Phone}",
                    FontSize = fontSize - 0.8,
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Bottom
                };
                Grid.SetColumn(mobTxt, 2);
                topBar.Children.Add(mobTxt);
            }

            container.Children.Add(topBar);

            // Huge centered shop banner (matches pad's bold R. K. MOTORS header)
            container.Children.Add(new TextBlock
            {
                Text = (settings.BusinessName ?? "R. K. MOTORS").ToUpperInvariant(),
                FontSize = fontSize + 12.0,
                FontWeight = FontWeights.ExtraBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 4)
            });

            // Two rounded callout boxes matching pad (Left: Service tagline | Right: Workshop Address)
            var pillGrid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            pillGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
            pillGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            pillGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

            var taglineBox = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0.9),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(8, 4, 8, 4),
                Child = new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(settings.BusinessTagline)
                        ? "Car, Jeep & All Kinds of Four Wheeler Denting, Painting & Service etc."
                        : settings.BusinessTagline,
                    FontSize = fontSize - 0.8,
                    FontWeight = FontWeights.SemiBold,
                    TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetColumn(taglineBox, 0);
            pillGrid.Children.Add(taglineBox);

            var addrBox = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0.9),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 4, 8, 4),
                Child = new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(settings.Address)
                        ? "Jaisinghpura Mod, Ajmer Road, Bhankrota, Jaipur"
                        : settings.Address,
                    FontSize = fontSize - 0.5,
                    FontWeight = FontWeights.Bold,
                    TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetColumn(addrBox, 2);
            pillGrid.Children.Add(addrBox);
            container.Children.Add(pillGrid);

            // 2-Box Customer & Policy/Vehicle Info matching physical pad fields
            var metaGrid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.02, GridUnitType.Star) });
            metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.98, GridUnitType.Star) });

            // Left Box: M/s, Address, Mob/Ph, Engine No/Ch. No
            var leftStack = new StackPanel();
            leftStack.Children.Add(MakeLabelValueLine("M/s.", quote.CustomerName?.ToUpperInvariant(), fontSize, boldVal: true));
            leftStack.Children.Add(MakeLabelValueLine("Address", quote.Address, fontSize - 0.5, boldVal: false));
            leftStack.Children.Add(MakeTwoColLine("Mob.", quote.Mobile, "Ph.", quote.Phone, fontSize - 0.5));
            leftStack.Children.Add(MakeTwoColLine("Engine No.", quote.EngineNumber, "Ch. No.", quote.ChassisNumber, fontSize - 0.6));

            var leftBorder = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0.9),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(7, 5, 7, 5),
                Child = leftStack
            };
            Grid.SetColumn(leftBorder, 0);
            metaGrid.Children.Add(leftBorder);

            // Right Box: Quotation No/Date, Policy No/Claim No, Ins. at, Reg. No/Model/Kms
            var rightStack = new StackPanel();
            rightStack.Children.Add(MakeQuotationNoDateLine(quote.QuotationNumber, quote.QuotationDate.ToString(settings.DateFormat), fontSize));
            var polText = string.IsNullOrWhiteSpace(quote.ClaimNumber)
                ? quote.PolicyNumber
                : $"{quote.PolicyNumber}   |   Claim: {quote.ClaimNumber}";
            rightStack.Children.Add(MakeLabelValueLine("Policy No.", polText, fontSize - 0.4, boldVal: true));
            var insText = string.IsNullOrWhiteSpace(quote.SurveyorName)
                ? quote.InsuranceCompany
                : $"{quote.InsuranceCompany}  (Surv: {quote.SurveyorName})";
            rightStack.Children.Add(MakeLabelValueLine("Ins. at", insText, fontSize - 0.4, boldVal: true));
            rightStack.Children.Add(MakeTwoColLine("Reg. No.", quote.VehicleRegNumber, "Model", string.IsNullOrWhiteSpace(quote.Kilometers) ? quote.VehicleModel : $"{quote.VehicleModel} ({quote.Kilometers} km)", fontSize - 0.4, boldLeft: true));

            var rightBorder = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0.9),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(7, 5, 7, 5),
                Child = rightStack
            };
            Grid.SetColumn(rightBorder, 2);
            metaGrid.Children.Add(rightBorder);

            container.Children.Add(metaGrid);
            return container;
        }

        private static UIElement BuildContinuationHeader(InsuranceQuotation quote, BusinessSettings settings, double fontSize, int pageNo, int totalPages)
        {
            var border = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0.9),
                Padding = new Thickness(6, 4, 6, 4),
                Margin = new Thickness(0, 0, 0, 4)
            };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            g.Children.Add(new TextBlock
            {
                Text = $"{(settings.BusinessName ?? "R. K. MOTORS").ToUpperInvariant()}  —  QUOTATION #{quote.QuotationNumber}  |  M/s: {quote.CustomerName}  |  Reg: {quote.VehicleRegNumber}",
                FontSize = fontSize - 0.3,
                FontWeight = FontWeights.Bold
            });
            var pageTxt = new TextBlock
            {
                Text = $"Page {pageNo} of {totalPages}",
                FontSize = fontSize - 0.3,
                FontWeight = FontWeights.Bold
            };
            Grid.SetColumn(pageTxt, 1);
            g.Children.Add(pageTxt);
            border.Child = g;
            return border;
        }

        private static UIElement BuildItemsTableWithWatermark(
            InsuranceQuotation quote, BusinessSettings settings, List<InsuranceQuotationItem> rows, double fontSize, bool isCompact,
            int minRows, bool showBf, decimal bfParts, decimal bfOpen, decimal bfDent, decimal bfPaint,
            bool showCf, decimal cfParts, decimal cfOpen, decimal cfDent, decimal cfPaint, bool showTotalsRow)
        {
            const double pt = 96.0 / 72.0;
            var outer = new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0.9) };
            var hostGrid = new Grid();

            // Background Watermark spanning item area
            var watermark = new TextBlock
            {
                Text = (settings.BusinessName ?? "R. K. MOTORS").ToUpperInvariant(),
                FontSize = fontSize + 22,
                FontWeight = FontWeights.ExtraBold,
                Foreground = new SolidColorBrush(Color.FromRgb(235, 237, 240)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new RotateTransform(-26)
            };
            hostGrid.Children.Add(watermark);

            var tbl = new Grid();
            tbl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((isCompact ? 26 : 32) * pt) });
            tbl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tbl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((isCompact ? 30 : 38) * pt) });
            tbl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((isCompact ? 50 : 64) * pt) });
            tbl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((isCompact ? 46 : 58) * pt) });
            tbl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((isCompact ? 48 : 60) * pt) });
            tbl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((isCompact ? 48 : 60) * pt) });

            // Header Row 0: Super header above cols 4-6 ("LABOUR CHARGE (AMOUNT)")
            tbl.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            tbl.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            AddGroupedHeaderCell(tbl, 0, 2, 0, 1, "S.No.", fontSize - 0.5);
            AddGroupedHeaderCell(tbl, 0, 2, 1, 1, "PARTICULARS", fontSize - 0.3);
            AddGroupedHeaderCell(tbl, 0, 2, 2, 1, "Qty.", fontSize - 0.5);
            AddGroupedHeaderCell(tbl, 0, 2, 3, 1, "Amount\n(Parts)", fontSize - 0.5);

            // Top dark bar for Labour Charge columns (matches R. K. MOTORS pad)
            AddDarkBannerHeader(tbl, 0, 4, 3, "LABOUR   |   CHARGE   |   (AMOUNT)", fontSize - 0.8);
            AddSubHeaderCell(tbl, 1, 4, "Ope./Fitt", fontSize - 0.7, isLast: false);
            AddSubHeaderCell(tbl, 1, 5, "Dent/Cutt.", fontSize - 0.7, isLast: false);
            AddSubHeaderCell(tbl, 1, 6, "Painting", fontSize - 0.7, isLast: true);

            var rowIdx = 2;
            var cur = settings.CurrencySymbol;

            if (showBf)
            {
                AddSummaryBandRow(tbl, rowIdx++, "Brought Forward (B/F) from Previous Page", bfParts, bfOpen, bfDent, bfPaint, fontSize - 0.7, isHighlight: false);
            }

            foreach (var it in rows)
            {
                tbl.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var desc = string.IsNullOrWhiteSpace(it.PartMaterialType)
                    ? it.Particulars
                    : $"{it.Particulars} [{it.PartMaterialType}]";
                var qtyText = (it.PartsAmount > 0m || it.PartRate > 0m || it.Quantity != 1m)
                    ? $"{it.Quantity:0.##}"
                    : string.Empty;

                AddItemCell(tbl, rowIdx, 0, it.SerialNo.ToString(), fontSize - 0.3, TextAlignment.Center, bold: false, isLast: false);
                AddItemCell(tbl, rowIdx, 1, desc, fontSize - 0.2, TextAlignment.Left, bold: false, isLast: false);
                AddItemCell(tbl, rowIdx, 2, qtyText, fontSize - 0.3, TextAlignment.Center, bold: false, isLast: false);
                AddItemCell(tbl, rowIdx, 3, FmtAmt(it.PartsAmount), fontSize - 0.2, TextAlignment.Right, bold: it.PartsAmount > 0m, isLast: false);
                AddItemCell(tbl, rowIdx, 4, FmtAmt(it.OpeningFittingAmount), fontSize - 0.2, TextAlignment.Right, bold: false, isLast: false);
                AddItemCell(tbl, rowIdx, 5, FmtAmt(it.DentingCuttingAmount), fontSize - 0.2, TextAlignment.Right, bold: false, isLast: false);
                AddItemCell(tbl, rowIdx, 6, FmtAmt(it.PaintingAmount), fontSize - 0.2, TextAlignment.Right, bold: false, isLast: true);
                rowIdx++;
            }

            // Empty ruled filler rows matching printed pad look cleanly
            var fillerNeeded = Math.Max(0, minRows - rows.Count);
            for (var f = 0; f < fillerNeeded; f++)
            {
                tbl.RowDefinitions.Add(new RowDefinition { Height = new GridLength(isCompact ? 13 : 16) });
                for (var c = 0; c < 7; c++)
                {
                    var cell = new Border
                    {
                        BorderBrush = Brushes.Black,
                        BorderThickness = new Thickness(0, 0, c == 6 ? 0 : 0.7, 0.25)
                    };
                    Grid.SetRow(cell, rowIdx);
                    Grid.SetColumn(cell, c);
                    tbl.Children.Add(cell);
                }
                rowIdx++;
            }

            if (showCf)
            {
                AddSummaryBandRow(tbl, rowIdx++, "Carried Forward (C/F) to Next Page", cfParts, cfOpen, cfDent, cfPaint, fontSize - 0.7, isHighlight: true);
            }

            if (showTotalsRow)
            {
                AddSummaryBandRow(tbl, rowIdx++, $"Column Sub-Totals ({cur})", quote.PartsTotal, quote.OpenFitTotal, quote.DentCutTotal, quote.PaintingTotal, fontSize - 0.2, isHighlight: true);
            }

            hostGrid.Children.Add(tbl);
            outer.Child = hostGrid;
            return outer;
        }

        private static UIElement BuildFooterAndTerms(InsuranceQuotation quote, BusinessSettings settings, double fontSize)
        {
            var cur = settings.CurrencySymbol;
            var stack = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };

            var split = new Grid();
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.56, GridUnitType.Star) });
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.44, GridUnitType.Star) });

            // Left: Amount in words + Terms & Conditions (matching R. K. Motors pad)
            var leftStack = new StackPanel();
            leftStack.Children.Add(new TextBlock
            {
                Text = $"Total Estimated Amount in Words: INR {NumberToWordsConverter.ToIndianCurrencyWords(quote.GrandTotal)}",
                FontSize = fontSize - 0.6,
                FontWeight = FontWeights.Bold,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 4)
            });

            var terms = string.IsNullOrWhiteSpace(quote.TermsAndConditions)
                ? settings.InsuranceQuotationTerms
                : quote.TermsAndConditions;
            if (!string.IsNullOrWhiteSpace(terms))
            {
                leftStack.Children.Add(new TextBlock
                {
                    Text = "Terms & Conditions :",
                    FontSize = fontSize - 0.9,
                    FontWeight = FontWeights.Bold
                });
                leftStack.Children.Add(new TextBlock
                {
                    Text = terms,
                    FontSize = fontSize - 1.5,
                    TextWrapping = TextWrapping.Wrap
                });
            }

            if (!string.IsNullOrWhiteSpace(quote.Notes))
            {
                leftStack.Children.Add(new TextBlock
                {
                    Text = $"Remarks: {quote.Notes}",
                    FontSize = fontSize - 1.1,
                    FontStyle = FontStyles.Italic,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 3, 0, 0)
                });
            }

            Grid.SetColumn(leftStack, 0);
            split.Children.Add(leftStack);

            // Right: Breakdown + G.Total (Parts + Labour) + For : BusinessName
            var rightStack = new StackPanel();
            var sumBorder = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0.9),
                Padding = new Thickness(7, 5, 7, 5)
            };
            var sumLines = new StackPanel();
            AddKvRow(sumLines, "Parts Total:", $"{cur}{quote.PartsTotal:N2}", fontSize - 0.3, bold: false);
            AddKvRow(sumLines, "Labour Total (Ope+Dent+Paint):", $"{cur}{quote.LabourTotal:N2}", fontSize - 0.3, bold: false);
            if (quote.IncludeGst)
            {
                AddKvRow(sumLines, $"Parts GST ({quote.PartsGstRate:0.##}%):", $"{cur}{quote.PartsGstAmount:N2}", fontSize - 0.4, bold: false);
                AddKvRow(sumLines, $"Labour GST ({quote.LabourGstRate:0.##}%):", $"{cur}{quote.LabourGstAmount:N2}", fontSize - 0.4, bold: false);
            }

            var gtLine = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0, 1.0, 0, 0),
                Margin = new Thickness(0, 4, 0, 0),
                Padding = new Thickness(0, 4, 0, 0)
            };
            var gtGrid = new Grid();
            gtGrid.Children.Add(new TextBlock
            {
                Text = quote.IncludeGst ? "G.Total (Parts + Labour + GST)" : "G.Total (Parts + Labour)",
                FontSize = fontSize + 0.3,
                FontWeight = FontWeights.Bold
            });
            gtGrid.Children.Add(new TextBlock
            {
                Text = $"{cur}{quote.GrandTotal:N2}",
                FontSize = fontSize + 1.5,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Right
            });
            gtLine.Child = gtGrid;
            sumLines.Children.Add(gtLine);

            sumBorder.Child = sumLines;
            rightStack.Children.Add(sumBorder);

            rightStack.Children.Add(new TextBlock
            {
                Text = $"For : {settings.BusinessName}",
                FontSize = fontSize + 0.5,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 22, 4, 0)
            });

            Grid.SetColumn(rightStack, 2);
            split.Children.Add(rightStack);
            stack.Children.Add(split);

            return stack;
        }

        private static UIElement MakeLabelValueLine(string label, string value, double fontSize, bool boldVal)
        {
            var g = new Grid { Margin = new Thickness(0, 1, 0, 1) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(new TextBlock { Text = label + " ", FontSize = fontSize - 0.3, FontWeight = FontWeights.SemiBold });
            var val = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(value) ? "-" : value,
                FontSize = fontSize - 0.2,
                FontWeight = boldVal ? FontWeights.Bold : FontWeights.Normal,
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetColumn(val, 1);
            g.Children.Add(val);
            return g;
        }

        private static UIElement MakeTwoColLine(string l1, string v1, string l2, string v2, double fontSize, bool boldLeft = false)
        {
            var g = new Grid { Margin = new Thickness(0, 1, 0, 1) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var p1 = MakeLabelValueLine(l1, v1, fontSize, boldLeft);
            Grid.SetColumn(p1, 0);
            g.Children.Add(p1);

            var p2 = MakeLabelValueLine(l2, v2, fontSize, false);
            Grid.SetColumn(p2, 2);
            g.Children.Add(p2);

            return g;
        }

        private static UIElement MakeQuotationNoDateLine(string qNo, string dateStr, double fontSize)
        {
            var g = new Grid { Margin = new Thickness(0, 1, 0, 1) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.9, GridUnitType.Star) });

            var sp1 = new StackPanel { Orientation = Orientation.Horizontal };
            sp1.Children.Add(new TextBlock { Text = "Quotation No. ", FontSize = fontSize - 0.2, FontWeight = FontWeights.SemiBold });
            sp1.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(qNo) ? "-" : qNo,
                FontSize = fontSize + 0.6,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(185, 28, 28))
            });
            Grid.SetColumn(sp1, 0);
            g.Children.Add(sp1);

            var sp2 = new TextBlock
            {
                Text = $"Date : {dateStr}",
                FontSize = fontSize - 0.2,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            Grid.SetColumn(sp2, 1);
            g.Children.Add(sp2);

            return g;
        }

        private static void AddKvRow(StackPanel stack, string label, string value, double fontSize, bool bold)
        {
            var g = new Grid { Margin = new Thickness(0, 1, 0, 1) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(new TextBlock { Text = label + " ", FontSize = fontSize });
            var val = new TextBlock
            {
                Text = value ?? string.Empty,
                FontSize = fontSize,
                FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
                TextAlignment = TextAlignment.Right
            };
            Grid.SetColumn(val, 1);
            g.Children.Add(val);
            stack.Children.Add(g);
        }

        private static void AddGroupedHeaderCell(Grid tbl, int row, int rowSpan, int col, int colSpan, string text, double fontSize)
        {
            var b = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0, 0, 0.7, 0.9),
                Background = new SolidColorBrush(Color.FromRgb(243, 244, 246)),
                Padding = new Thickness(3, 3, 3, 3),
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = fontSize,
                    FontWeight = FontWeights.Bold,
                    TextAlignment = TextAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetRow(b, row);
            Grid.SetRowSpan(b, rowSpan);
            Grid.SetColumn(b, col);
            Grid.SetColumnSpan(b, colSpan);
            tbl.Children.Add(b);
        }

        private static void AddDarkBannerHeader(Grid tbl, int row, int col, int colSpan, string text, double fontSize)
        {
            var b = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0, 0, 0, 0.7),
                Background = new SolidColorBrush(Color.FromRgb(31, 41, 55)),
                Padding = new Thickness(3, 2, 3, 2),
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = fontSize,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White,
                    TextAlignment = TextAlignment.Center
                }
            };
            Grid.SetRow(b, row);
            Grid.SetColumn(b, col);
            Grid.SetColumnSpan(b, colSpan);
            tbl.Children.Add(b);
        }

        private static void AddSubHeaderCell(Grid tbl, int row, int col, string text, double fontSize, bool isLast)
        {
            var b = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0, 0, isLast ? 0 : 0.7, 0.9),
                Background = new SolidColorBrush(Color.FromRgb(243, 244, 246)),
                Padding = new Thickness(3, 2, 3, 2),
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = fontSize,
                    FontWeight = FontWeights.Bold,
                    TextAlignment = TextAlignment.Center
                }
            };
            Grid.SetRow(b, row);
            Grid.SetColumn(b, col);
            tbl.Children.Add(b);
        }

        private static void AddItemCell(Grid tbl, int row, int col, string text, double fontSize, TextAlignment align, bool bold, bool isLast)
        {
            var b = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0, 0, isLast ? 0 : 0.7, 0.3),
                Padding = new Thickness(4, 2, 4, 2),
                Child = new TextBlock
                {
                    Text = text ?? string.Empty,
                    FontSize = fontSize,
                    FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
                    TextAlignment = align,
                    TextWrapping = TextWrapping.Wrap
                }
            };
            Grid.SetRow(b, row);
            Grid.SetColumn(b, col);
            tbl.Children.Add(b);
        }

        private static void AddSummaryBandRow(Grid tbl, int row, string label, decimal parts, decimal open, decimal dent, decimal paint, double fontSize, bool isHighlight)
        {
            tbl.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var bg = isHighlight ? new SolidColorBrush(Color.FromRgb(243, 244, 246)) : Brushes.Transparent;

            var lblBorder = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0, 0.7, 0.7, isHighlight ? 0 : 0.5),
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
                    BorderThickness = new Thickness(0, 0.7, isLast ? 0 : 0.7, isHighlight ? 0 : 0.5),
                    Background = bg,
                    Padding = new Thickness(4, 3, 4, 3),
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
