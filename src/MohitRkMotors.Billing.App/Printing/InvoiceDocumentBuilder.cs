using System;
using System.IO;
using System.Linq;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MohitRkMotors.Billing.Core.Models;
using MohitRkMotors.Billing.Core.Services;

namespace MohitRkMotors.Billing.App.Printing
{
    public static class InvoiceDocumentBuilder
    {
        public static Size GetPageSizeDip(PaperSizeOption option, PageOrientationOption orientation = PageOrientationOption.Portrait)
        {
            const double mm = 96.0 / 25.4;
            if (option == PaperSizeOption.A4Landscape)
            {
                option = PaperSizeOption.A4;
                orientation = PageOrientationOption.Landscape;
            }
            else if (option == PaperSizeOption.A5Landscape)
            {
                option = PaperSizeOption.A5;
                orientation = PageOrientationOption.Landscape;
            }

            Size size;
            switch (option)
            {
                case PaperSizeOption.A3:
                    size = new Size(297 * mm, 420 * mm);
                    break;
                case PaperSizeOption.A5:
                    size = new Size(148 * mm, 210 * mm);
                    break;
                case PaperSizeOption.Letter:
                    size = new Size(215.9 * mm, 279.4 * mm);
                    break;
                case PaperSizeOption.Legal:
                    size = new Size(215.9 * mm, 355.6 * mm);
                    break;
                case PaperSizeOption.HalfLetter:
                    size = new Size(139.7 * mm, 215.9 * mm);
                    break;
                case PaperSizeOption.B4:
                    size = new Size(250 * mm, 353 * mm);
                    break;
                case PaperSizeOption.B5:
                    size = new Size(176 * mm, 250 * mm);
                    break;
                case PaperSizeOption.Executive:
                    size = new Size(184.15 * mm, 266.7 * mm);
                    break;
                case PaperSizeOption.Thermal80mm:
                    return new Size(80 * mm, 297 * mm);
                case PaperSizeOption.Thermal58mm:
                    return new Size(58 * mm, 297 * mm);
                default:
                    size = new Size(210 * mm, 297 * mm);
                    break;
            }

            return orientation == PageOrientationOption.Landscape
                ? new Size(Math.Max(size.Width, size.Height), Math.Min(size.Width, size.Height))
                : new Size(Math.Min(size.Width, size.Height), Math.Max(size.Width, size.Height));
        }

        public static (double widthMm, double heightMm) GetPageDimensionsMm(PaperSizeOption option, PageOrientationOption orientation)
        {
            var dip = GetPageSizeDip(option, orientation);
            const double mm = 25.4 / 96.0;
            return (Math.Round(dip.Width * mm), Math.Round(dip.Height * mm));
        }

        private static bool IsLandscapeEffective(BusinessSettings settings)
        {
            return settings.PaperOrientation == PageOrientationOption.Landscape ||
                   settings.PaperSize == PaperSizeOption.A4Landscape ||
                   settings.PaperSize == PaperSizeOption.A5Landscape;
        }

        private static bool IsCompactPaper(PaperSizeOption size)
        {
            return size == PaperSizeOption.A5 || size == PaperSizeOption.HalfLetter ||
                   size == PaperSizeOption.A5Landscape || size == PaperSizeOption.A4Landscape ||
                   size == PaperSizeOption.B5;
        }

        public static UIElement BuildPreviewPageElement(Invoice invoice, BusinessSettings settings, out Size pageSizeDip, string copyLabel = "Original for Recipient")
        {
            pageSizeDip = GetPageSizeDip(settings.PaperSize, settings.PaperOrientation);
            var isThermal = settings.PaperSize == PaperSizeOption.Thermal80mm || settings.PaperSize == PaperSizeOption.Thermal58mm;
            var isEstimate = invoice.BillType == BillType.Estimate;

            var margin = isThermal ? 10.0 : (IsCompactPaper(settings.PaperSize) || IsLandscapeEffective(settings) ? 14.0 : 22.0);
            var contentWidth = Math.Max(100.0, pageSizeDip.Width - (margin * 2));
            var contentHeight = Math.Max(100.0, pageSizeDip.Height - (margin * 2));

            var rootContainer = new StackPanel
            {
                Width = contentWidth,
                Background = Brushes.White
            };

            if (isThermal)
                rootContainer.Children.Add(BuildThermalReceipt(invoice, settings, isEstimate));
            else if (!isEstimate)
                rootContainer.Children.Add(BuildReal1GstLayout(invoice, settings, contentHeight, copyLabel));
            else
                rootContainer.Children.Add(BuildReal3NonGstLayout(invoice, settings, contentHeight));

            rootContainer.Measure(new Size(contentWidth, double.PositiveInfinity));

            UIElement fittedContent = rootContainer;
            if (rootContainer.DesiredSize.Height > contentHeight)
            {
                fittedContent = new Viewbox
                {
                    Width = contentWidth,
                    Height = contentHeight,
                    Stretch = Stretch.Uniform,
                    StretchDirection = StretchDirection.DownOnly,
                    Child = rootContainer
                };
            }

            var pageHost = new Grid
            {
                Width = pageSizeDip.Width,
                Height = pageSizeDip.Height,
                Background = Brushes.White
            };
            var padded = new Border
            {
                Padding = new Thickness(margin),
                Background = Brushes.White,
                Child = fittedContent
            };
            pageHost.Children.Add(padded);
            return pageHost;
        }

        public static FixedDocument BuildFixedDocument(Invoice invoice, BusinessSettings settings, string copyLabel = "Original for Recipient")
        {
            var pageContentElement = BuildPreviewPageElement(invoice, settings, out var pageSize, copyLabel);

            var doc = new FixedDocument();
            doc.DocumentPaginator.PageSize = pageSize;

            var fixedPage = new FixedPage
            {
                Width = pageSize.Width,
                Height = pageSize.Height,
                Background = Brushes.White
            };
            fixedPage.Children.Add(pageContentElement);
            fixedPage.Measure(pageSize);
            fixedPage.Arrange(new Rect(new Point(0, 0), pageSize));
            fixedPage.UpdateLayout();

            var pageContent = new PageContent();
            ((IAddChild)pageContent).AddChild(fixedPage);
            doc.Pages.Add(pageContent);
            return doc;
        }

        private static PageMediaSize MapToPageMediaSize(PaperSizeOption option)
        {
            switch (option)
            {
                case PaperSizeOption.A3: return new PageMediaSize(PageMediaSizeName.ISOA3);
                case PaperSizeOption.A4:
                case PaperSizeOption.A4Landscape: return new PageMediaSize(PageMediaSizeName.ISOA4);
                case PaperSizeOption.A5:
                case PaperSizeOption.A5Landscape: return new PageMediaSize(PageMediaSizeName.ISOA5);
                case PaperSizeOption.Letter: return new PageMediaSize(PageMediaSizeName.NorthAmericaLetter);
                case PaperSizeOption.Legal: return new PageMediaSize(PageMediaSizeName.NorthAmericaLegal);
                case PaperSizeOption.HalfLetter: return new PageMediaSize(PageMediaSizeName.NorthAmericaStatement);
                case PaperSizeOption.B4: return new PageMediaSize(PageMediaSizeName.JISB4);
                case PaperSizeOption.B5: return new PageMediaSize(PageMediaSizeName.JISB5);
                case PaperSizeOption.Executive: return new PageMediaSize(PageMediaSizeName.NorthAmericaExecutive);
                case PaperSizeOption.Thermal80mm: return new PageMediaSize(80 * 96.0 / 25.4, 297 * 96.0 / 25.4);
                case PaperSizeOption.Thermal58mm: return new PageMediaSize(58 * 96.0 / 25.4, 297 * 96.0 / 25.4);
                default: return new PageMediaSize(PageMediaSizeName.ISOA4);
            }
        }

        public static bool PrintInvoice(Invoice invoice, BusinessSettings settings, bool showDialog = false, string overridePrinterName = null, int copies = 1, string copyLabel = "Original for Recipient")
        {
            var doc = BuildFixedDocument(invoice, settings, copyLabel);
            var dialog = new PrintDialog();
            var targetPrinter = !string.IsNullOrWhiteSpace(overridePrinterName) ? overridePrinterName : settings.DefaultPrinter;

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
                ticket.PageOrientation = IsLandscapeEffective(settings)
                    ? PageOrientation.Landscape
                    : PageOrientation.Portrait;
                ticket.PageMediaSize = MapToPageMediaSize(settings.PaperSize);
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

            dialog.PrintDocument(doc.DocumentPaginator, $"{(invoice.BillType == BillType.Estimate ? "Estimate" : "Invoice")}-{invoice.InvoiceNumber}");
            return true;
        }

        // =====================================================================
        // REAL_1: Vyapar / myBillBook Standard Pure B&W (GST Tax Invoice)
        // =====================================================================
        private static UIElement BuildReal1GstLayout(Invoice invoice, BusinessSettings settings, double availableHeight, string copyLabel)
        {
            var isA5 = IsCompactPaper(settings.PaperSize);
            var isA3 = settings.PaperSize == PaperSizeOption.A3 || settings.PaperSize == PaperSizeOption.B4 || settings.PaperSize == PaperSizeOption.Legal;
            var denseMode = invoice.Items.Count > 12;
            const double pt = 96.0 / 72.0; // Match PDF typographic points to WPF DIPs
            var fontSize = (isA5 ? (denseMode ? 6.8 : 7.6) : (isA3 ? 10.5 : (denseMode ? 8.2 : 8.8))) * pt;
            var cur = settings.CurrencySymbol;

            var root = new StackPanel();

            // Top Title + Copy Header
            var topTitleGrid = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            topTitleGrid.Children.Add(new TextBlock
            {
                Text = "TAX INVOICE",
                FontSize = fontSize + 4.0,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            topTitleGrid.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(copyLabel) ? "Original for Recipient" : copyLabel,
                FontSize = fontSize - 1.0,
                FontStyle = FontStyles.Italic,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom
            });
            root.Children.Add(topTitleGrid);

            var mainBox = new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0.9) };
            var boxStack = new StackPanel();

            // Row 1: Seller (58%) | Invoice Meta (42%)
            var r1 = new Grid();
            r1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.58, GridUnitType.Star) });
            r1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.42, GridUnitType.Star) });

            var sellerStack = new StackPanel { Margin = new Thickness(6, 5, 6, 5) };
            sellerStack.Children.Add(new TextBlock { Text = settings.BusinessName.ToUpperInvariant(), FontSize = fontSize + 4.0, FontWeight = FontWeights.Bold });
            if (!string.IsNullOrWhiteSpace(settings.Address))
                sellerStack.Children.Add(new TextBlock { Text = settings.Address, FontSize = fontSize - 0.3, TextWrapping = TextWrapping.Wrap });
            if (!string.IsNullOrWhiteSpace(settings.Phone))
                sellerStack.Children.Add(new TextBlock { Text = $"Phone: {settings.Phone}", FontSize = fontSize - 0.3 });
            sellerStack.Children.Add(new TextBlock { Text = $"GSTIN: {settings.GSTIN}   |   State: {settings.BusinessStateCodeAndName}", FontSize = fontSize - 0.2, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 2, 0, 0) });

            var sellerBorder = new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0, 0, 0.8, 0.8), Child = sellerStack };
            Grid.SetColumn(sellerBorder, 0);
            r1.Children.Add(sellerBorder);

            var metaStack = new StackPanel { Margin = new Thickness(6, 5, 6, 5) };
            AddKvRow(metaStack, "Invoice No.:", invoice.InvoiceNumber, fontSize, true);
            AddKvRow(metaStack, "Date:", invoice.InvoiceDate.ToString(settings.DateFormat), fontSize, true);
            AddKvRow(metaStack, "Place of Supply:", string.IsNullOrWhiteSpace(invoice.PlaceOfSupply) ? settings.BusinessStateCodeAndName : invoice.PlaceOfSupply, fontSize, false);
            AddKvRow(metaStack, "Reverse Charge:", invoice.IsReverseCharge ? "Yes" : "No", fontSize - 0.3, invoice.IsReverseCharge);
            if (!string.IsNullOrWhiteSpace(invoice.JobCardNumber))
                AddKvRow(metaStack, "Job Card No.:", invoice.JobCardNumber, fontSize - 0.3, false);

            var metaBorder = new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0, 0, 0, 0.8), Child = metaStack };
            Grid.SetColumn(metaBorder, 1);
            r1.Children.Add(metaBorder);
            boxStack.Children.Add(r1);

            // Row 2: BILL TO (58%) | VEHICLE DETAILS (42%)
            var r2 = new Grid();
            r2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.58, GridUnitType.Star) });
            r2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.42, GridUnitType.Star) });

            var billToStack = new StackPanel { Margin = new Thickness(6, 5, 6, 5) };
            billToStack.Children.Add(new TextBlock { Text = "BILL TO:", FontSize = fontSize - 0.8, FontWeight = FontWeights.Bold });
            billToStack.Children.Add(new TextBlock { Text = invoice.CustomerNameSnapshot.ToUpperInvariant(), FontSize = fontSize + 0.8, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
            var addrPhone = string.Join("   |   ", new[] { invoice.CustomerAddressSnapshot, string.IsNullOrWhiteSpace(invoice.CustomerPhoneSnapshot) ? null : $"Ph: {invoice.CustomerPhoneSnapshot}" }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (!string.IsNullOrWhiteSpace(addrPhone))
                billToStack.Children.Add(new TextBlock { Text = addrPhone, FontSize = fontSize - 0.3, TextWrapping = TextWrapping.Wrap });
            billToStack.Children.Add(new TextBlock
            {
                Text = $"GSTIN: {(string.IsNullOrWhiteSpace(invoice.CustomerGstinSnapshot) ? "Unregistered" : invoice.CustomerGstinSnapshot)}",
                FontSize = fontSize - 0.3,
                FontWeight = FontWeights.Bold
            });
            if (!string.IsNullOrWhiteSpace(invoice.InsuranceOrShipToDetails))
                billToStack.Children.Add(new TextBlock { Text = $"Ship-To / Ins.: {invoice.InsuranceOrShipToDetails}", FontSize = fontSize - 0.6, TextWrapping = TextWrapping.Wrap });

            var billToBorder = new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0, 0, 0.8, 0.8), Child = billToStack };
            Grid.SetColumn(billToBorder, 0);
            r2.Children.Add(billToBorder);

            var vehStack = new StackPanel { Margin = new Thickness(6, 5, 6, 5) };
            vehStack.Children.Add(new TextBlock { Text = "VEHICLE DETAILS:", FontSize = fontSize - 0.8, FontWeight = FontWeights.Bold });
            AddKvRow(vehStack, "Vehicle No:", string.IsNullOrWhiteSpace(invoice.VehicleNumberSnapshot) ? "-" : invoice.VehicleNumberSnapshot, fontSize + 0.3, true);
            AddKvRow(vehStack, "Model:", string.IsNullOrWhiteSpace(invoice.VehicleNameSnapshot) ? "-" : invoice.VehicleNameSnapshot, fontSize - 0.2, false);
            AddKvRow(vehStack, "Odometer:", string.IsNullOrWhiteSpace(invoice.KilometersSnapshot) ? "-" : $"{invoice.KilometersSnapshot} km", fontSize - 0.2, false);
            if (!string.IsNullOrWhiteSpace(invoice.ChassisOrEngineNumber))
                AddKvRow(vehStack, "Chassis/Eng:", invoice.ChassisOrEngineNumber, fontSize - 0.5, false);
            if (!string.IsNullOrWhiteSpace(invoice.NextServiceDue))
                AddKvRow(vehStack, "Next Service:", invoice.NextServiceDue, fontSize - 0.5, false);

            var vehBorder = new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0, 0, 0, 0.8), Child = vehStack };
            Grid.SetColumn(vehBorder, 1);
            r2.Children.Add(vehBorder);
            boxStack.Children.Add(r2);

            // Row 3: Items Table (# | Item Name | HSN/SAC | Qty | Price/Unit | Taxable | GST% | Amount)
            var tbl = new Grid();
            tbl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((isA5 ? 20 : 26) * pt) });
            tbl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tbl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((isA5 ? 46 : 58) * pt) });
            tbl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((isA5 ? 44 : 56) * pt) });
            tbl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((isA5 ? 54 : 68) * pt) });
            tbl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((isA5 ? 58 : 72) * pt) });
            tbl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((isA5 ? 38 : 48) * pt) });
            tbl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((isA5 ? 64 : 80) * pt) });

            tbl.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            AddHdrCell(tbl, 0, 0, "#", fontSize, false);
            AddHdrCell(tbl, 0, 1, "Item Name", fontSize, false);
            AddHdrCell(tbl, 0, 2, "HSN/SAC", fontSize, false);
            AddHdrCell(tbl, 0, 3, "Qty", fontSize, false);
            AddHdrCell(tbl, 0, 4, "Price/Unit", fontSize, false);
            AddHdrCell(tbl, 0, 5, "Taxable", fontSize, false);
            AddHdrCell(tbl, 0, 6, "GST%", fontSize, false);
            AddHdrCell(tbl, 0, 7, "Amount", fontSize, true);

            for (var i = 0; i < invoice.Items.Count; i++)
            {
                var item = invoice.Items[i];
                var rowIdx = i + 1;
                var taxable = Math.Max(0m, item.LineTotal - item.TaxAmount);
                var unit = string.IsNullOrWhiteSpace(item.Unit) ? "P" : item.Unit;
                tbl.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                var vPad = denseMode ? 1.2 : 2.2;
                AddDataCell(tbl, rowIdx, 0, (i + 1).ToString(), fontSize, TextAlignment.Center, false, false, vPad);
                AddDataCell(tbl, rowIdx, 1, item.DescriptionSnapshot.ToUpperInvariant(), fontSize, TextAlignment.Left, true, false, vPad);
                AddDataCell(tbl, rowIdx, 2, string.IsNullOrWhiteSpace(item.HsnSacSnapshot) ? "-" : item.HsnSacSnapshot, fontSize, TextAlignment.Center, false, false, vPad);
                AddDataCell(tbl, rowIdx, 3, $"{item.Quantity:0.##} {unit}", fontSize, TextAlignment.Right, false, false, vPad);
                AddDataCell(tbl, rowIdx, 4, $"{item.UnitPrice:N2}", fontSize, TextAlignment.Right, false, false, vPad);
                AddDataCell(tbl, rowIdx, 5, $"{taxable:N2}", fontSize, TextAlignment.Right, false, false, vPad);
                AddDataCell(tbl, rowIdx, 6, $"{item.TaxRate:0.#}%", fontSize, TextAlignment.Right, false, false, vPad);
                AddDataCell(tbl, rowIdx, 7, $"{item.LineTotal:N2}", fontSize, TextAlignment.Right, true, true, vPad);
            }

            // Reserve clean vertical space proportionally so short/landscape pages never overflow
            var spacerIdx = invoice.Items.Count + 1;
            var remainingSlots = Math.Max(0, 25 - invoice.Items.Count);
            var isLandscape = IsLandscapeEffective(settings);
            var perSlotHeight = isLandscape ? 4.5 : (isA5 ? 8.5 : (isA3 ? 19.0 : 14.0));
            var maxSpacer = Math.Max(8.0, availableHeight * (isLandscape ? 0.16 : 0.36));
            var spacerHeight = Math.Min(maxSpacer, Math.Max(6.0, remainingSlots * perSlotHeight));
            tbl.RowDefinitions.Add(new RowDefinition { Height = new GridLength(spacerHeight) });
            for (var c = 0; c < 8; c++)
            {
                var spCell = new Border
                {
                    BorderBrush = Brushes.Black,
                    BorderThickness = new Thickness(0, 0, c == 7 ? 0 : 0.6, 0.8)
                };
                Grid.SetRow(spCell, spacerIdx);
                Grid.SetColumn(spCell, c);
                tbl.Children.Add(spCell);
            }
            boxStack.Children.Add(tbl);

            // HSN / SAC Tax Breakup Summary Table (Standard Rule 46 / GSTR-1 reconciliation)
            var hsnSummary = BuildHsnTaxSummaryGrid(invoice, settings, fontSize);
            if (hsnSummary != null)
            {
                boxStack.Children.Add(hsnSummary);
            }

            // Row 4: Bottom Words/Bank/Terms (58%) | Totals (42%) — Pure B&W, bold Total (NO black fill!)
            var r4 = new Grid();
            r4.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.58, GridUnitType.Star) });
            r4.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.42, GridUnitType.Star) });

            var wordsStack = new StackPanel { Margin = new Thickness(6, 5, 6, 5) };
            wordsStack.Children.Add(new TextBlock { Text = "INVOICE AMOUNT IN WORDS:", FontSize = fontSize - 0.8, FontWeight = FontWeights.Bold });
            wordsStack.Children.Add(new TextBlock { Text = $"INR {NumberToWordsConverter.ToIndianCurrencyWords(invoice.GrandTotal)}", FontSize = fontSize, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 5) });
            var bankSummary = BuildBankDetailsLine(settings);
            if (!string.IsNullOrWhiteSpace(bankSummary))
            {
                wordsStack.Children.Add(new TextBlock { Text = "BANK & UPI DETAILS:", FontSize = fontSize - 0.9, FontWeight = FontWeights.Bold });
                wordsStack.Children.Add(new TextBlock { Text = bankSummary, FontSize = fontSize - 1.0, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 5) });
            }
            wordsStack.Children.Add(new TextBlock { Text = "TERMS & CONDITIONS:", FontSize = fontSize - 1.0, FontWeight = FontWeights.Bold });
            wordsStack.Children.Add(new TextBlock { Text = settings.TermsAndConditions, FontSize = fontSize - 1.2, TextWrapping = TextWrapping.Wrap });

            var wordsBorder = new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0, 0, 0.8, 0), Child = wordsStack };
            Grid.SetColumn(wordsBorder, 0);
            r4.Children.Add(wordsBorder);

            var totStack = new StackPanel { Margin = new Thickness(6, 5, 6, 5) };
            var taxableSub = Math.Max(0m, invoice.GrandTotal - invoice.RoundOffAmount - invoice.TaxTotal);
            AddKvRow(totStack, "Taxable Value:", $"{cur}{taxableSub:N2}", fontSize, true);
            if (invoice.DiscountTotal > 0)
                AddKvRow(totStack, "Total Discount:", $"-{cur}{invoice.DiscountTotal:N2}", fontSize, false);
            if (invoice.PaidServiceAmount > 0)
                AddKvRow(totStack, $"Paid Service (SAC {settings.DefaultServiceSacCode}):", $"{cur}{invoice.PaidServiceAmount:N2}", fontSize, false);

            if (invoice.IsInterState)
            {
                AddKvRow(totStack, "IGST:", $"{cur}{invoice.TaxTotal:N2}", fontSize, true);
            }
            else
            {
                var cgst = Math.Round(invoice.TaxTotal / 2m, 2, MidpointRounding.AwayFromZero);
                var sgst = invoice.TaxTotal - cgst;
                AddKvRow(totStack, "CGST:", $"{cur}{cgst:N2}", fontSize, true);
                AddKvRow(totStack, "SGST:", $"{cur}{sgst:N2}", fontSize, true);
            }
            if (Math.Abs(invoice.RoundOffAmount) > 0.001m)
            {
                var sign = invoice.RoundOffAmount >= 0 ? "+" : "-";
                AddKvRow(totStack, "Round Off:", $"{sign}{cur}{Math.Abs(invoice.RoundOffAmount):N2}", fontSize - 0.4, false);
            }

            var grandBorder = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0, 0.9, 0, 0),
                Margin = new Thickness(0, 4, 0, 0),
                Padding = new Thickness(0, 4, 0, 0)
            };
            var grandRow = new Grid();
            grandRow.Children.Add(new TextBlock { Text = "Total:", FontSize = fontSize + 1.8, FontWeight = FontWeights.Bold });
            grandRow.Children.Add(new TextBlock { Text = $"{cur}{invoice.GrandTotal:N2}", FontSize = fontSize + 2.0, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Right });
            grandBorder.Child = grandRow;
            totStack.Children.Add(grandBorder);

            AppendPaymentRows(totStack, invoice, settings, fontSize);

            Grid.SetColumn(totStack, 1);
            r4.Children.Add(totStack);
            boxStack.Children.Add(r4);

            mainBox.Child = boxStack;
            root.Children.Add(mainBox);

            // Signatory outside box bottom-right (matching real_1)
            root.Children.Add(new TextBlock { Text = $"For : {settings.BusinessName}", FontSize = fontSize + 1.0, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 6, 0) });
            root.Children.Add(new TextBlock { Text = "Authorised Signatory", FontSize = fontSize - 0.8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 6, 0) });

            return root;
        }

        // =====================================================================
        // REAL_3: Busy / Marg Auto Garage Pure B&W (Non-GST / Kachha Bill)
        // =====================================================================
        private static UIElement BuildReal3NonGstLayout(Invoice invoice, BusinessSettings settings, double availableHeight)
        {
            var isA5 = IsCompactPaper(settings.PaperSize);
            var isA3 = settings.PaperSize == PaperSizeOption.A3 || settings.PaperSize == PaperSizeOption.B4 || settings.PaperSize == PaperSizeOption.Legal;
            var denseMode = invoice.Items.Count > 12;
            const double pt = 96.0 / 72.0; // Match PDF typographic points to WPF DIPs
            var fontSize = (isA5 ? (denseMode ? 7.0 : 7.8) : (isA3 ? 10.8 : (denseMode ? 8.4 : 9.0))) * pt;
            var cur = settings.CurrencySymbol;

            var outer = new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(1.1) };
            var stack = new StackPanel();

            // Centered Header
            var hdr = new StackPanel { Margin = new Thickness(8, 8, 8, 8) };
            var docTitle = string.IsNullOrWhiteSpace(settings.DocumentTitle) ? "ESTIMATE / CASH MEMO (NON-GST)" : $"{settings.DocumentTitle.ToUpperInvariant()} / CASH MEMO (NON-GST)";
            hdr.Children.Add(new TextBlock { Text = docTitle, FontSize = fontSize + 0.8, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center });
            hdr.Children.Add(new TextBlock { Text = settings.BusinessName.ToUpperInvariant(), FontSize = fontSize + 8.0, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 2) });
            var contactLine = string.Join("   |   ", new[] { settings.Address, string.IsNullOrWhiteSpace(settings.Phone) ? null : $"Mob: {settings.Phone}" }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (!string.IsNullOrWhiteSpace(contactLine))
                hdr.Children.Add(new TextBlock { Text = contactLine, FontSize = fontSize - 0.3, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
            stack.Children.Add(new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0, 0, 0, 0.9), Child = hdr });

            // Customer & Vehicle 2-Column Connected Box
            var r2 = new Grid();
            r2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.54, GridUnitType.Star) });
            r2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.46, GridUnitType.Star) });

            var custStack = new StackPanel { Margin = new Thickness(8, 5, 8, 5) };
            custStack.Children.Add(new TextBlock { Text = "CUSTOMER DETAILS", FontSize = fontSize - 0.8, FontWeight = FontWeights.Bold });
            custStack.Children.Add(new TextBlock { Text = $"M/s: {invoice.CustomerNameSnapshot.ToUpperInvariant()}", FontSize = fontSize + 0.5, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
            if (!string.IsNullOrWhiteSpace(invoice.CustomerPhoneSnapshot))
                custStack.Children.Add(new TextBlock { Text = $"Phone: {invoice.CustomerPhoneSnapshot}", FontSize = fontSize - 0.2 });
            if (!string.IsNullOrWhiteSpace(invoice.CustomerAddressSnapshot))
                custStack.Children.Add(new TextBlock { Text = $"Address: {invoice.CustomerAddressSnapshot}", FontSize = fontSize - 0.2, TextWrapping = TextWrapping.Wrap });

            var custBorder = new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0, 0, 0.8, 0.9), Child = custStack };
            Grid.SetColumn(custBorder, 0);
            r2.Children.Add(custBorder);

            var billStack = new StackPanel { Margin = new Thickness(8, 5, 8, 5) };
            billStack.Children.Add(new TextBlock { Text = "BILL & VEHICLE DETAILS", FontSize = fontSize - 0.8, FontWeight = FontWeights.Bold });
            AddKvRow(billStack, "Bill No. / Date:", $"{invoice.InvoiceNumber}  |  {invoice.InvoiceDate.ToString(settings.DateFormat)}", fontSize - 0.2, true);
            AddKvRow(billStack, "Vehicle No.:", string.IsNullOrWhiteSpace(invoice.VehicleNumberSnapshot) ? "-" : invoice.VehicleNumberSnapshot, fontSize, true);
            var modelKm = string.Join("  |  ", new[]
            {
                string.IsNullOrWhiteSpace(invoice.VehicleNameSnapshot) ? null : invoice.VehicleNameSnapshot,
                string.IsNullOrWhiteSpace(invoice.KilometersSnapshot) ? null : $"{invoice.KilometersSnapshot} km"
            }.Where(x => !string.IsNullOrWhiteSpace(x)));
            AddKvRow(billStack, "Model / Odometer:", string.IsNullOrWhiteSpace(modelKm) ? "-" : modelKm, fontSize - 0.2, false);

            var billBorder = new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0, 0, 0, 0.9), Child = billStack };
            Grid.SetColumn(billBorder, 1);
            r2.Children.Add(billBorder);
            stack.Children.Add(r2);

            // Section Header Bar: SPARE PARTS / ITEMS
            var colQtyW = (isA5 ? 56 : 72) * pt;
            var colRateW = (isA5 ? 62 : 78) * pt;
            var colAmtW = (isA5 ? 74 : 92) * pt;
            var secHdr = new Grid { Background = new SolidColorBrush(Color.FromRgb(243, 244, 246)) };
            secHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            secHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(colQtyW) });
            secHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(colRateW) });
            secHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(colAmtW) });
            secHdr.Children.Add(new TextBlock { Text = "SPARE PARTS / ITEMS", FontSize = fontSize - 0.4, FontWeight = FontWeights.Bold, Margin = new Thickness(8, 4, 4, 4) });
            var qh = new TextBlock { Text = "Qty", FontSize = fontSize - 0.4, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Right, Margin = new Thickness(0, 4, 6, 4) }; Grid.SetColumn(qh, 1); secHdr.Children.Add(qh);
            var rh = new TextBlock { Text = "Rate", FontSize = fontSize - 0.4, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Right, Margin = new Thickness(0, 4, 6, 4) }; Grid.SetColumn(rh, 2); secHdr.Children.Add(rh);
            var ah = new TextBlock { Text = "Amount", FontSize = fontSize - 0.4, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Right, Margin = new Thickness(0, 4, 8, 4) }; Grid.SetColumn(ah, 3); secHdr.Children.Add(ah);
            stack.Children.Add(new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0, 0, 0, 0.8), Child = secHdr });

            // Clean Borderless Items List (fits cleanly on 1 page in both Portrait & Landscape)
            var remainingSlots = Math.Max(0, 25 - invoice.Items.Count);
            var isLandscape = IsLandscapeEffective(settings);
            var perSlotHeight = isLandscape ? 4.5 : (isA5 ? 8.0 : (isA3 ? 18.0 : 13.0));
            var maxPad = Math.Max(8.0, availableHeight * (isLandscape ? 0.16 : 0.36));
            var bottomPad = Math.Min(maxPad, Math.Max(6.0, remainingSlots * perSlotHeight));
            var itemsPanel = new StackPanel { Margin = new Thickness(8, 4, 8, bottomPad) };
            var rowMargin = denseMode ? 1.2 : 2.2;
            for (var i = 0; i < invoice.Items.Count; i++)
            {
                var item = invoice.Items[i];
                var row = new Grid { Margin = new Thickness(0, rowMargin, 0, rowMargin) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(colQtyW) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(colRateW) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(colAmtW) });

                var unit = string.IsNullOrWhiteSpace(item.Unit) ? "Pcs" : item.Unit;
                row.Children.Add(new TextBlock { Text = $"{i + 1}.  {item.DescriptionSnapshot.ToUpperInvariant()}", FontSize = fontSize, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
                var qTxt = new TextBlock { Text = $"{item.Quantity:0.##} {unit}", FontSize = fontSize, TextAlignment = TextAlignment.Right, Margin = new Thickness(0, 0, 6, 0) }; Grid.SetColumn(qTxt, 1); row.Children.Add(qTxt);
                var rTxt = new TextBlock { Text = $"{item.UnitPrice:N2}", FontSize = fontSize, TextAlignment = TextAlignment.Right, Margin = new Thickness(0, 0, 6, 0) }; Grid.SetColumn(rTxt, 2); row.Children.Add(rTxt);
                var aTxt = new TextBlock { Text = $"{item.LineTotal:N2}", FontSize = fontSize, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Right }; Grid.SetColumn(aTxt, 3); row.Children.Add(aTxt);

                itemsPanel.Children.Add(row);
            }
            stack.Children.Add(new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0, 0, 0, 0.9), Child = itemsPanel });

            // Bottom Connected Summary Box
            var r4 = new Grid();
            r4.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.54, GridUnitType.Star) });
            r4.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.46, GridUnitType.Star) });

            var leftSum = new StackPanel { Margin = new Thickness(8, 6, 8, 6) };
            leftSum.Children.Add(new TextBlock { Text = "AMOUNT IN WORDS:", FontSize = fontSize - 0.8, FontWeight = FontWeights.Bold });
            leftSum.Children.Add(new TextBlock { Text = $"INR {NumberToWordsConverter.ToIndianCurrencyWords(invoice.GrandTotal)}", FontSize = fontSize, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 6) });
            leftSum.Children.Add(new TextBlock { Text = "Note: Non-GST Estimate / Cash Memo.", FontSize = fontSize - 1.1 });
            leftSum.Children.Add(new TextBlock { Text = settings.TermsAndConditions, FontSize = fontSize - 1.2, TextWrapping = TextWrapping.Wrap });
            var leftSumBorder = new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0, 0, 0.8, 0.9), Child = leftSum };
            Grid.SetColumn(leftSumBorder, 0);
            r4.Children.Add(leftSumBorder);

            var rightSum = new StackPanel { Margin = new Thickness(8, 6, 8, 6) };
            AddKvRow(rightSum, "Parts Subtotal:", $"{cur}{invoice.Subtotal:N2}", fontSize, true);
            if (invoice.PaidServiceAmount > 0)
                AddKvRow(rightSum, "Paid Service / Labour:", $"{cur}{invoice.PaidServiceAmount:N2}", fontSize, true);
            if (invoice.DiscountTotal > 0)
                AddKvRow(rightSum, "Discount:", $"-{cur}{invoice.DiscountTotal:N2}", fontSize, false);
            if (Math.Abs(invoice.RoundOffAmount) > 0.001m)
            {
                var sign = invoice.RoundOffAmount >= 0 ? "+" : "-";
                AddKvRow(rightSum, "Round Off:", $"{sign}{cur}{Math.Abs(invoice.RoundOffAmount):N2}", fontSize - 0.4, false);
            }

            var gtBorder = new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0, 0.9, 0, 0), Margin = new Thickness(0, 5, 0, 0), Padding = new Thickness(0, 4, 0, 0) };
            var gtGrid = new Grid();
            gtGrid.Children.Add(new TextBlock { Text = "Grand Total:", FontSize = fontSize + 1.8, FontWeight = FontWeights.Bold });
            gtGrid.Children.Add(new TextBlock { Text = $"{cur}{invoice.GrandTotal:N2}", FontSize = fontSize + 2.0, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Right });
            gtBorder.Child = gtGrid;
            rightSum.Children.Add(gtBorder);

            AppendPaymentRows(rightSum, invoice, settings, fontSize);

            var rightSumBorder = new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0, 0, 0, 0.9), Child = rightSum };
            Grid.SetColumn(rightSumBorder, 1);
            r4.Children.Add(rightSumBorder);
            stack.Children.Add(r4);

            // Customer Signature (Left) + Authorised Signatory (Right)
            var sigGrid = new Grid { Margin = new Thickness(10, 8, 10, 8) };
            sigGrid.Children.Add(new TextBlock { Text = "Customer Signature", FontSize = fontSize - 0.8, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 24, 0, 0) });
            var authPanel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
            authPanel.Children.Add(new TextBlock { Text = $"For : {settings.BusinessName}", FontSize = fontSize + 0.5, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Right });
            authPanel.Children.Add(new TextBlock { Text = "Authorised Signatory", FontSize = fontSize - 0.8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) });
            sigGrid.Children.Add(authPanel);
            stack.Children.Add(sigGrid);

            outer.Child = stack;
            return outer;
        }

        private static void AddKvRow(StackPanel stack, string label, string value, double fontSize, bool boldValue)
        {
            var g = new Grid { Margin = new Thickness(0, 1, 0, 1) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(new TextBlock { Text = label + " ", FontSize = fontSize - 0.2 });
            var val = new TextBlock { Text = value ?? string.Empty, FontSize = fontSize - 0.2, FontWeight = boldValue ? FontWeights.Bold : FontWeights.Normal, TextAlignment = TextAlignment.Right, TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(val, 1);
            g.Children.Add(val);
            stack.Children.Add(g);
        }

        private static void AddHdrCell(Grid grid, int row, int col, string text, double fontSize, bool isLast)
        {
            var b = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0, 0, isLast ? 0 : 0.7, 0.8),
                Background = new SolidColorBrush(Color.FromRgb(243, 244, 246)),
                Padding = new Thickness(3, 3, 3, 3),
                Child = new TextBlock { Text = text, FontSize = fontSize - 0.4, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center }
            };
            Grid.SetRow(b, row);
            Grid.SetColumn(b, col);
            grid.Children.Add(b);
        }

        private static void AddDataCell(Grid grid, int row, int col, string text, double fontSize, TextAlignment align, bool bold, bool isLast, double vPad = 2.0)
        {
            var b = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0, 0, isLast ? 0 : 0.6, 0),
                Padding = new Thickness(3, vPad, 3, vPad),
                Child = new TextBlock { Text = text ?? string.Empty, FontSize = fontSize - 0.3, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, TextAlignment = align, TextWrapping = TextWrapping.Wrap }
            };
            Grid.SetRow(b, row);
            Grid.SetColumn(b, col);
            grid.Children.Add(b);
        }

        private static UIElement BuildThermalReceipt(Invoice invoice, BusinessSettings settings, bool isEstimate)
        {
            const double pt = 96.0 / 72.0;
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = settings.BusinessName, FontSize = 13 * pt, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center });
            stack.Children.Add(new TextBlock { Text = isEstimate ? "ESTIMATE" : "TAX INVOICE", FontSize = 9.5 * pt, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center });
            if (!isEstimate && !string.IsNullOrWhiteSpace(settings.GSTIN))
                stack.Children.Add(new TextBlock { Text = $"GSTIN: {settings.GSTIN}", FontSize = 7.5 * pt, HorizontalAlignment = HorizontalAlignment.Center });
            stack.Children.Add(new TextBlock { Text = $"{(isEstimate ? "Bill" : "Inv")}: {invoice.InvoiceNumber}  {invoice.InvoiceDate:dd-MM-yy}", FontSize = 8 * pt, Margin = new Thickness(0, 4, 0, 0) });
            stack.Children.Add(new TextBlock { Text = $"M/s: {invoice.CustomerNameSnapshot}  {invoice.VehicleNumberSnapshot}", FontSize = 8 * pt, Margin = new Thickness(0, 0, 0, 4) });

            foreach (var item in invoice.Items)
            {
                stack.Children.Add(new TextBlock { Text = $"{item.DescriptionSnapshot} x{item.Quantity:0.##} = {settings.CurrencySymbol}{item.LineTotal:N2}", FontSize = 7.8 * pt, TextWrapping = TextWrapping.Wrap });
            }

            if (invoice.PaidServiceAmount > 0)
                stack.Children.Add(new TextBlock { Text = $"Paid Service: {settings.CurrencySymbol}{invoice.PaidServiceAmount:N2}", FontSize = 8 * pt });
            if (!isEstimate)
                stack.Children.Add(new TextBlock { Text = $"Tax: {settings.CurrencySymbol}{invoice.TaxTotal:N2}", FontSize = 8 * pt });
            stack.Children.Add(new TextBlock { Text = $"Total: {settings.CurrencySymbol}{invoice.GrandTotal:N2}", FontSize = 10 * pt, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 2, 0, 0) });
            var showPay = invoice.ShowPaymentOnBill ?? settings.EnablePaymentTracking;
            if (showPay && (invoice.BalanceDue > 0.009m || invoice.AmountPaid > 0.009m))
            {
                if (invoice.Payments != null && invoice.Payments.Count > 1)
                {
                    for (var i = 0; i < invoice.Payments.Count; i++)
                    {
                        var p = invoice.Payments[i];
                        var pMode = string.IsNullOrWhiteSpace(p.PaymentMode) ? "Cash" : p.PaymentMode;
                        stack.Children.Add(new TextBlock { Text = $"Pay #{i + 1} ({p.PaymentDate.ToLocalTime():dd-MM}, {pMode}): {settings.CurrencySymbol}{p.Amount:N2}", FontSize = 7.5 * pt });
                    }
                    stack.Children.Add(new TextBlock { Text = $"Total Paid: {settings.CurrencySymbol}{invoice.AmountPaid:N2}", FontSize = 8 * pt });
                }
                else
                {
                    var modeText = string.IsNullOrWhiteSpace(invoice.PaymentMode) ? "Cash" : invoice.PaymentMode;
                    stack.Children.Add(new TextBlock { Text = $"Payment Mode: {(invoice.AmountPaid > 0.009m ? modeText : $"{modeText} (Unpaid)")}", FontSize = 8 * pt });
                    stack.Children.Add(new TextBlock { Text = $"Paid: {settings.CurrencySymbol}{invoice.AmountPaid:N2}", FontSize = 8 * pt });
                }

                if (invoice.BalanceDue > 0.009m)
                    stack.Children.Add(new TextBlock { Text = $"Pending Due: {settings.CurrencySymbol}{invoice.BalanceDue:N2}", FontSize = 8.5 * pt, FontWeight = FontWeights.Bold });
                else
                    stack.Children.Add(new TextBlock { Text = $"Balance Due: {settings.CurrencySymbol}0.00 (Paid)", FontSize = 8 * pt });
            }
            return stack;
        }

        private static string BuildBankDetailsLine(BusinessSettings settings)
        {
            var parts = new[]
            {
                string.IsNullOrWhiteSpace(settings.BankName) ? null : settings.BankName.Trim(),
                string.IsNullOrWhiteSpace(settings.BankAccountNumber) ? null : $"A/C: {settings.BankAccountNumber.Trim()}",
                string.IsNullOrWhiteSpace(settings.BankIfsc) ? null : $"IFSC: {settings.BankIfsc.Trim()}",
                string.IsNullOrWhiteSpace(settings.UpiId) ? null : $"UPI: {settings.UpiId.Trim()}"
            }.Where(x => !string.IsNullOrWhiteSpace(x)).ToArray();
            return string.Join("   |   ", parts);
        }

        private static UIElement BuildHsnTaxSummaryGrid(Invoice invoice, BusinessSettings settings, double fontSize)
        {
            var small = Math.Max(7.0, fontSize - 1.2);
            var cur = settings.CurrencySymbol;
            var entries = invoice.Items
                .Select(it => new
                {
                    Hsn = string.IsNullOrWhiteSpace(it.HsnSacSnapshot) ? "-" : it.HsnSacSnapshot.Trim(),
                    Rate = it.TaxRate,
                    Taxable = Math.Max(0m, it.LineTotal - it.TaxAmount),
                    Tax = it.TaxAmount
                })
                .ToList();

            if (invoice.PaidServiceAmount > 0m)
            {
                var svcTaxable = invoice.PaidServiceTaxRate > 0m && invoice.PaidServiceTaxAmount > 0m
                    ? Math.Round(invoice.PaidServiceTaxAmount / (invoice.PaidServiceTaxRate / 100m), 2, MidpointRounding.AwayFromZero)
                    : invoice.PaidServiceAmount;
                entries.Add(new
                {
                    Hsn = string.IsNullOrWhiteSpace(settings.DefaultServiceSacCode) ? "9987" : settings.DefaultServiceSacCode.Trim(),
                    Rate = invoice.PaidServiceTaxRate,
                    Taxable = svcTaxable,
                    Tax = invoice.PaidServiceTaxAmount
                });
            }

            var grouped = entries
                .GroupBy(e => new { e.Hsn, e.Rate })
                .Select(g => new
                {
                    g.Key.Hsn,
                    g.Key.Rate,
                    Taxable = g.Sum(x => x.Taxable),
                    Tax = g.Sum(x => x.Tax)
                })
                .ToList();

            if (grouped.Count == 0) return null;

            var grid = new Grid { Margin = new Thickness(0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
            if (invoice.IsInterState)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
            }
            else
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
            }
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            AddHdrCell(grid, 0, 0, "HSN/SAC", small, false);
            AddHdrCell(grid, 0, 1, "Taxable Val", small, false);
            if (invoice.IsInterState)
            {
                AddHdrCell(grid, 0, 2, "IGST (% / Amt)", small, false);
                AddHdrCell(grid, 0, 3, "Total Tax", small, true);
            }
            else
            {
                AddHdrCell(grid, 0, 2, "CGST (% / Amt)", small, false);
                AddHdrCell(grid, 0, 3, "SGST (% / Amt)", small, false);
                AddHdrCell(grid, 0, 4, "Total Tax", small, true);
            }

            for (var i = 0; i < grouped.Count; i++)
            {
                var r = grouped[i];
                var rowIdx = i + 1;
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                AddDataCell(grid, rowIdx, 0, r.Hsn, small, TextAlignment.Center, false, false, 1.2);
                AddDataCell(grid, rowIdx, 1, $"{cur}{r.Taxable:N2}", small, TextAlignment.Right, false, false, 1.2);
                if (invoice.IsInterState)
                {
                    AddDataCell(grid, rowIdx, 2, $"{r.Rate:0.#}% ({cur}{r.Tax:N2})", small, TextAlignment.Right, false, false, 1.2);
                    AddDataCell(grid, rowIdx, 3, $"{cur}{r.Tax:N2}", small, TextAlignment.Right, true, true, 1.2);
                }
                else
                {
                    var halfRate = r.Rate / 2m;
                    var cgst = Math.Round(r.Tax / 2m, 2, MidpointRounding.AwayFromZero);
                    var sgst = r.Tax - cgst;
                    AddDataCell(grid, rowIdx, 2, $"{halfRate:0.##}% ({cur}{cgst:N2})", small, TextAlignment.Right, false, false, 1.2);
                    AddDataCell(grid, rowIdx, 3, $"{halfRate:0.##}% ({cur}{sgst:N2})", small, TextAlignment.Right, false, false, 1.2);
                    AddDataCell(grid, rowIdx, 4, $"{cur}{r.Tax:N2}", small, TextAlignment.Right, true, true, 1.2);
                }
            }

            return new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0, 0, 0, 0.8), Child = grid };
        }

        private static void AppendPaymentRows(StackPanel stack, Invoice invoice, BusinessSettings settings, double fontSize)
        {
            var showPay = invoice.ShowPaymentOnBill ?? settings.EnablePaymentTracking;
            if (!showPay) return;
            if (invoice.BalanceDue <= 0.009m && invoice.AmountPaid <= 0.009m) return;

            var cur = settings.CurrencySymbol;
            if (invoice.Payments != null && invoice.Payments.Count > 1)
            {
                if (invoice.Payments.Count <= 4)
                {
                    for (var i = 0; i < invoice.Payments.Count; i++)
                    {
                        var p = invoice.Payments[i];
                        var pMode = string.IsNullOrWhiteSpace(p.PaymentMode) ? "Cash" : p.PaymentMode;
                        AddKvRow(stack, $"Pay #{i + 1} ({p.PaymentDate.ToLocalTime():dd-MM}, {pMode}):", $"{cur}{p.Amount:N2}", fontSize - 0.8, false);
                    }
                }
                else
                {
                    for (var i = 0; i < 3; i++)
                    {
                        var p = invoice.Payments[i];
                        var pMode = string.IsNullOrWhiteSpace(p.PaymentMode) ? "Cash" : p.PaymentMode;
                        AddKvRow(stack, $"Pay #{i + 1} ({p.PaymentDate.ToLocalTime():dd-MM}, {pMode}):", $"{cur}{p.Amount:N2}", fontSize - 0.8, false);
                    }
                    var remSum = invoice.Payments.Skip(3).Sum(p => p.Amount);
                    AddKvRow(stack, $"+{invoice.Payments.Count - 3} more payments:", $"{cur}{remSum:N2}", fontSize - 0.8, false);
                }

                AddKvRow(stack, "Total Paid:", $"{cur}{invoice.AmountPaid:N2}", fontSize - 0.5, false);
            }
            else
            {
                var mode = string.IsNullOrWhiteSpace(invoice.PaymentMode) ? "Cash" : invoice.PaymentMode;
                AddKvRow(stack, "Payment Mode:", invoice.AmountPaid > 0.009m ? mode : $"{mode} (Unpaid)", fontSize - 0.5, false);
                AddKvRow(stack, "Paid Amount:", $"{cur}{invoice.AmountPaid:N2}", fontSize - 0.5, false);
            }

            if (invoice.BalanceDue > 0.009m)
                AddKvRow(stack, "Pending / Balance Due:", $"{cur}{invoice.BalanceDue:N2}", fontSize - 0.3, true);
            else
                AddKvRow(stack, "Balance Due:", $"{cur}0.00 (Paid)", fontSize - 0.5, false);
        }
    }
}
