using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MohitRkMotors.Billing.App.Services;
using MohitRkMotors.Billing.Core.Models;

namespace MohitRkMotors.Billing.App.Views
{
    public partial class SearchInvoiceView : UserControl
    {
        private readonly AppContextService _ctx;
        private readonly MainWindow _shell;

        public SearchInvoiceView(AppContextService ctx, MainWindow shell)
        {
            _ctx = ctx;
            _shell = shell;
            InitializeComponent();
            Loaded += (s, e) => SearchQueryBox.Focus();
        }

        private void SearchQueryBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                RunSearch();
                e.Handled = true;
            }
        }

        private void Search_Click(object sender, RoutedEventArgs e) => RunSearch();

        private void RunSearch()
        {
            var query = SearchQueryBox.Text?.Trim();
            if (string.IsNullOrEmpty(query))
            {
                ResultsGrid.ItemsSource = null;
                ResultSummaryText.Text = "Please enter a search value.";
                return;
            }

            var tag = (SearchTypeCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Universal";
            Enum.TryParse<InvoiceSearchType>(tag, out var searchType);

            var matches = _ctx.InvoiceRepo.Search(query, searchType);
            ResultsGrid.ItemsSource = matches;
            ResultSummaryText.Text = $"Found {matches.Count} matching invoice(s) for '{query}'. Double-click any row to open read-only view.";
        }

        private void ResultsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e) => OpenSelected();
        private void OpenSelected_Click(object sender, RoutedEventArgs e) => OpenSelected();

        private void OpenSelected()
        {
            if (!(ResultsGrid.SelectedItem is Invoice row))
            {
                MessageBox.Show("Select an invoice from the search results first.", "Search", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var fullInvoice = _ctx.InvoiceRepo.GetById(row.InvoiceId);
            if (fullInvoice == null) return;

            var detail = new InvoiceDetailWindow(fullInvoice, _ctx) { Owner = _shell };
            detail.ShowDialog();
        }
    }
}
