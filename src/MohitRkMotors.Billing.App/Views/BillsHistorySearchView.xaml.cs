using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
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

        public BillsHistorySearchView(AppContextService ctx, MainWindow shell, bool focusSearch = false)
        {
            _ctx = ctx;
            _shell = shell;
            InitializeComponent();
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

        private void BillsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e) => OpenSelected();
        private void OpenSelected_Click(object sender, RoutedEventArgs e) => OpenSelected();

        private void OpenSelected()
        {
            if (!(BillsGrid.SelectedItem is Invoice row))
            {
                MessageBox.Show("Please select a bill row first.", "Select Bill", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            OpenInvoice(row);
        }

        private void OpenInvoice(Invoice row)
        {
            var fullInvoice = _ctx.InvoiceRepo.GetById(row.InvoiceId);
            if (fullInvoice == null) return;

            var detail = new InvoiceDetailWindow(fullInvoice, _ctx) { Owner = _shell };
            detail.ShowDialog();
            LoadBills(showSuggestions: false);
        }

        private void ExportSelected_Click(object sender, RoutedEventArgs e)
        {
            if (!(BillsGrid.SelectedItem is Invoice row))
            {
                MessageBox.Show("Please select a bill row first.", "Select Bill", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var fullInvoice = _ctx.InvoiceRepo.GetById(row.InvoiceId);
            if (fullInvoice == null) return;

            var dlg = new SaveFileDialog
            {
                Filter = "PDF Document (*.pdf)|*.pdf",
                FileName = $"{fullInvoice.InvoiceNumber.Replace('/', '-')}.pdf",
                InitialDirectory = Directory.Exists(_ctx.Settings.PermanentPdfFolder)
                    ? _ctx.Settings.PermanentPdfFolder
                    : _ctx.Paths.DefaultPdfDirectory
            };

            if (dlg.ShowDialog() != true) return;
            InvoicePdfExporter.ExportToPdf(fullInvoice, _ctx.Settings, dlg.FileName);
            MessageBox.Show($"Exported {fullInvoice.InvoiceNumber} to PDF.", "Export Complete", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
