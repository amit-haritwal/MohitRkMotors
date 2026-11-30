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
        public static Size GetPageSizeDip(PaperSizeOption option)
        {
            const double mm = 96.0 / 25.4;
            switch (option)
            {
                case PaperSizeOption.A3:
                    return new Size(297 * mm, 420 * mm);
                case PaperSizeOption.A5:
                    return new Size(148 * mm, 210 * mm);
                case PaperSizeOption.Thermal80mm:
                    return new Size(80 * mm, 297 * mm);
                case PaperSizeOption.Thermal58mm:
                    return new Size(58 * mm, 297 * mm);
                default:
                    return new Size(210 * mm, 297 * mm);
            }
        }

        public static FixedDocument BuildFixedDocument(Invoice invoice, BusinessSettings settings)
        {
            var pageSize = GetPageSizeDip(settings.PaperSize);
            var isThermal = settings.PaperSize == PaperSizeOption.Thermal80mm || settings.PaperSize == PaperSizeOption.Thermal58mm;
            var isEstimate = invoice.BillType == BillType.Estimate;

            var doc = new FixedDocument();
            doc.DocumentPaginator.PageSize = pageSize;

            var margin = isThermal ? 12.0 : (settings.PaperSize == PaperSizeOption.A5 ? 18.0 : 28.0);
            var contentWidth = pageSize.Width - (margin * 2);

            var fixedPage = new FixedPage
            {
                Width = pageSize.Width,
                Height = pageSize.Height,
                Background = Brushes.White
            };

            var rootContainer = new StackPanel
            {
                Width = contentWidth,
                Margin = new Thickness(margin)
            };

            if (isThermal)
            {
                rootContainer.Children.Add(BuildThermalReceipt(invoice, settings, isEstimate));
            }
            else
            {
                rootContainer.Children.Add(BuildTallySheet(invoice, settings, isEstimate));
            }

            fixedPage.Children.Add(rootContainer);
            fixedPage.Measure(pageSize);
            fixedPage.Arrange(new Rect(new Point(0, 0), pageSize));
            fixedPage.UpdateLayout();

            var pageContent = new PageContent();
            ((IAddChild)pageContent).AddChild(fixedPage);
            doc.Pages.Add(pageContent);
            return doc;
        }

        public static bool PrintInvoice(Invoice invoice, BusinessSettings settings, bool showDialog = false, string overridePrinterName = null)
        {
            var doc = BuildFixedDocument(invoice, settings);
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

            if (showDialog && dialog.ShowDialog() != true)
                return false;

            dialog.PrintDocument(doc.DocumentPaginator, $"{(invoice.BillType == BillType.Estimate ? "Estimate" : "Invoice")}-{invoice.InvoiceNumber}");
            return true;
        }

        private static UIElement BuildTallySheet(Invoice invoice, BusinessSettings settings, bool isEstimate)
        {
            var isA5 = settings.PaperSize == PaperSizeOption.A5;
            var isA3 = settings.PaperSize == PaperSizeOption.A3;
            var baseFont = isA5 ? 8.2 : (isA3 ? 11.5 : 9.5);

            var sheet = new StackPanel();

            // Centered Title above box (like Tally: INVOICE / TAX INVOICE / ESTIMATE)
            var title = isEstimate
                ? (string.IsNullOrWhiteSpace(settings.DocumentTitle) ? "ESTIMATE" : settings.DocumentTitle.ToUpperInvariant())
                : "TAX INVOICE";
            sheet.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = baseFont + 2.5,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 4)
            });

            // Main Outer Box
            var outerBox = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0.9)
            };
            var innerStack = new StackPanel();

            // 1. Top 2-Column Header (Left: Seller + Party, Right: Invoice Metadata Grid)
            innerStack.Children.Add(BuildTallyTopHeader(invoice, settings, baseFont, isEstimate));

            // 2. Items Table + Subtotal + CGST/SGST/IGST + Total Row
            innerStack.Children.Add(BuildTallyItemsTable(invoice, settings, baseFont, isEstimate, isA5));

            // 3. Amount in Words + E.&O.E + Declaration & Signatory
            innerStack.Children.Add(BuildTallyFooter(invoice, settings, baseFont, isEstimate));

            outerBox.Child = innerStack;
            sheet.Children.Add(outerBox);

            // Bottom centered note
            sheet.Children.Add(new TextBlock
            {
                Text = isEstimate ? "This is a Computer Generated Estimate" : "This is a Computer Generated Invoice",
                FontSize = baseFont - 1.0,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 0)
            });

            return sheet;
        }

        private static UIElement BuildTallyTopHeader(Invoice invoice, BusinessSettings settings, double fontSize, bool isEstimate)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.05, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.95, GridUnitType.Star) });

            // LEFT COLUMN: Seller + Party
            var leftStack = new StackPanel();
            var (bizStateName, bizStateCode) = IndianStates.SplitStateNameAndCode(settings.BusinessStateCodeAndName);
            var (posName, posCode) = IndianStates.SplitStateNameAndCode(string.IsNullOrWhiteSpace(invoice.PlaceOfSupply) ? settings.BusinessStateCodeAndName : invoice.PlaceOfSupply);

            // Seller box
            var sellerStack = new StackPanel();
            sellerStack.Children.Add(new TextBlock { Text = settings.BusinessName.ToUpperInvariant(), FontSize = fontSize + 1.0, FontWeight = FontWeights.Bold });
            if (!string.IsNullOrWhiteSpace(settings.Address))
                sellerStack.Children.Add(new TextBlock { Text = settings.Address, FontSize = fontSize, TextWrapping = TextWrapping.Wrap });
            if (!isEstimate && !string.IsNullOrWhiteSpace(settings.GSTIN))
                sellerStack.Children.Add(new TextBlock { Text = $"GSTIN/UIN : {settings.GSTIN}", FontSize = fontSize });
            if (!isEstimate)
                sellerStack.Children.Add(new TextBlock { Text = $"State Name : {bizStateName}, Code : {bizStateCode}", FontSize = fontSize });
            if (!string.IsNullOrWhiteSpace(settings.Phone))
                sellerStack.Children.Add(new TextBlock { Text = $"Contact : {settings.Phone}", FontSize = fontSize });

            leftStack.Children.Add(new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0, 0, 0.7, 0.7),
                Padding = new Thickness(6, 5, 6, 5),
                Child = sellerStack
            });

            if (!isEstimate)
            {
                // Consignee (Ship to)
                leftStack.Children.Add(BuildPartyBox("Consignee (Ship to)", invoice, posName, posCode, fontSize, includeGstin: true));
                // Buyer (Bill to)
                leftStack.Children.Add(BuildPartyBox("Buyer (Bill to)", invoice, posName, posCode, fontSize, includeGstin: true));
            }
            else
            {
                // Non-GST: single compact Customer (M/s.) box
                var custStack = new StackPanel();
                custStack.Children.Add(new TextBlock { Text = "Customer (M/s.)", FontSize = fontSize - 0.8, Foreground = Brushes.DimGray });
                custStack.Children.Add(new TextBlock { Text = invoice.CustomerNameSnapshot.ToUpperInvariant(), FontSize = fontSize + 0.5, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
                if (!string.IsNullOrWhiteSpace(invoice.CustomerPhoneSnapshot))
                    custStack.Children.Add(new TextBlock { Text = $"Contact : {invoice.CustomerPhoneSnapshot}", FontSize = fontSize });
                if (!string.IsNullOrWhiteSpace(invoice.CustomerAddressSnapshot))
                    custStack.Children.Add(new TextBlock { Text = invoice.CustomerAddressSnapshot, FontSize = fontSize, TextWrapping = TextWrapping.Wrap });

                leftStack.Children.Add(new Border
                {
                    BorderBrush = Brushes.Black,
                    BorderThickness = new Thickness(0, 0, 0.7, 0.7),
                    Padding = new Thickness(6, 5, 6, 5),
                    Child = custStack
                });
            }

            Grid.SetColumn(leftStack, 0);
            grid.Children.Add(leftStack);

            // RIGHT COLUMN: Metadata cells
            var rightGrid = new Grid();
            rightGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rightGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            void AddMetaRow(int rowIdx, string lbl1, string val1, bool bold1, string lbl2, string val2, bool bold2)
            {
                rightGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                AddMetaCell(rightGrid, rowIdx, 0, lbl1, val1, fontSize, bold1, new Thickness(0, 0, 0.7, 0.7));
                AddMetaCell(rightGrid, rowIdx, 1, lbl2, val2, fontSize, bold2, new Thickness(0, 0, 0, 0.7));
            }

            if (!isEstimate)
            {
                AddMetaRow(0, "Invoice No.", invoice.InvoiceNumber, true, "Dated", invoice.InvoiceDate.ToString("dd-MMM-yy"), true);
                AddMetaRow(1, "Mode/Terms of Payment", invoice.PaymentMode, false, "Motor Vehicle No.", string.IsNullOrWhiteSpace(invoice.VehicleNumberSnapshot) ? "-" : invoice.VehicleNumberSnapshot, true);
                AddMetaRow(2, "Vehicle Model", string.IsNullOrWhiteSpace(invoice.VehicleNameSnapshot) ? "-" : invoice.VehicleNameSnapshot, false, "Odometer (K.M.)", string.IsNullOrWhiteSpace(invoice.KilometersSnapshot) ? "-" : invoice.KilometersSnapshot, false);
                AddMetaRow(3, "Place of Supply", string.IsNullOrWhiteSpace(invoice.PlaceOfSupply) ? settings.BusinessStateCodeAndName : invoice.PlaceOfSupply, false, "Tax Type", invoice.IsInterState ? "IGST (Inter-State)" : "CGST + SGST", false);
                AddMetaRow(4, "Customer Phone", string.IsNullOrWhiteSpace(invoice.CustomerPhoneSnapshot) ? "-" : invoice.CustomerPhoneSnapshot, false, "Reverse Charge", "No", false);
            }
            else
            {
                AddMetaRow(0, "Bill No.", invoice.InvoiceNumber, true, "Dated", invoice.InvoiceDate.ToString("dd-MMM-yy"), true);
                AddMetaRow(1, "Motor Vehicle No.", string.IsNullOrWhiteSpace(invoice.VehicleNumberSnapshot) ? "-" : invoice.VehicleNumberSnapshot, true, "Odometer (K.M.)", string.IsNullOrWhiteSpace(invoice.KilometersSnapshot) ? "-" : invoice.KilometersSnapshot, false);
                AddMetaRow(2, "Vehicle Model", string.IsNullOrWhiteSpace(invoice.VehicleNameSnapshot) ? "-" : invoice.VehicleNameSnapshot, false, "Payment Mode", invoice.PaymentMode, false);
            }

            Grid.SetColumn(rightGrid, 1);
            grid.Children.Add(rightGrid);
            return grid;
        }

        private static Border BuildPartyBox(string heading, Invoice invoice, string posName, string posCode, double fontSize, bool includeGstin)
        {
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = heading, FontSize = fontSize - 0.8, Foreground = Brushes.DimGray });
            stack.Children.Add(new TextBlock { Text = invoice.CustomerNameSnapshot.ToUpperInvariant(), FontSize = fontSize + 0.3, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
            if (!string.IsNullOrWhiteSpace(invoice.CustomerAddressSnapshot))
                stack.Children.Add(new TextBlock { Text = invoice.CustomerAddressSnapshot, FontSize = fontSize - 0.3, TextWrapping = TextWrapping.Wrap });
            if (includeGstin && !string.IsNullOrWhiteSpace(invoice.CustomerGstinSnapshot))
                stack.Children.Add(new TextBlock { Text = $"GSTIN/UIN  : {invoice.CustomerGstinSnapshot}", FontSize = fontSize - 0.2 });
            stack.Children.Add(new TextBlock { Text = $"State Name : {posName}, Code : {posCode}", FontSize = fontSize - 0.2 });

            return new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0, 0, 0.7, 0.7),
                Padding = new Thickness(6, 4, 6, 4),
                Child = stack
            };
        }

        private static void AddMetaCell(Grid grid, int row, int col, string label, string value, double fontSize, bool boldValue, Thickness border)
        {
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = label, FontSize = fontSize - 0.9, Foreground = Brushes.DimGray });
            sp.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(value) ? " " : value,
                FontSize = fontSize,
                FontWeight = boldValue ? FontWeights.Bold : FontWeights.Normal,
                TextWrapping = TextWrapping.Wrap
            });

            var b = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = border,
                Padding = new Thickness(6, 4, 6, 4),
                Child = sp
            };
            Grid.SetRow(b, row);
            Grid.SetColumn(b, col);
            grid.Children.Add(b);
        }

        private static UIElement BuildTallyItemsTable(Invoice invoice, BusinessSettings settings, double fontSize, bool isEstimate, bool isA5)
        {
            var grid = new Grid();
            if (!isEstimate)
            {
                // GST: Sl No. | Description of Goods | HSN/SAC | Quantity | Rate | per | Amount
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 24 : 30) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 52 : 66) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 52 : 64) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 54 : 68) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 26 : 32) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 68 : 88) });
            }
            else
            {
                // Non-GST: Sl No. | Description of Goods / Services | Quantity | Rate | per | Amount
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 26 : 32) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 56 : 70) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 58 : 74) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 28 : 34) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 74 : 96) });
            }

            // Header row
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            if (!isEstimate)
            {
                AddTableHeaderCell(grid, 0, 0, "Sl\nNo.", fontSize, TextAlignment.Center, false);
                AddTableHeaderCell(grid, 0, 1, "Description of Goods", fontSize, TextAlignment.Center, false);
                AddTableHeaderCell(grid, 0, 2, "HSN/SAC", fontSize, TextAlignment.Center, false);
                AddTableHeaderCell(grid, 0, 3, "Quantity", fontSize, TextAlignment.Center, false);
                AddTableHeaderCell(grid, 0, 4, "Rate", fontSize, TextAlignment.Center, false);
                AddTableHeaderCell(grid, 0, 5, "per", fontSize, TextAlignment.Center, false);
                AddTableHeaderCell(grid, 0, 6, "Amount", fontSize, TextAlignment.Center, true);
            }
            else
            {
                AddTableHeaderCell(grid, 0, 0, "Sl\nNo.", fontSize, TextAlignment.Center, false);
                AddTableHeaderCell(grid, 0, 1, "Description of Goods / Services", fontSize, TextAlignment.Center, false);
                AddTableHeaderCell(grid, 0, 2, "Quantity", fontSize, TextAlignment.Center, false);
                AddTableHeaderCell(grid, 0, 3, "Rate", fontSize, TextAlignment.Center, false);
                AddTableHeaderCell(grid, 0, 4, "per", fontSize, TextAlignment.Center, false);
                AddTableHeaderCell(grid, 0, 5, "Amount", fontSize, TextAlignment.Center, true);
            }

            var rowIdx = 1;
            var totalQty = 0m;

            // Item rows
            for (var i = 0; i < invoice.Items.Count; i++)
            {
                var item = invoice.Items[i];
                totalQty += item.Quantity;
                var taxableLine = isEstimate ? item.LineTotal : Math.Max(0m, item.LineTotal - item.TaxAmount);
                var unitLabel = string.IsNullOrWhiteSpace(item.Unit) ? "P" : item.Unit;

                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                if (!isEstimate)
                {
                    AddTallyRowCell(grid, rowIdx, 0, (i + 1).ToString(), fontSize, TextAlignment.Center, false, false);
                    AddTallyRowCell(grid, rowIdx, 1, item.DescriptionSnapshot.ToUpperInvariant(), fontSize, TextAlignment.Left, true, false);
                    AddTallyRowCell(grid, rowIdx, 2, string.IsNullOrWhiteSpace(item.HsnSacSnapshot) ? "-" : item.HsnSacSnapshot, fontSize, TextAlignment.Center, false, false);
                    AddTallyRowCell(grid, rowIdx, 3, $"{item.Quantity:0.00} {unitLabel}", fontSize, TextAlignment.Right, true, false);
                    AddTallyRowCell(grid, rowIdx, 4, $"{item.UnitPrice:N2}", fontSize, TextAlignment.Right, false, false);
                    AddTallyRowCell(grid, rowIdx, 5, unitLabel, fontSize, TextAlignment.Center, false, false);
                    AddTallyRowCell(grid, rowIdx, 6, $"{taxableLine:N2}", fontSize, TextAlignment.Right, true, true);
                }
                else
                {
                    AddTallyRowCell(grid, rowIdx, 0, (i + 1).ToString(), fontSize, TextAlignment.Center, false, false);
                    AddTallyRowCell(grid, rowIdx, 1, item.DescriptionSnapshot.ToUpperInvariant(), fontSize, TextAlignment.Left, true, false);
                    AddTallyRowCell(grid, rowIdx, 2, $"{item.Quantity:0.##} {unitLabel}", fontSize, TextAlignment.Right, true, false);
                    AddTallyRowCell(grid, rowIdx, 3, $"{item.UnitPrice:N2}", fontSize, TextAlignment.Right, false, false);
                    AddTallyRowCell(grid, rowIdx, 4, unitLabel, fontSize, TextAlignment.Center, false, false);
                    AddTallyRowCell(grid, rowIdx, 5, $"{taxableLine:N2}", fontSize, TextAlignment.Right, true, true);
                }
                rowIdx++;
            }

            // Subtotal & Tax/Discount breakdown rows inside the table (just like Tally!)
            var amtCol = isEstimate ? 5 : 6;
            var descCol = 1;
            var rateCol = isEstimate ? 3 : 4;
            var taxableSubtotal = Math.Max(0m, invoice.Subtotal - invoice.DiscountTotal);

            if (!isEstimate)
            {
                // Subtotal line in Amount column
                AddTallySummaryLineRow(grid, ref rowIdx, amtCol, descCol, rateCol, string.Empty, string.Empty, $"{taxableSubtotal:N2}", fontSize, topLineInAmt: true, bold: false);

                if (invoice.PaidServiceAmount > 0)
                    AddTallySummaryLineRow(grid, ref rowIdx, amtCol, descCol, rateCol, "PAID SERVICE CHARGES", string.Empty, $"{invoice.PaidServiceAmount:N2}", fontSize, topLineInAmt: false, bold: true);

                if (invoice.IsInterState)
                {
                    var effRate = taxableSubtotal > 0 ? Math.Round((invoice.TaxTotal / taxableSubtotal) * 100m, 1) : settings.DefaultTaxRate;
                    AddTallySummaryLineRow(grid, ref rowIdx, amtCol, descCol, rateCol, "IGST A/C", $"{effRate:0.#} %", $"{invoice.TaxTotal:N2}", fontSize, topLineInAmt: false, bold: true);
                }
                else
                {
                    var cgst = Math.Round(invoice.TaxTotal / 2m, 2, MidpointRounding.AwayFromZero);
                    var sgst = invoice.TaxTotal - cgst;
                    var halfRate = taxableSubtotal > 0 ? Math.Round(((invoice.TaxTotal / 2m) / taxableSubtotal) * 100m, 1) : (settings.DefaultTaxRate / 2m);
                    AddTallySummaryLineRow(grid, ref rowIdx, amtCol, descCol, rateCol, "CGST A/C", $"{halfRate:0.#} %", $"{cgst:N2}", fontSize, topLineInAmt: false, bold: true);
                    AddTallySummaryLineRow(grid, ref rowIdx, amtCol, descCol, rateCol, "SGST A/C", $"{halfRate:0.#} %", $"{sgst:N2}", fontSize, topLineInAmt: false, bold: true);
                }
            }
            else
            {
                if (invoice.DiscountTotal > 0 || invoice.PaidServiceAmount > 0)
                {
                    AddTallySummaryLineRow(grid, ref rowIdx, amtCol, descCol, rateCol, "SUBTOTAL", string.Empty, $"{invoice.Subtotal:N2}", fontSize, topLineInAmt: true, bold: false);
                    if (invoice.DiscountTotal > 0)
                        AddTallySummaryLineRow(grid, ref rowIdx, amtCol, descCol, rateCol, "LESS: DISCOUNT", string.Empty, $"-{invoice.DiscountTotal:N2}", fontSize, topLineInAmt: false, bold: false);
                    if (invoice.PaidServiceAmount > 0)
                        AddTallySummaryLineRow(grid, ref rowIdx, amtCol, descCol, rateCol, "PAID SERVICE", string.Empty, $"{invoice.PaidServiceAmount:N2}", fontSize, topLineInAmt: false, bold: true);
                }
            }

            // Filler spacer row so the Tally table has clean breathing room
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(isA5 ? 42 : 68) });
            for (var c = 0; c <= amtCol; c++)
            {
                var filler = new Border
                {
                    BorderBrush = Brushes.Black,
                    BorderThickness = new Thickness(0, 0, c == amtCol ? 0 : 0.7, 0.7)
                };
                Grid.SetRow(filler, rowIdx);
                Grid.SetColumn(filler, c);
                grid.Children.Add(filler);
            }
            rowIdx++;

            // Total Row
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var qtyCol = isEstimate ? 2 : 3;
            for (var c = 0; c <= amtCol; c++)
            {
                string txt = string.Empty;
                var align = TextAlignment.Right;
                var isBold = true;

                if (c == descCol) txt = "Total";
                else if (c == qtyCol) txt = $"{totalQty:0.00}";
                else if (c == amtCol) txt = $"{settings.CurrencySymbol} {invoice.GrandTotal:N2}";

                var cell = new Border
                {
                    BorderBrush = Brushes.Black,
                    BorderThickness = new Thickness(0, 0, c == amtCol ? 0 : 0.7, 0.7),
                    Padding = new Thickness(4, 4, 4, 4),
                    Child = new TextBlock
                    {
                        Text = txt,
                        FontSize = fontSize + (c == amtCol ? 0.8 : 0),
                        FontWeight = isBold ? FontWeights.Bold : FontWeights.Normal,
                        TextAlignment = align
                    }
                };
                Grid.SetRow(cell, rowIdx);
                Grid.SetColumn(cell, c);
                grid.Children.Add(cell);
            }

            return grid;
        }

        private static void AddTableHeaderCell(Grid grid, int row, int col, string text, double fontSize, TextAlignment align, bool isLast)
        {
            var border = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0, 0, isLast ? 0 : 0.7, 0.7),
                Padding = new Thickness(4, 3, 4, 3),
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = fontSize - 0.3,
                    TextAlignment = align,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetRow(border, row);
            Grid.SetColumn(border, col);
            grid.Children.Add(border);
        }

        private static void AddTallyRowCell(Grid grid, int row, int col, string text, double fontSize, TextAlignment align, bool bold, bool isLast)
        {
            var border = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0, 0, isLast ? 0 : 0.7, 0),
                Padding = new Thickness(4, 2.5, 4, 2.5),
                Child = new TextBlock
                {
                    Text = text ?? string.Empty,
                    FontSize = fontSize,
                    FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
                    TextAlignment = align,
                    TextWrapping = TextWrapping.Wrap
                }
            };
            Grid.SetRow(border, row);
            Grid.SetColumn(border, col);
            grid.Children.Add(border);
        }

        private static void AddTallySummaryLineRow(Grid grid, ref int rowIdx, int amtCol, int descCol, int rateCol,
            string label, string rateText, string amountText, double fontSize, bool topLineInAmt, bool bold)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (var c = 0; c <= amtCol; c++)
            {
                string txt = string.Empty;
                var align = TextAlignment.Right;
                var isBold = bold;
                var isItalic = false;

                if (c == descCol)
                {
                    txt = label;
                    align = TextAlignment.Right;
                    isItalic = !string.IsNullOrEmpty(label) && label.Contains("A/C");
                }
                else if (c == rateCol)
                {
                    txt = rateText;
                    align = TextAlignment.Right;
                    isBold = false;
                }
                else if (c == amtCol)
                {
                    txt = amountText;
                    align = TextAlignment.Right;
                    isBold = true;
                }

                var topThick = (c == amtCol && topLineInAmt) ? 0.7 : 0;
                var border = new Border
                {
                    BorderBrush = Brushes.Black,
                    BorderThickness = new Thickness(0, topThick, c == amtCol ? 0 : 0.7, 0),
                    Padding = new Thickness(4, 2, 4, 2),
                    Child = new TextBlock
                    {
                        Text = txt,
                        FontSize = fontSize,
                        FontWeight = isBold ? FontWeights.Bold : FontWeights.Normal,
                        FontStyle = isItalic ? FontStyles.Italic : FontStyles.Normal,
                        TextAlignment = align
                    }
                };
                Grid.SetRow(border, rowIdx);
                Grid.SetColumn(border, c);
                grid.Children.Add(border);
            }
            rowIdx++;
        }

        private static UIElement BuildTallyFooter(Invoice invoice, BusinessSettings settings, double fontSize, bool isEstimate)
        {
            var stack = new StackPanel();

            // Amount Chargeable (in words) + E.&O.E
            var wordsGrid = new Grid { Margin = new Thickness(6, 5, 6, 5) };
            wordsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            wordsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var wordsLeft = new StackPanel();
            wordsLeft.Children.Add(new TextBlock
            {
                Text = isEstimate ? "Amount (in words)" : "Amount Chargeable (in words)",
                FontSize = fontSize - 0.8,
                Foreground = Brushes.DimGray
            });
            wordsLeft.Children.Add(new TextBlock
            {
                Text = $"INR {NumberToWordsConverter.ToIndianCurrencyWords(invoice.GrandTotal)}",
                FontSize = fontSize,
                FontWeight = FontWeights.Bold,
                TextWrapping = TextWrapping.Wrap
            });
            Grid.SetColumn(wordsLeft, 0);
            wordsGrid.Children.Add(wordsLeft);

            var eoe = new TextBlock
            {
                Text = "E. & O.E",
                FontSize = fontSize - 0.5,
                FontStyle = FontStyles.Italic,
                VerticalAlignment = VerticalAlignment.Top
            };
            Grid.SetColumn(eoe, 1);
            wordsGrid.Children.Add(eoe);

            stack.Children.Add(wordsGrid);

            if (settings.EnablePaymentTracking && invoice.AmountPaid > 0)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = $"Paid ({invoice.PaymentMode}): {settings.CurrencySymbol}{invoice.AmountPaid:N2}   |   Balance Due: {settings.CurrencySymbol}{invoice.BalanceDue:N2}",
                    FontSize = fontSize - 0.5,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(6, 0, 6, 4)
                });
            }

            // Declaration / Terms (left) + Signatory Box (right)
            var bottomGrid = new Grid();
            bottomGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
            bottomGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.85, GridUnitType.Star) });

            var declStack = new StackPanel { Margin = new Thickness(6, 6, 6, 6) };
            if (!isEstimate)
            {
                declStack.Children.Add(new TextBlock
                {
                    Text = "Declaration",
                    FontSize = fontSize - 0.5,
                    TextDecorations = TextDecorations.Underline
                });
                declStack.Children.Add(new TextBlock
                {
                    Text = "We declare that this invoice shows the actual price of the goods described and that all particulars are true and correct.",
                    FontSize = fontSize - 0.8,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            }
            else
            {
                declStack.Children.Add(new TextBlock
                {
                    Text = settings.TermsAndConditions,
                    FontSize = fontSize - 1.0,
                    TextWrapping = TextWrapping.Wrap
                });
            }
            Grid.SetColumn(declStack, 0);
            bottomGrid.Children.Add(declStack);

            var signBorder = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0.7, 0.7, 0, 0),
                Padding = new Thickness(8, 5, 8, 5),
                MinHeight = 52
            };
            var signGrid = new Grid();
            signGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            signGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var forText = new TextBlock
            {
                Text = $"for {settings.BusinessName.ToUpperInvariant()}",
                FontSize = fontSize - 0.2,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            Grid.SetRow(forText, 0);
            signGrid.Children.Add(forText);

            var authText = new TextBlock
            {
                Text = "Authorised Signatory",
                FontSize = fontSize - 0.5,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 18, 0, 0)
            };
            Grid.SetRow(authText, 1);
            signGrid.Children.Add(authText);

            signBorder.Child = signGrid;
            Grid.SetColumn(signBorder, 1);
            bottomGrid.Children.Add(signBorder);

            stack.Children.Add(bottomGrid);
            return stack;
        }

        private static UIElement BuildThermalReceipt(Invoice invoice, BusinessSettings settings, bool isEstimate)
        {
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = settings.BusinessName, FontSize = 13, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center });
            stack.Children.Add(new TextBlock { Text = isEstimate ? "ESTIMATE" : "TAX INVOICE", FontSize = 9.5, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center });
            if (!isEstimate && !string.IsNullOrWhiteSpace(settings.GSTIN))
                stack.Children.Add(new TextBlock { Text = $"GSTIN: {settings.GSTIN}", FontSize = 7.5, HorizontalAlignment = HorizontalAlignment.Center });
            stack.Children.Add(new TextBlock { Text = $"{(isEstimate ? "Bill" : "Inv")}: {invoice.InvoiceNumber}  {invoice.InvoiceDate:dd-MM-yy}", FontSize = 8, Margin = new Thickness(0, 4, 0, 0) });
            stack.Children.Add(new TextBlock { Text = $"M/s: {invoice.CustomerNameSnapshot}  {invoice.VehicleNumberSnapshot}", FontSize = 8, Margin = new Thickness(0, 0, 0, 4) });

            foreach (var item in invoice.Items)
            {
                stack.Children.Add(new TextBlock { Text = $"{item.DescriptionSnapshot} x{item.Quantity:0.##} = {settings.CurrencySymbol}{item.LineTotal:N2}", FontSize = 7.8, TextWrapping = TextWrapping.Wrap });
            }

            if (!isEstimate)
                stack.Children.Add(new TextBlock { Text = $"Tax: {settings.CurrencySymbol}{invoice.TaxTotal:N2}", FontSize = 8, Margin = new Thickness(0, 4, 0, 0) });
            stack.Children.Add(new TextBlock { Text = $"Total: {settings.CurrencySymbol}{invoice.GrandTotal:N2}", FontSize = 10, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 2, 0, 0) });
            return stack;
        }
    }
}
