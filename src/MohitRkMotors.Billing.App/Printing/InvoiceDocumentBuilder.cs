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
                rootContainer.Children.Add(BuildThermalReceipt(invoice, settings, isEstimate));
            else
                rootContainer.Children.Add(BuildStandardSheet(invoice, settings, isEstimate));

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

        private static UIElement BuildStandardSheet(Invoice invoice, BusinessSettings settings, bool isEstimate)
        {
            var isA5 = settings.PaperSize == PaperSizeOption.A5;
            var isA3 = settings.PaperSize == PaperSizeOption.A3;
            var baseFont = isA5 ? 8.3 : (isA3 ? 11.5 : 9.5);

            var outerBorder = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(1.0),
                Padding = new Thickness(isA5 ? 6 : 10)
            };

            var root = new StackPanel();
            root.Children.Add(BuildCleanHeader(settings, invoice, baseFont, isA5, isEstimate));
            root.Children.Add(BuildCleanCustomerVehicleGrid(invoice, settings, baseFont, isEstimate));
            root.Children.Add(BuildMidItemsTable(invoice, baseFont, isA5, isEstimate));
            root.Children.Add(BuildBottomSummaryAndFooter(invoice, settings, baseFont, isEstimate));

            outerBorder.Child = root;
            return outerBorder;
        }

        // Clean structured top section (Business Name, Contacts, GSTIN/State if GST, and 3-row boxed Customer/Vehicle grid)
        private static UIElement BuildCleanHeader(BusinessSettings settings, Invoice invoice, double fontSize, bool isA5, bool isEstimate)
        {
            var container = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
            var smallFont = fontSize - 0.8;

            var topGrid = new Grid { Margin = new Thickness(0, 0, 0, 2) };
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var leftStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };
            if (!string.IsNullOrWhiteSpace(settings.LeftContactName))
                leftStack.Children.Add(new TextBlock { Text = settings.LeftContactName, FontSize = smallFont, FontWeight = FontWeights.SemiBold });
            if (!string.IsNullOrWhiteSpace(settings.LeftContactPhone))
                leftStack.Children.Add(new TextBlock { Text = settings.LeftContactPhone, FontSize = smallFont });
            Grid.SetColumn(leftStack, 0);
            topGrid.Children.Add(leftStack);

            var centerStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            if (!string.IsNullOrWhiteSpace(settings.InvocationText))
                centerStack.Children.Add(new TextBlock { Text = settings.InvocationText, FontSize = smallFont, HorizontalAlignment = HorizontalAlignment.Center });

            var docTitle = isEstimate
                ? (string.IsNullOrWhiteSpace(settings.DocumentTitle) ? "Estimate" : settings.DocumentTitle)
                : "TAX INVOICE";
            centerStack.Children.Add(new TextBlock
            {
                Text = docTitle,
                FontSize = isA5 ? 10.5 : 12.5,
                FontWeight = FontWeights.Bold,
                TextDecorations = TextDecorations.Underline,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            Grid.SetColumn(centerStack, 1);
            topGrid.Children.Add(centerStack);

            var rightStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
            if (!string.IsNullOrWhiteSpace(settings.RightContactName))
                rightStack.Children.Add(new TextBlock { Text = settings.RightContactName, FontSize = smallFont, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right });
            if (!string.IsNullOrWhiteSpace(settings.RightContactPhone))
                rightStack.Children.Add(new TextBlock { Text = settings.RightContactPhone, FontSize = smallFont, HorizontalAlignment = HorizontalAlignment.Right });
            Grid.SetColumn(rightStack, 2);
            topGrid.Children.Add(rightStack);
            container.Children.Add(topGrid);

            if (!string.IsNullOrWhiteSpace(settings.LogoPath) && File.Exists(settings.LogoPath))
            {
                try
                {
                    container.Children.Add(new Image
                    {
                        Source = new BitmapImage(new Uri(settings.LogoPath)),
                        MaxHeight = 38,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(0, 2, 0, 2)
                    });
                }
                catch { }
            }

            container.Children.Add(new TextBlock
            {
                Text = settings.BusinessName,
                FontSize = isA5 ? 19 : 23,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center
            });

            if (!string.IsNullOrWhiteSpace(settings.BusinessTagline))
            {
                container.Children.Add(new TextBlock
                {
                    Text = settings.BusinessTagline,
                    FontSize = smallFont,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap
                });
            }

            if (!string.IsNullOrWhiteSpace(settings.Address))
            {
                container.Children.Add(new TextBlock
                {
                    Text = settings.Address,
                    FontSize = smallFont,
                    FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap
                });
            }

            if (!isEstimate)
            {
                var pos = string.IsNullOrWhiteSpace(invoice.PlaceOfSupply) ? settings.BusinessStateCodeAndName : invoice.PlaceOfSupply;
                container.Children.Add(new TextBlock
                {
                    Text = $"GSTIN: {settings.GSTIN}   |   Place of Supply: {pos}   |   {(invoice.IsInterState ? "IGST" : "CGST + SGST")}",
                    FontSize = smallFont,
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextAlignment = TextAlignment.Center,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            }

            return container;
        }

        private static UIElement BuildCleanCustomerVehicleGrid(Invoice invoice, BusinessSettings settings, double fontSize, bool isEstimate)
        {
            var table = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };

            var r1 = new Grid();
            r1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
            r1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
            AddHeaderInfoCell(r1, 0, isEstimate ? "Bill No. :" : "Invoice No. :", invoice.InvoiceNumber, fontSize, Brushes.DarkRed, new Thickness(0.7));
            AddHeaderInfoCell(r1, 1, "Date :", invoice.InvoiceDate.ToString(settings.DateFormat), fontSize, Brushes.Black, new Thickness(0, 0.7, 0.7, 0.7));
            table.Children.Add(r1);

            var r2 = new Grid();
            r2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.5, GridUnitType.Star) });
            r2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
            AddHeaderInfoCell(r2, 0, "M/s. :", invoice.CustomerNameSnapshot, fontSize, Brushes.Black, new Thickness(0.7, 0, 0.7, 0.7));
            AddHeaderInfoCell(r2, 1, "Mob. :", string.IsNullOrWhiteSpace(invoice.CustomerPhoneSnapshot) ? "-" : invoice.CustomerPhoneSnapshot, fontSize, Brushes.Black, new Thickness(0, 0, 0.7, 0.7));
            table.Children.Add(r2);

            var r3 = new Grid();
            r3.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
            r3.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.75, GridUnitType.Star) });
            r3.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
            AddHeaderInfoCell(r3, 0, "Veh. No. :", string.IsNullOrWhiteSpace(invoice.VehicleNumberSnapshot) ? "-" : invoice.VehicleNumberSnapshot, fontSize, Brushes.Black, new Thickness(0.7, 0, 0.7, 0.7));
            AddHeaderInfoCell(r3, 1, "K. M. :", string.IsNullOrWhiteSpace(invoice.KilometersSnapshot) ? "-" : invoice.KilometersSnapshot, fontSize, Brushes.Black, new Thickness(0, 0, 0.7, 0.7));
            AddHeaderInfoCell(r3, 2, "Veh. Name :", string.IsNullOrWhiteSpace(invoice.VehicleNameSnapshot) ? "-" : invoice.VehicleNameSnapshot, fontSize, Brushes.Black, new Thickness(0, 0, 0.7, 0.7));
            table.Children.Add(r3);

            if (!isEstimate || !string.IsNullOrWhiteSpace(invoice.CustomerAddressSnapshot))
            {
                var r4 = new Grid();
                r4.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.5, GridUnitType.Star) });
                if (!isEstimate)
                    r4.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

                AddHeaderInfoCell(r4, 0, "Address :", string.IsNullOrWhiteSpace(invoice.CustomerAddressSnapshot) ? "-" : invoice.CustomerAddressSnapshot, fontSize - 0.5, Brushes.Black, new Thickness(0.7, 0, 0.7, 0.7));
                if (!isEstimate)
                    AddHeaderInfoCell(r4, 1, "Customer GSTIN :", string.IsNullOrWhiteSpace(invoice.CustomerGstinSnapshot) ? "Unregistered" : invoice.CustomerGstinSnapshot, fontSize - 0.5, Brushes.Black, new Thickness(0, 0, 0.7, 0.7));
                table.Children.Add(r4);
            }

            return table;
        }

        private static void AddHeaderInfoCell(Grid grid, int col, string label, string value, double fontSize, Brush valueBrush, Thickness borderThickness)
        {
            var border = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = borderThickness,
                Padding = new Thickness(5, 3, 5, 3)
            };
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock { Text = label + " ", FontSize = fontSize, FontWeight = FontWeights.Bold, Foreground = Brushes.Black });
            sp.Children.Add(new TextBlock { Text = value ?? string.Empty, FontSize = fontSize, FontWeight = FontWeights.SemiBold, Foreground = valueBrush, TextWrapping = TextWrapping.Wrap });
            border.Child = sp;
            Grid.SetColumn(border, col);
            grid.Children.Add(border);
        }

        // Mid section: crisp Tally-style items table (Sl No. | Description | HSN/SAC (if GST) | Qty | Rate | per | Amount)
        private static UIElement BuildMidItemsTable(Invoice invoice, double fontSize, bool isA5, bool isEstimate)
        {
            var tableBorder = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0.7, 0.7, 0.7, 0.7)
            };

            var grid = new Grid();
            if (!isEstimate)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 24 : 30) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 50 : 64) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 50 : 62) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 52 : 66) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 24 : 30) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 64 : 82) });
            }
            else
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 26 : 32) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 54 : 68) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 56 : 72) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 26 : 32) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 70 : 90) });
            }

            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            if (!isEstimate)
            {
                AddTableHeaderCell(grid, 0, 0, "Sl\nNo.", fontSize, false);
                AddTableHeaderCell(grid, 0, 1, "Description of Goods / Services", fontSize, false);
                AddTableHeaderCell(grid, 0, 2, "HSN/SAC", fontSize, false);
                AddTableHeaderCell(grid, 0, 3, "Quantity", fontSize, false);
                AddTableHeaderCell(grid, 0, 4, "Rate", fontSize, false);
                AddTableHeaderCell(grid, 0, 5, "per", fontSize, false);
                AddTableHeaderCell(grid, 0, 6, "Amount", fontSize, true);
            }
            else
            {
                AddTableHeaderCell(grid, 0, 0, "Sl\nNo.", fontSize, false);
                AddTableHeaderCell(grid, 0, 1, "Particular's / Description", fontSize, false);
                AddTableHeaderCell(grid, 0, 2, "Quantity", fontSize, false);
                AddTableHeaderCell(grid, 0, 3, "Rate", fontSize, false);
                AddTableHeaderCell(grid, 0, 4, "per", fontSize, false);
                AddTableHeaderCell(grid, 0, 5, "Amount", fontSize, true);
            }

            var minRows = isA5 ? 7 : 10;
            var totalRows = Math.Max(minRows, invoice.Items.Count);
            var amtCol = isEstimate ? 5 : 6;

            for (var i = 0; i < totalRows; i++)
            {
                var rowIdx = i + 1;
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(isA5 ? 18 : 21) });
                if (i < invoice.Items.Count)
                {
                    var item = invoice.Items[i];
                    var lineAmt = isEstimate ? item.LineTotal : Math.Max(0m, item.LineTotal - item.TaxAmount);
                    var unitLabel = string.IsNullOrWhiteSpace(item.Unit) ? "P" : item.Unit;

                    if (!isEstimate)
                    {
                        AddTableCell(grid, rowIdx, 0, (i + 1).ToString(), fontSize, TextAlignment.Center, false, false);
                        AddTableCell(grid, rowIdx, 1, item.DescriptionSnapshot, fontSize, TextAlignment.Left, true, false);
                        AddTableCell(grid, rowIdx, 2, string.IsNullOrWhiteSpace(item.HsnSacSnapshot) ? "-" : item.HsnSacSnapshot, fontSize, TextAlignment.Center, false, false);
                        AddTableCell(grid, rowIdx, 3, $"{item.Quantity:0.##} {unitLabel}", fontSize, TextAlignment.Right, true, false);
                        AddTableCell(grid, rowIdx, 4, $"{item.UnitPrice:N2}", fontSize, TextAlignment.Right, false, false);
                        AddTableCell(grid, rowIdx, 5, unitLabel, fontSize, TextAlignment.Center, false, false);
                        AddTableCell(grid, rowIdx, 6, $"{lineAmt:N2}", fontSize, TextAlignment.Right, true, true);
                    }
                    else
                    {
                        AddTableCell(grid, rowIdx, 0, (i + 1).ToString(), fontSize, TextAlignment.Center, false, false);
                        AddTableCell(grid, rowIdx, 1, item.DescriptionSnapshot, fontSize, TextAlignment.Left, true, false);
                        AddTableCell(grid, rowIdx, 2, $"{item.Quantity:0.##} {unitLabel}", fontSize, TextAlignment.Right, true, false);
                        AddTableCell(grid, rowIdx, 3, $"{item.UnitPrice:N2}", fontSize, TextAlignment.Right, false, false);
                        AddTableCell(grid, rowIdx, 4, unitLabel, fontSize, TextAlignment.Center, false, false);
                        AddTableCell(grid, rowIdx, 5, $"{lineAmt:N2}", fontSize, TextAlignment.Right, true, true);
                    }
                }
                else
                {
                    for (var c = 0; c <= amtCol; c++)
                        AddTableCell(grid, rowIdx, c, string.Empty, fontSize, TextAlignment.Left, false, c == amtCol);
                }
            }

            tableBorder.Child = grid;
            return tableBorder;
        }

        // Bottom section: Subtotal, Discount, Paid Service, CGST/SGST (or IGST), Grand Total, Amount in Words, Terms/Declaration, Signatory
        private static UIElement BuildBottomSummaryAndFooter(Invoice invoice, BusinessSettings settings, double fontSize, bool isEstimate)
        {
            var container = new StackPanel();
            var cur = settings.CurrencySymbol;
            var taxableSubtotal = Math.Max(0m, invoice.Subtotal - invoice.DiscountTotal);

            // Boxed Bottom Summary Strip (Left: Amount in Words + Notes, Right: Subtotal / Tax / Grand Total)
            var summaryBox = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0.7, 0, 0.7, 0.7)
            };

            var splitGrid = new Grid();
            splitGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });
            splitGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.95, GridUnitType.Star) });

            // Left: Amount in Words & Payment/Notes
            var leftStack = new StackPanel { Margin = new Thickness(6, 5, 6, 5) };
            leftStack.Children.Add(new TextBlock
            {
                Text = isEstimate ? "Amount (in words):" : "Amount Chargeable (in words):",
                FontSize = fontSize - 0.8,
                Foreground = Brushes.DimGray
            });
            leftStack.Children.Add(new TextBlock
            {
                Text = $"INR {NumberToWordsConverter.ToIndianCurrencyWords(invoice.GrandTotal)}",
                FontSize = fontSize - 0.2,
                FontWeight = FontWeights.Bold,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 1, 0, 4)
            });
            if (settings.EnablePaymentTracking && invoice.AmountPaid > 0)
            {
                leftStack.Children.Add(new TextBlock
                {
                    Text = $"Paid ({invoice.PaymentMode}): {cur}{invoice.AmountPaid:N2}   |   Balance Due: {cur}{invoice.BalanceDue:N2}",
                    FontSize = fontSize - 0.5,
                    FontWeight = FontWeights.SemiBold
                });
            }
            if (!string.IsNullOrWhiteSpace(invoice.Notes))
            {
                leftStack.Children.Add(new TextBlock
                {
                    Text = $"Note: {invoice.Notes}",
                    FontSize = fontSize - 0.5,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            }
            Grid.SetColumn(leftStack, 0);
            splitGrid.Children.Add(leftStack);

            // Right: Subtotal, Discount, Paid Service, CGST/SGST or IGST, Grand Total
            var rightBorder = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0.7, 0, 0, 0),
                Padding = new Thickness(6, 4, 6, 4)
            };
            var totalsStack = new StackPanel();

            AddSummaryRow(totalsStack, "Subtotal:", $"{cur}{invoice.Subtotal:N2}", fontSize, false);
            if (invoice.DiscountTotal > 0)
                AddSummaryRow(totalsStack, "Less: Discount:", $"-{cur}{invoice.DiscountTotal:N2}", fontSize, false);
            if (invoice.PaidServiceAmount > 0)
                AddSummaryRow(totalsStack, isEstimate ? "Paid Service:" : $"Paid Service (SAC {settings.DefaultServiceSacCode}):", $"{cur}{invoice.PaidServiceAmount:N2}", fontSize, false);

            if (!isEstimate)
            {
                if (invoice.IsInterState)
                {
                    AddSummaryRow(totalsStack, "IGST Total:", $"{cur}{invoice.TaxTotal:N2}", fontSize, false);
                }
                else
                {
                    var cgst = Math.Round(invoice.TaxTotal / 2m, 2, MidpointRounding.AwayFromZero);
                    var sgst = invoice.TaxTotal - cgst;
                    AddSummaryRow(totalsStack, "CGST:", $"{cur}{cgst:N2}", fontSize, false);
                    AddSummaryRow(totalsStack, "SGST:", $"{cur}{sgst:N2}", fontSize, false);
                }
            }

            var grandBorder = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0, 0.7, 0, 0),
                Margin = new Thickness(0, 3, 0, 0),
                Padding = new Thickness(0, 3, 0, 0)
            };
            var grandRow = new Grid();
            grandRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grandRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grandRow.Children.Add(new TextBlock { Text = "Grand Total:", FontSize = fontSize + 1.0, FontWeight = FontWeights.Bold });
            var grandVal = new TextBlock { Text = $"{cur}{invoice.GrandTotal:N2}", FontSize = fontSize + 1.2, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Right };
            Grid.SetColumn(grandVal, 1);
            grandRow.Children.Add(grandVal);
            grandBorder.Child = grandRow;
            totalsStack.Children.Add(grandBorder);

            rightBorder.Child = totalsStack;
            Grid.SetColumn(rightBorder, 1);
            splitGrid.Children.Add(rightBorder);

            summaryBox.Child = splitGrid;
            container.Children.Add(summaryBox);

            // Terms / Declaration + Signatory row
            var footerGrid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.65, GridUnitType.Star) });
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

            var termsStack = new StackPanel();
            if (!isEstimate)
            {
                termsStack.Children.Add(new TextBlock
                {
                    Text = "Declaration: We declare that this invoice shows the actual price of the goods/services described and that all particulars are true and correct.",
                    FontSize = fontSize - 1.2,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 2)
                });
            }
            termsStack.Children.Add(new TextBlock
            {
                Text = settings.TermsAndConditions,
                FontSize = fontSize - 1.2,
                TextWrapping = TextWrapping.Wrap
            });
            Grid.SetColumn(termsStack, 0);
            footerGrid.Children.Add(termsStack);

            var signStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
            signStack.Children.Add(new TextBlock { Text = $"For : {settings.BusinessName}", FontSize = fontSize + 0.5, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Right });
            signStack.Children.Add(new TextBlock { Text = "Authorised Signatory", FontSize = fontSize - 1.0, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) });
            Grid.SetColumn(signStack, 1);
            footerGrid.Children.Add(signStack);

            container.Children.Add(footerGrid);
            return container;
        }

        private static void AddSummaryRow(StackPanel stack, string label, string value, double fontSize, bool bold)
        {
            var g = new Grid { Margin = new Thickness(0, 1, 0, 1) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var lbl = new TextBlock { Text = label, FontSize = fontSize - 0.2, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal };
            var val = new TextBlock { Text = value, FontSize = fontSize - 0.2, FontWeight = bold ? FontWeights.Bold : FontWeights.SemiBold, TextAlignment = TextAlignment.Right };
            Grid.SetColumn(val, 1);
            g.Children.Add(lbl);
            g.Children.Add(val);
            stack.Children.Add(g);
        }

        private static void AddTableHeaderCell(Grid grid, int row, int col, string text, double fontSize, bool isLast)
        {
            var border = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0, 0, isLast ? 0 : 0.7, 0.7),
                Background = new SolidColorBrush(Color.FromRgb(243, 244, 246)),
                Padding = new Thickness(4, 3, 4, 3),
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = fontSize - 0.3,
                    FontWeight = FontWeights.Bold,
                    TextAlignment = TextAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetRow(border, row);
            Grid.SetColumn(border, col);
            grid.Children.Add(border);
        }

        private static void AddTableCell(Grid grid, int row, int col, string text, double fontSize, TextAlignment align, bool bold, bool isLast)
        {
            var border = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0, 0, isLast ? 0 : 0.7, 0.5),
                Padding = new Thickness(4, 2, 4, 2),
                Child = new TextBlock
                {
                    Text = text ?? string.Empty,
                    FontSize = fontSize - 0.2,
                    FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                    TextAlignment = align,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextWrapping = TextWrapping.Wrap
                }
            };
            Grid.SetRow(border, row);
            Grid.SetColumn(border, col);
            grid.Children.Add(border);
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

            if (invoice.PaidServiceAmount > 0)
                stack.Children.Add(new TextBlock { Text = $"Paid Service: {settings.CurrencySymbol}{invoice.PaidServiceAmount:N2}", FontSize = 8 });
            if (!isEstimate)
                stack.Children.Add(new TextBlock { Text = $"Tax: {settings.CurrencySymbol}{invoice.TaxTotal:N2}", FontSize = 8 });
            stack.Children.Add(new TextBlock { Text = $"Total: {settings.CurrencySymbol}{invoice.GrandTotal:N2}", FontSize = 10, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 2, 0, 0) });
            return stack;
        }
    }
}
