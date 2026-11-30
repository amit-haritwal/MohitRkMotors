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

            var margin = isThermal ? 12.0 : (settings.PaperSize == PaperSizeOption.A5 ? 20.0 : 30.0);
            var contentWidth = pageSize.Width - (margin * 2);

            var fixedPage = new FixedPage
            {
                Width = pageSize.Width,
                Height = pageSize.Height,
                Background = Brushes.White
            };

            var outerBorder = new Border
            {
                Width = contentWidth,
                Margin = new Thickness(margin),
                BorderBrush = Brushes.Black,
                BorderThickness = isThermal ? new Thickness(0) : new Thickness(1),
                Padding = isThermal ? new Thickness(0) : new Thickness(8)
            };

            var root = new StackPanel();

            root.Children.Add(BuildHeader(settings, invoice, isThermal, isEstimate));
            root.Children.Add(BuildBillAndCustomerHeader(invoice, settings, isThermal, isEstimate));
            root.Children.Add(BuildItemsAndSummaryTable(invoice, settings, isThermal, isEstimate));
            root.Children.Add(BuildFooter(invoice, settings, isThermal, isEstimate));

            outerBorder.Child = root;
            fixedPage.Children.Add(outerBorder);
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

        private static UIElement BuildHeader(BusinessSettings settings, Invoice invoice, bool isThermal, bool isEstimate)
        {
            var container = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
            var isA5 = settings.PaperSize == PaperSizeOption.A5;
            var smallFont = isThermal ? 7.5 : (isA5 ? 8.5 : 9.5);

            // Top row: Left Contact | Invocation + Title | Right Contact
            if (!isThermal)
            {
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
                    FontSize = isA5 ? 10.5 : 12,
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
            }
            else
            {
                container.Children.Add(new TextBlock
                {
                    Text = isEstimate ? "ESTIMATE" : "TAX INVOICE",
                    FontSize = 10,
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center
                });
            }

            if (!string.IsNullOrWhiteSpace(settings.LogoPath) && File.Exists(settings.LogoPath))
            {
                try
                {
                    container.Children.Add(new Image
                    {
                        Source = new BitmapImage(new Uri(settings.LogoPath)),
                        MaxHeight = isThermal ? 32 : 42,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(0, 2, 0, 2)
                    });
                }
                catch { }
            }

            container.Children.Add(new TextBlock
            {
                Text = settings.BusinessName,
                FontSize = isThermal ? 14 : (isA5 ? 20 : 24),
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = Brushes.Black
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
                    Text = $"GSTIN: {settings.GSTIN}   |   Place of Supply: {pos}   |   Reverse Charge: No",
                    FontSize = smallFont,
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            }

            return container;
        }

        private static UIElement BuildBillAndCustomerHeader(Invoice invoice, BusinessSettings settings, bool isThermal, bool isEstimate)
        {
            var isA5 = settings.PaperSize == PaperSizeOption.A5;
            var fontSize = isThermal ? 8.0 : (isA5 ? 8.8 : 9.8);

            if (isThermal)
            {
                var stack = new StackPanel { Margin = new Thickness(0, 2, 0, 6) };
                stack.Children.Add(new TextBlock { Text = $"{(isEstimate ? "Bill No." : "Inv No.")}: {invoice.InvoiceNumber}   Date: {invoice.InvoiceDate.ToString(settings.DateFormat)}", FontSize = fontSize, FontWeight = FontWeights.Bold });
                stack.Children.Add(new TextBlock { Text = $"M/s.: {invoice.CustomerNameSnapshot}   Mob.: {invoice.CustomerPhoneSnapshot}", FontSize = fontSize });
                stack.Children.Add(new TextBlock { Text = $"Veh.: {invoice.VehicleNumberSnapshot}  KM: {invoice.KilometersSnapshot}  {invoice.VehicleNameSnapshot}", FontSize = fontSize });
                return stack;
            }

            // Structured row-and-column boxed table so missing/unregistered fields keep crisp alignment
            var table = new StackPanel { Margin = new Thickness(0, 2, 0, 6) };

            // Row 1: Bill No. | Date
            var r1 = new Grid();
            r1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
            r1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
            AddHeaderInfoCell(r1, 0, isEstimate ? "Bill No. :" : "Invoice No. :", invoice.InvoiceNumber, fontSize, Brushes.DarkRed, new Thickness(0.6, 0.6, 0.6, 0.6));
            AddHeaderInfoCell(r1, 1, "Date :", invoice.InvoiceDate.ToString(settings.DateFormat), fontSize, Brushes.Black, new Thickness(0, 0.6, 0.6, 0.6));
            table.Children.Add(r1);

            // Row 2: M/s. | Mob.
            var r2 = new Grid();
            r2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star) });
            r2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
            AddHeaderInfoCell(r2, 0, "M/s. :", invoice.CustomerNameSnapshot, fontSize, Brushes.Black, new Thickness(0.6, 0, 0.6, 0.6));
            AddHeaderInfoCell(r2, 1, "Mob. :", invoice.CustomerPhoneSnapshot, fontSize, Brushes.Black, new Thickness(0, 0, 0.6, 0.6));
            table.Children.Add(r2);

            // Row 3: Veh. No. | K. M. | Veh. Name
            var r3 = new Grid();
            r3.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
            r3.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.75, GridUnitType.Star) });
            r3.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
            AddHeaderInfoCell(r3, 0, "Veh. No. :", string.IsNullOrWhiteSpace(invoice.VehicleNumberSnapshot) ? "-" : invoice.VehicleNumberSnapshot, fontSize, Brushes.Black, new Thickness(0.6, 0, 0.6, 0.6));
            AddHeaderInfoCell(r3, 1, "K. M. :", string.IsNullOrWhiteSpace(invoice.KilometersSnapshot) ? "-" : invoice.KilometersSnapshot, fontSize, Brushes.Black, new Thickness(0, 0, 0.6, 0.6));
            AddHeaderInfoCell(r3, 2, "Veh. Name :", string.IsNullOrWhiteSpace(invoice.VehicleNameSnapshot) ? "-" : invoice.VehicleNameSnapshot, fontSize, Brushes.Black, new Thickness(0, 0, 0.6, 0.6));
            table.Children.Add(r3);

            if (!isEstimate || !string.IsNullOrWhiteSpace(invoice.CustomerAddressSnapshot))
            {
                var r4 = new Grid();
                r4.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star) });
                if (!isEstimate)
                    r4.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

                AddHeaderInfoCell(r4, 0, "Address :", invoice.CustomerAddressSnapshot, fontSize - 0.5, Brushes.Black, new Thickness(0.6, 0, 0.6, 0.6));
                if (!isEstimate)
                    AddHeaderInfoCell(r4, 1, "Customer GSTIN :", invoice.CustomerGstinSnapshot, fontSize - 0.5, Brushes.Black, new Thickness(0, 0, 0.6, 0.6));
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

        private static UIElement BuildItemsAndSummaryTable(Invoice invoice, BusinessSettings settings, bool isThermal, bool isEstimate)
        {
            var isA5 = settings.PaperSize == PaperSizeOption.A5;
            var fontSize = isThermal ? 7.8 : (isA5 ? 8.8 : 9.8);
            var grid = new Grid { Margin = new Thickness(0, 2, 0, 6) };

            if (isEstimate)
            {
                // Exact Estimate layout: S.No. | Particular's | Qty. | Rate | Rs. | P.
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 30 : 38) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 38 : 48) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 54 : 68) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 60 : 75) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isA5 ? 24 : 30) });

                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                AddBoxHeader(grid, 0, 0, "S.\nNo.", fontSize, TextAlignment.Center);
                AddBoxHeader(grid, 0, 1, "Particular's", fontSize, TextAlignment.Center);
                AddBoxHeader(grid, 0, 2, "Qty.", fontSize, TextAlignment.Center);
                AddBoxHeader(grid, 0, 3, "Rate", fontSize, TextAlignment.Center);
                AddBoxHeader(grid, 0, 4, "Rs.", fontSize, TextAlignment.Center);
                AddBoxHeader(grid, 0, 5, "P.", fontSize, TextAlignment.Center);

                var minRows = isThermal ? invoice.Items.Count : (isA5 ? 11 : 14);
                var totalDataRows = Math.Max(minRows, invoice.Items.Count);
                for (var i = 0; i < totalDataRows; i++)
                {
                    var rowIdx = i + 1;
                    grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(isA5 ? 19 : 22) });
                    if (i < invoice.Items.Count)
                    {
                        var item = invoice.Items[i];
                        var wholeRs = (long)Math.Floor(item.LineTotal);
                        var paise = (int)Math.Round((item.LineTotal - wholeRs) * 100m, 0);
                        AddBoxCell(grid, rowIdx, 0, (i + 1).ToString(), fontSize, TextAlignment.Center);
                        AddBoxCell(grid, rowIdx, 1, item.DescriptionSnapshot, fontSize, TextAlignment.Left);
                        AddBoxCell(grid, rowIdx, 2, $"{item.Quantity:0.##}", fontSize, TextAlignment.Right);
                        AddBoxCell(grid, rowIdx, 3, $"{item.UnitPrice:0.00}", fontSize, TextAlignment.Right);
                        AddBoxCell(grid, rowIdx, 4, wholeRs.ToString(), fontSize, TextAlignment.Right);
                        AddBoxCell(grid, rowIdx, 5, $"{paise:00}", fontSize, TextAlignment.Center);
                    }
                    else
                    {
                        for (var c = 0; c < 6; c++)
                            AddBoxCell(grid, rowIdx, c, string.Empty, fontSize, TextAlignment.Left);
                    }
                }

                // Bottom summary rows matching Total / Paid Service / G.Total
                var itemsSubTotal = invoice.Items.Sum(x => x.LineTotal);
                AddEstimateSummaryRow(grid, totalDataRows + 1, "Total", itemsSubTotal, fontSize, false);
                AddEstimateSummaryRow(grid, totalDataRows + 2, "Paid Service", invoice.PaidServiceAmount, fontSize, false);
                AddEstimateSummaryRow(grid, totalDataRows + 3, "G.Total", invoice.GrandTotal, fontSize + 0.5, true);
            }
            else
            {
                // GST Tax Invoice layout (Rule 46 fields: HSN/SAC, Qty, Rate, Disc, GST%, Total + CGST/SGST or IGST split)
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });

                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                AddBoxHeader(grid, 0, 0, "#", fontSize, TextAlignment.Center);
                AddBoxHeader(grid, 0, 1, "Particular's / Description", fontSize, TextAlignment.Left);
                AddBoxHeader(grid, 0, 2, "HSN/SAC", fontSize, TextAlignment.Center);
                AddBoxHeader(grid, 0, 3, "Qty", fontSize, TextAlignment.Right);
                AddBoxHeader(grid, 0, 4, "Rate", fontSize, TextAlignment.Right);
                AddBoxHeader(grid, 0, 5, "Disc", fontSize, TextAlignment.Right);
                AddBoxHeader(grid, 0, 6, "GST%", fontSize, TextAlignment.Right);
                AddBoxHeader(grid, 0, 7, "Total", fontSize, TextAlignment.Right);

                for (var i = 0; i < invoice.Items.Count; i++)
                {
                    var rowIdx = i + 1;
                    var item = invoice.Items[i];
                    grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    AddBoxCell(grid, rowIdx, 0, (i + 1).ToString(), fontSize, TextAlignment.Center);
                    AddBoxCell(grid, rowIdx, 1, item.DescriptionSnapshot, fontSize, TextAlignment.Left);
                    AddBoxCell(grid, rowIdx, 2, string.IsNullOrWhiteSpace(item.HsnSacSnapshot) ? "-" : item.HsnSacSnapshot, fontSize, TextAlignment.Center);
                    AddBoxCell(grid, rowIdx, 3, $"{item.Quantity:0.##}", fontSize, TextAlignment.Right);
                    AddBoxCell(grid, rowIdx, 4, $"{item.UnitPrice:0.00}", fontSize, TextAlignment.Right);
                    AddBoxCell(grid, rowIdx, 5, item.DiscountAmount > 0 ? $"{item.DiscountAmount:0.00}" : "-", fontSize, TextAlignment.Right);
                    AddBoxCell(grid, rowIdx, 6, $"{item.TaxRate:0.#}%", fontSize, TextAlignment.Right);
                    AddBoxCell(grid, rowIdx, 7, $"{item.LineTotal:0.00}", fontSize, TextAlignment.Right);
                }

                var summaryStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
                AddSimpleTotalRow(summaryStack, "Taxable / Subtotal:", $"{settings.CurrencySymbol}{invoice.Subtotal:0.00}", fontSize, false);
                if (invoice.DiscountTotal > 0)
                    AddSimpleTotalRow(summaryStack, "Discount:", $"-{settings.CurrencySymbol}{invoice.DiscountTotal:0.00}", fontSize, false);

                if (invoice.IsInterState)
                {
                    AddSimpleTotalRow(summaryStack, "IGST Total:", $"{settings.CurrencySymbol}{invoice.TaxTotal:0.00}", fontSize, false);
                }
                else
                {
                    var cgst = Math.Round(invoice.TaxTotal / 2m, 2, MidpointRounding.AwayFromZero);
                    var sgst = invoice.TaxTotal - cgst;
                    AddSimpleTotalRow(summaryStack, "CGST:", $"{settings.CurrencySymbol}{cgst:0.00}", fontSize, false);
                    AddSimpleTotalRow(summaryStack, "SGST:", $"{settings.CurrencySymbol}{sgst:0.00}", fontSize, false);
                }

                if (invoice.PaidServiceAmount > 0)
                    AddSimpleTotalRow(summaryStack, $"Paid Service (SAC {settings.DefaultServiceSacCode}):", $"{settings.CurrencySymbol}{invoice.PaidServiceAmount:0.00}", fontSize, false);
                AddSimpleTotalRow(summaryStack, "Grand Total:", $"{settings.CurrencySymbol}{invoice.GrandTotal:0.00}", fontSize + 1.5, true);

                var wrapper = new StackPanel();
                wrapper.Children.Add(grid);
                wrapper.Children.Add(summaryStack);

                if (!isThermal && invoice.Items.Count > 0)
                {
                    wrapper.Children.Add(BuildHsnTaxSummaryTable(invoice, settings, Math.Max(7.0, fontSize - 1.0)));
                }
                return wrapper;
            }

            return grid;
        }

        private static UIElement BuildHsnTaxSummaryTable(Invoice invoice, BusinessSettings settings, double fontSize)
        {
            var groups = invoice.Items
                .GroupBy(i => new
                {
                    Hsn = string.IsNullOrWhiteSpace(i.HsnSacSnapshot) ? "-" : i.HsnSacSnapshot.Trim(),
                    Rate = i.TaxRate
                })
                .Select(g =>
                {
                    var tax = g.Sum(x => x.TaxAmount);
                    var taxable = g.Sum(x => Math.Max(0m, x.LineTotal - x.TaxAmount));
                    return new
                    {
                        g.Key.Hsn,
                        g.Key.Rate,
                        Taxable = taxable,
                        Tax = tax
                    };
                })
                .OrderBy(x => x.Hsn)
                .ThenBy(x => x.Rate)
                .ToList();

            var container = new StackPanel { Margin = new Thickness(0, 6, 0, 2) };
            container.Children.Add(new TextBlock
            {
                Text = "HSN / SAC Tax Breakup Summary",
                FontSize = fontSize,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 2)
            });

            var hsnGrid = new Grid();
            if (invoice.IsInterState)
            {
                hsnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
                hsnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
                hsnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.8, GridUnitType.Star) });
                hsnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
                hsnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });

                hsnGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                AddBoxHeader(hsnGrid, 0, 0, "HSN/SAC", fontSize, TextAlignment.Center);
                AddBoxHeader(hsnGrid, 0, 1, "Taxable Val", fontSize, TextAlignment.Right);
                AddBoxHeader(hsnGrid, 0, 2, "IGST%", fontSize, TextAlignment.Right);
                AddBoxHeader(hsnGrid, 0, 3, "IGST Amt", fontSize, TextAlignment.Right);
                AddBoxHeader(hsnGrid, 0, 4, "Total Tax", fontSize, TextAlignment.Right);

                for (var i = 0; i < groups.Count; i++)
                {
                    var g = groups[i];
                    hsnGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    AddBoxCell(hsnGrid, i + 1, 0, g.Hsn, fontSize, TextAlignment.Center);
                    AddBoxCell(hsnGrid, i + 1, 1, $"{g.Taxable:0.00}", fontSize, TextAlignment.Right);
                    AddBoxCell(hsnGrid, i + 1, 2, $"{g.Rate:0.#}%", fontSize, TextAlignment.Right);
                    AddBoxCell(hsnGrid, i + 1, 3, $"{g.Tax:0.00}", fontSize, TextAlignment.Right);
                    AddBoxCell(hsnGrid, i + 1, 4, $"{g.Tax:0.00}", fontSize, TextAlignment.Right);
                }
            }
            else
            {
                hsnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
                hsnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
                hsnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.7, GridUnitType.Star) });
                hsnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.95, GridUnitType.Star) });
                hsnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.7, GridUnitType.Star) });
                hsnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.95, GridUnitType.Star) });
                hsnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

                hsnGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                AddBoxHeader(hsnGrid, 0, 0, "HSN/SAC", fontSize, TextAlignment.Center);
                AddBoxHeader(hsnGrid, 0, 1, "Taxable Val", fontSize, TextAlignment.Right);
                AddBoxHeader(hsnGrid, 0, 2, "CGST%", fontSize, TextAlignment.Right);
                AddBoxHeader(hsnGrid, 0, 3, "CGST Amt", fontSize, TextAlignment.Right);
                AddBoxHeader(hsnGrid, 0, 4, "SGST%", fontSize, TextAlignment.Right);
                AddBoxHeader(hsnGrid, 0, 5, "SGST Amt", fontSize, TextAlignment.Right);
                AddBoxHeader(hsnGrid, 0, 6, "Total Tax", fontSize, TextAlignment.Right);

                for (var i = 0; i < groups.Count; i++)
                {
                    var g = groups[i];
                    var halfRate = g.Rate / 2m;
                    var cgst = Math.Round(g.Tax / 2m, 2, MidpointRounding.AwayFromZero);
                    var sgst = g.Tax - cgst;
                    hsnGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    AddBoxCell(hsnGrid, i + 1, 0, g.Hsn, fontSize, TextAlignment.Center);
                    AddBoxCell(hsnGrid, i + 1, 1, $"{g.Taxable:0.00}", fontSize, TextAlignment.Right);
                    AddBoxCell(hsnGrid, i + 1, 2, $"{halfRate:0.##}%", fontSize, TextAlignment.Right);
                    AddBoxCell(hsnGrid, i + 1, 3, $"{cgst:0.00}", fontSize, TextAlignment.Right);
                    AddBoxCell(hsnGrid, i + 1, 4, $"{halfRate:0.##}%", fontSize, TextAlignment.Right);
                    AddBoxCell(hsnGrid, i + 1, 5, $"{sgst:0.00}", fontSize, TextAlignment.Right);
                    AddBoxCell(hsnGrid, i + 1, 6, $"{g.Tax:0.00}", fontSize, TextAlignment.Right);
                }
            }

            container.Children.Add(hsnGrid);
            return container;
        }

        private static UIElement BuildFooter(Invoice invoice, BusinessSettings settings, bool isThermal, bool isEstimate)
        {
            var isA5 = settings.PaperSize == PaperSizeOption.A5;
            var fontSize = isThermal ? 7.5 : (isA5 ? 7.8 : 9.0);
            var stack = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };

            if (!isEstimate)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = $"Amount in Words: {NumberToWordsConverter.ToIndianCurrencyWords(invoice.GrandTotal)}",
                    FontSize = fontSize,
                    FontStyle = FontStyles.Italic,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 6)
                });
            }

            if (settings.EnablePaymentTracking && invoice.AmountPaid > 0)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = $"Paid ({invoice.PaymentMode}): {settings.CurrencySymbol}{invoice.AmountPaid:0.00}   |   Balance Due: {settings.CurrencySymbol}{invoice.BalanceDue:0.00}",
                    FontSize = fontSize,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, 0, 0, 4)
                });
            }

            if (!string.IsNullOrWhiteSpace(invoice.Notes))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = $"Note: {invoice.Notes}",
                    FontSize = fontSize,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 4)
                });
            }

            var footerGrid = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.8, GridUnitType.Star) });
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

            var termsText = new TextBlock
            {
                Text = settings.TermsAndConditions,
                FontSize = fontSize - 0.5,
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetColumn(termsText, 0);
            footerGrid.Children.Add(termsText);

            var signText = new TextBlock
            {
                Text = $"For : {settings.BusinessName}",
                FontSize = fontSize + 1,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom
            };
            Grid.SetColumn(signText, 1);
            footerGrid.Children.Add(signText);

            stack.Children.Add(footerGrid);
            return stack;
        }

        private static void AddEstimateSummaryRow(Grid grid, int rowIdx, string label, decimal amount, double fontSize, bool bold)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var spacer = new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0.6, 0, 0, 0.6) };
            Grid.SetRow(spacer, rowIdx);
            Grid.SetColumn(spacer, 0);
            Grid.SetColumnSpan(spacer, 3);
            grid.Children.Add(spacer);

            var lblBorder = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0.6, 0, 0.6, 0.6),
                Padding = new Thickness(4, 2, 4, 2)
            };
            lblBorder.Child = new TextBlock
            {
                Text = label,
                FontSize = fontSize,
                FontWeight = bold ? FontWeights.Bold : FontWeights.SemiBold,
                TextAlignment = TextAlignment.Right
            };
            Grid.SetRow(lblBorder, rowIdx);
            Grid.SetColumn(lblBorder, 3);
            grid.Children.Add(lblBorder);

            var wholeRs = (long)Math.Floor(amount);
            var paise = (int)Math.Round((amount - wholeRs) * 100m, 0);

            var rsText = amount == 0m && !bold ? string.Empty : wholeRs.ToString();
            var pText = amount == 0m && !bold ? string.Empty : $"{paise:00}";

            AddBoxCell(grid, rowIdx, 4, rsText, fontSize, TextAlignment.Right, bold);
            AddBoxCell(grid, rowIdx, 5, pText, fontSize, TextAlignment.Center, bold);
        }

        private static void AddBoxHeader(Grid grid, int row, int col, string text, double fontSize, TextAlignment alignment)
        {
            var border = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0.6),
                Background = new SolidColorBrush(Color.FromRgb(243, 244, 246)),
                Padding = new Thickness(3, 2, 3, 2)
            };
            border.Child = new TextBlock
            {
                Text = text,
                FontSize = fontSize,
                FontWeight = FontWeights.Bold,
                TextAlignment = alignment,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(border, row);
            Grid.SetColumn(border, col);
            grid.Children.Add(border);
        }

        private static void AddBoxCell(Grid grid, int row, int col, string text, double fontSize, TextAlignment alignment, bool bold = false)
        {
            var border = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(0.6, 0, 0.6, 0.6),
                Padding = new Thickness(3, 2, 3, 2)
            };
            border.Child = new TextBlock
            {
                Text = text ?? string.Empty,
                FontSize = fontSize,
                FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
                TextAlignment = alignment,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(border, row);
            Grid.SetColumn(border, col);
            grid.Children.Add(border);
        }

        private static void AddSimpleTotalRow(StackPanel stack, string label, string value, double fontSize, bool bold)
        {
            var grid = new Grid { Margin = new Thickness(0, 1, 0, 1) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var lbl = new TextBlock { Text = label, FontSize = fontSize, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, Margin = new Thickness(0, 0, 14, 0) };
            var val = new TextBlock { Text = value, FontSize = fontSize, FontWeight = bold ? FontWeights.Bold : FontWeights.SemiBold, TextAlignment = TextAlignment.Right };
            Grid.SetColumn(lbl, 0);
            Grid.SetColumn(val, 1);
            grid.Children.Add(lbl);
            grid.Children.Add(val);
            stack.Children.Add(grid);
        }
    }
}
