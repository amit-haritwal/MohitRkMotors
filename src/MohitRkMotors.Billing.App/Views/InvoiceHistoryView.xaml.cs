using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using MohitRkMotors.Billing.App.Printing;
using MohitRkMotors.Billing.App.Services;
using MohitRkMotors.Billing.Core.Models;

namespace MohitRkMotors.Billing.App.Views
{
    public partial class InvoiceHistoryView : UserControl
    {
        private readonly AppContextService _ctx;
        private readonly MainWindow _shell;
        private int _page = 1;
        private const int PageSize = 50;
        private int _totalCount;

        public InvoiceHistoryView(AppContextService ctx, MainWindow shell)
        {
            _ctx = ctx;
            _shell = shell;
            InitializeComponent();
            LoadPage();
        }

        private void LoadPage()
        {
            var tag = (PaymentFilterCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "All";
            Enum.TryParse<PaymentStatusFilter>(tag, out var payFilter);

            var result = _ctx.InvoiceRepo.GetHistory(FromDatePicker.SelectedDate, ToDatePicker.SelectedDate, _page, PageSize, payFilter);
            HistoryGrid.ItemsSource = result.Items;
            _totalCount = result.TotalCount;

            var totalPages = Math.Max(1, (int)Math.Ceiling(_totalCount / (double)PageSize));
            PageSummaryText.Text = $"Showing page {_page} of {totalPages} ({_totalCount} total invoices)";
            PrevBtn.IsEnabled = _page > 1;
            NextBtn.IsEnabled = _page < totalPages;
        }

        private void Filter_Click(object sender, RoutedEventArgs e)
        {
            _page = 1;
            LoadPage();
        }

        private void ClearFilter_Click(object sender, RoutedEventArgs e)
        {
            FromDatePicker.SelectedDate = null;
            ToDatePicker.SelectedDate = null;
            PaymentFilterCombo.SelectedIndex = 0;
            _page = 1;
            LoadPage();
        }

        private void PrevPage_Click(object sender, RoutedEventArgs e)
        {
            if (_page > 1) { _page--; LoadPage(); }
        }

        private void NextPage_Click(object sender, RoutedEventArgs e)
        {
            _page++;
            LoadPage();
        }

        private void HistoryGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e) => OpenSelected();
        private void OpenSelected_Click(object sender, RoutedEventArgs e) => OpenSelected();

        private void OpenSelected()
        {
            if (!(HistoryGrid.SelectedItem is Invoice row))
            {
                MessageBox.Show("Please select an invoice row first.", "Select Invoice", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var fullInvoice = _ctx.InvoiceRepo.GetById(row.InvoiceId);
            if (fullInvoice == null) return;

            var detail = new InvoiceDetailWindow(fullInvoice, _ctx) { Owner = _shell };
            detail.ShowDialog();
            LoadPage();
        }

        private void ExportSelected_Click(object sender, RoutedEventArgs e)
        {
            if (!(HistoryGrid.SelectedItem is Invoice row))
            {
                MessageBox.Show("Please select an invoice row first.", "Select Invoice", MessageBoxButton.OK, MessageBoxImage.Information);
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
