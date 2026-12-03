using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using MiniExcelLibs;
using MohitRkMotors.Billing.App.Printing;
using MohitRkMotors.Billing.App.Services;
using MohitRkMotors.Billing.Core.Models;

namespace MohitRkMotors.Billing.App.Views
{
    public class BillSuggestionItem
    {
        public Invoice Invoice { get; set; }
        public string Display { get; set; }
        public override string ToString() => Display;
    }

    public partial class BillsHistorySearchView : UserControl
    {
        private readonly AppContextService _ctx;
        private readonly MainWindow _shell;
        private readonly bool _isUiReady;
        private int _page = 1;
        private const int PageSize = 50;
        private int _totalCount;

        public BillsHistorySearchView(AppContextService ctx, MainWindow shell, bool focusSearch = false, PaymentStatusFilter initialPaymentFilter = PaymentStatusFilter.All)
        {
            _ctx = ctx;
            _shell = shell;
            InitializeComponent();
            if (initialPaymentFilter != PaymentStatusFilter.All)
            {
                var targetTag = initialPaymentFilter.ToString();
                foreach (ComboBoxItem item in PaymentFilterCombo.Items)
                {
                    if (string.Equals(item.Tag?.ToString(), targetTag, StringComparison.OrdinalIgnoreCase))
                    {
                        PaymentFilterCombo.SelectedItem = item;
                        break;
                    }
                }
            }
            _isUiReady = true;

            LoadBills(showSuggestions: false);
            if (focusSearch)
                Loaded += (s, e) => SearchQueryBox.Focus();
        }

        private void LoadBills(bool showSuggestions)
        {
            if (!_isUiReady) return;

            var query = SearchQueryBox.Text?.Trim() ?? string.Empty;
            SearchPlaceholder.Visibility = string.IsNullOrEmpty(SearchQueryBox.Text) ? Visibility.Visible : Visibility.Collapsed;

            var typeTag = (SearchTypeCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Universal";
            Enum.TryParse<InvoiceSearchType>(typeTag, out var searchType);

            var payTag = (PaymentFilterCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "All";
            Enum.TryParse<PaymentStatusFilter>(payTag, out var payFilter);

            var varTag = (BillVariantFilterCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "All";
            Enum.TryParse<BillTypeFilter>(varTag, out var billVariantFilter);

            var result = _ctx.InvoiceRepo.SearchAndFilter(
                query,
                searchType,
                FromDatePicker.SelectedDate,
                ToDatePicker.SelectedDate,
                payFilter,
                _page,
                PageSize,
                billVariantFilter);

            BillsGrid.ItemsSource = result.Items;
            _totalCount = result.TotalCount;

            var totalPages = Math.Max(1, (int)Math.Ceiling(_totalCount / (double)PageSize));
            PageSummaryText.Text = string.IsNullOrEmpty(query)
                ? $"Showing latest bills — page {_page} of {totalPages} ({_totalCount} total)"
                : $"Found {_totalCount} matching bill(s) for '{query}' — page {_page} of {totalPages}";

            PrevBtn.IsEnabled = _page > 1;
            NextBtn.IsEnabled = _page < totalPages;

            if (showSuggestions && !string.IsNullOrEmpty(query) && result.Items.Count > 0)
            {
                var suggestions = result.Items.Take(8).Select(inv => new BillSuggestionItem
                {
                    Invoice = inv,
                    Display = $"{inv.InvoiceNumber}  |  {inv.CustomerNameSnapshot}  |  {inv.VehicleNumberSnapshot}  |  {inv.CustomerPhoneSnapshot}  |  {_ctx.Settings.CurrencySymbol}{inv.GrandTotal:0.00}"
                }).ToList();

                SuggestionsList.ItemsSource = suggestions;
                SuggestionsPopup.IsOpen = true;
            }
            else
            {
                SuggestionsPopup.IsOpen = false;
            }
        }

        private void SearchQueryBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isUiReady) return;
            _page = 1;
            LoadBills(showSuggestions: true);
        }

        private void SearchQueryBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Down && SuggestionsPopup.IsOpen && SuggestionsList.Items.Count > 0)
            {
                SuggestionsList.SelectedIndex = 0;
                SuggestionsList.Focus();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && SuggestionsPopup.IsOpen)
            {
                SuggestionsPopup.IsOpen = false;
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                SuggestionsPopup.IsOpen = false;
                if (BillsGrid.Items.Count == 1 && BillsGrid.Items[0] is Invoice single)
                {
                    OpenInvoice(single);
                }
                e.Handled = true;
            }
        }

        private void SearchQueryBox_LostFocus(object sender, RoutedEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!SuggestionsList.IsKeyboardFocusWithin && !SearchQueryBox.IsKeyboardFocusWithin)
                    SuggestionsPopup.IsOpen = false;
            }));
        }

        private void SuggestionsList_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (SuggestionsList.SelectedItem is BillSuggestionItem item)
            {
                SuggestionsPopup.IsOpen = false;
                OpenInvoice(item.Invoice);
            }
        }

        private void SuggestionsList_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && SuggestionsList.SelectedItem is BillSuggestionItem item)
            {
                SuggestionsPopup.IsOpen = false;
                OpenInvoice(item.Invoice);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                SuggestionsPopup.IsOpen = false;
                SearchQueryBox.Focus();
                e.Handled = true;
            }
        }

        private void FilterChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isUiReady) return;
            _page = 1;
            LoadBills(showSuggestions: false);
        }

        private void DateFilterChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isUiReady) return;
            _page = 1;
            LoadBills(showSuggestions: false);
        }

        private void ClearFilter_Click(object sender, RoutedEventArgs e)
        {
            SearchQueryBox.Text = string.Empty;
            SearchTypeCombo.SelectedIndex = 0;
            FromDatePicker.SelectedDate = null;
            ToDatePicker.SelectedDate = null;
            PaymentFilterCombo.SelectedIndex = 0;
            BillVariantFilterCombo.SelectedIndex = 0;
            SuggestionsPopup.IsOpen = false;
            _page = 1;
            LoadBills(showSuggestions: false);
        }

        private void PrevPage_Click(object sender, RoutedEventArgs e)
        {
            if (_page > 1) { _page--; LoadBills(showSuggestions: false); }
        }

        private void NextPage_Click(object sender, RoutedEventArgs e)
        {
            _page++;
            LoadBills(showSuggestions: false);
        }

        private void BillsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var count = BillsGrid.SelectedItems.Count;
            SelectionSummaryText.Text = count > 1 ? $"{count} bills selected (Ctrl/Shift+Click)" : string.Empty;
        }

        private void SelectAll_Click(object sender, RoutedEventArgs e)
        {
            if (BillsGrid.SelectedItems.Count == BillsGrid.Items.Count)
                BillsGrid.UnselectAll();
            else
                BillsGrid.SelectAll();
        }

        private List<Invoice> GetSelectedInvoices()
        {
            return BillsGrid.SelectedItems.OfType<Invoice>().ToList();
        }

        private void BillsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e) => OpenSelected();
        private void OpenSelected_Click(object sender, RoutedEventArgs e) => OpenSelected();

        private void OpenSelected()
        {
            var selected = GetSelectedInvoices();
            if (selected.Count == 0)
            {
                MessageBox.Show("Please select one or more bill rows first.", "Select Bill", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (selected.Count == 1)
            {
                OpenInvoice(selected[0]);
                return;
            }

            var confirm = MessageBox.Show(
                $"Print {selected.Count} selected bills to default printer ({(string.IsNullOrWhiteSpace(_ctx.Settings.DefaultPrinter) ? "Windows Default" : _ctx.Settings.DefaultPrinter)})?",
                "Bulk Print Selected Bills",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;

            var printed = 0;
            foreach (var row in selected)
            {
                var full = _ctx.InvoiceRepo.GetById(row.InvoiceId);
                if (full != null && InvoiceDocumentBuilder.PrintInvoice(full, _ctx.Settings, showDialog: false))
                    printed++;
            }
            MessageBox.Show($"Sent {printed} bill(s) to printer.", "Bulk Print Complete", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void OpenInvoice(Invoice row)
        {
            var fullInvoice = _ctx.InvoiceRepo.GetById(row.InvoiceId);
            if (fullInvoice == null) return;
            _shell.NavigateInvoiceDetail(fullInvoice);
        }

        private void BillsHistorySearchView_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.P && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                var selected = GetSelectedInvoices();
                if (selected.Count == 1)
                {
                    e.Handled = true;
                    var full = _ctx.InvoiceRepo.GetById(selected[0].InvoiceId);
                    if (full != null)
                    {
                        try
                        {
                            if (InvoiceDocumentBuilder.PrintInvoice(full, _ctx.Settings, showDialog: false))
                            {
                                _ctx.AuditRepo.Log("PrintInvoice", "Invoice", full.InvoiceNumber, $"Printed from history ({_ctx.Settings.PaperSize})");
                                _shell.SetStatus($"Sent Bill {full.InvoiceNumber} to printer.");
                            }
                        }
                        catch (Exception ex)
                        {
                            MessageBox.Show($"Printing failed: {ex.Message}", "Print Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                        }
                    }
                }
            }
        }

        private void EditSelected_Click(object sender, RoutedEventArgs e)
        {
            var selected = GetSelectedInvoices();
            if (selected.Count != 1)
            {
                MessageBox.Show("Please select exactly one bill to edit.", "Edit Bill", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var fullInvoice = _ctx.InvoiceRepo.GetById(selected[0].InvoiceId);
            if (fullInvoice == null) return;
            if (fullInvoice.Status == InvoiceStatus.Cancelled)
            {
                MessageBox.Show("Cancelled bills cannot be edited. Open the bill and Uncancel it first.", "Cancelled Bill", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            _shell.NavigateEditInvoice(fullInvoice);
        }

        private void ExportSelected_Click(object sender, RoutedEventArgs e)
        {
            var selected = GetSelectedInvoices();
            if (selected.Count == 0)
            {
                MessageBox.Show("Please select one or more bill rows first.", "Select Bill", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var baseDir = Directory.Exists(_ctx.Settings.PermanentPdfFolder)
                ? _ctx.Settings.PermanentPdfFolder
                : _ctx.Paths.DefaultPdfDirectory;

            if (selected.Count == 1)
            {
                var fullInvoice = _ctx.InvoiceRepo.GetById(selected[0].InvoiceId);
                if (fullInvoice == null) return;

                var dlg = new SaveFileDialog
                {
                    Filter = "PDF Document (*.pdf)|*.pdf",
                    FileName = $"{fullInvoice.InvoiceNumber.Replace('/', '-')}.pdf",
                    InitialDirectory = baseDir
                };

                if (dlg.ShowDialog() != true) return;
                InvoicePdfExporter.ExportToPdf(fullInvoice, _ctx.Settings, dlg.FileName);
                MessageBox.Show($"Exported {fullInvoice.InvoiceNumber} to PDF.", "Export Complete", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var batchDir = Path.Combine(baseDir, $"BulkExport_{DateTime.Now:yyyyMMdd_HHmmss}");
            Directory.CreateDirectory(batchDir);
            var exported = 0;
            foreach (var row in selected)
            {
                var full = _ctx.InvoiceRepo.GetById(row.InvoiceId);
                if (full == null) continue;
                var filePath = Path.Combine(batchDir, $"{full.InvoiceNumber.Replace('/', '-')}.pdf");
                InvoicePdfExporter.ExportToPdf(full, _ctx.Settings, filePath);
                exported++;
            }

            MessageBox.Show($"Exported {exported} PDF(s) to:\n{batchDir}", "Bulk PDF Export Complete", MessageBoxButton.OK, MessageBoxImage.Information);
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{batchDir}\"") { UseShellExecute = true }); } catch { }
        }

        private void ExportExcelSelected_Click(object sender, RoutedEventArgs e)
        {
            var selected = GetSelectedInvoices();
            if (selected.Count == 0)
            {
                MessageBox.Show("Please select one or more bill rows first.", "Select Bill", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var dlg = new SaveFileDialog
            {
                Filter = "Excel Workbook (*.xlsx)|*.xlsx",
                FileName = $"SelectedBills_{DateTime.Now:yyyyMMdd_HHmm}.xlsx"
            };
            if (dlg.ShowDialog() != true) return;

            var fullList = selected.Select(r => _ctx.InvoiceRepo.GetById(r.InvoiceId)).Where(x => x != null).ToList();
            var rows = fullList.Select(i => new
            {
                BillNumber = i.InvoiceNumber,
                Variant = i.BillType == BillType.TaxInvoice ? "GST Tax Invoice" : "Kachha / Estimate",
                Status = i.Status.ToString(),
                Date = i.InvoiceDate.ToString("dd-MM-yyyy HH:mm"),
                CustomerName = i.CustomerNameSnapshot,
                CustomerGSTIN = i.CustomerGstinSnapshot,
                PlaceOfSupply = i.PlaceOfSupply,
                SupplyType = i.BillType == BillType.TaxInvoice ? (i.IsInterState ? "Inter-State (IGST)" : "Intra-State (CGST+SGST)") : "-",
                Phone = i.CustomerPhoneSnapshot,
                VehicleNo = i.VehicleNumberSnapshot,
                VehicleName = i.VehicleNameSnapshot,
                TaxableValue = i.Subtotal - i.DiscountTotal,
                CGST = i.BillType == BillType.TaxInvoice && !i.IsInterState ? Math.Round(i.TaxTotal / 2m, 2, MidpointRounding.AwayFromZero) : 0m,
                SGST = i.BillType == BillType.TaxInvoice && !i.IsInterState ? i.TaxTotal - Math.Round(i.TaxTotal / 2m, 2, MidpointRounding.AwayFromZero) : 0m,
                IGST = i.BillType == BillType.TaxInvoice && i.IsInterState ? i.TaxTotal : 0m,
                TotalTax = i.TaxTotal,
                GrandTotal = i.GrandTotal,
                Paid = i.AmountPaid,
                Balance = i.BalanceDue
            }).ToList();

            MiniExcel.SaveAs(dlg.FileName, new Dictionary<string, object> { ["Selected Bills"] = rows }, overwriteFile: true);
            MessageBox.Show($"Exported {fullList.Count} selected bill(s) to Excel.", "Excel Export Complete", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void DeleteSelected_Click(object sender, RoutedEventArgs e)
        {
            var selected = GetSelectedInvoices();
            if (selected.Count == 0)
            {
                MessageBox.Show("Please select one or more bill rows to delete.", "Select Bill", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var confirm = MessageBox.Show(
                $"Permanently DELETE {selected.Count} selected bill(s)?\n\nThis removes the bills, line items, and payment records forever. Stock (if tracked) will be restored.",
                "Confirm Permanent Delete",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;

            var deleted = 0;
            foreach (var row in selected)
            {
                _ctx.InvoiceRepo.DeleteInvoice(row.InvoiceId, _ctx.Settings.EnableStockTracking);
                deleted++;
            }

            LoadBills(showSuggestions: false);
            MessageBox.Show($"Permanently deleted {deleted} bill(s).", "Delete Complete", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
