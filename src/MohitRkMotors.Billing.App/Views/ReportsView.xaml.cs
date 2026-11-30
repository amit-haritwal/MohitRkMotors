using System;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using MohitRkMotors.Billing.App.Services;
using MohitRkMotors.Billing.Core.Models;

namespace MohitRkMotors.Billing.App.Views
{
    public partial class ReportsView : UserControl
    {
        private readonly AppContextService _ctx;
        private readonly MainWindow _shell;
        private SalesReportData _currentReport;

        public ReportsView(AppContextService ctx, MainWindow shell)
        {
            _ctx = ctx;
            _shell = shell;
            InitializeComponent();
            FromDatePicker.SelectedDate = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            ToDatePicker.SelectedDate = DateTime.Today;
            LoadReport();
        }

        private void LoadReport()
        {
            var from = FromDatePicker.SelectedDate ?? DateTime.Today.AddMonths(-1);
            var to = ToDatePicker.SelectedDate ?? DateTime.Today;
            _currentReport = _ctx.ReportService.GenerateSalesReport(from, to);

            var cur = _ctx.Settings.CurrencySymbol;
            TotalBillsText.Text = $"{_currentReport.TotalBills} (Canc: {_currentReport.CancelledCount})";
            EstimateTotalText.Text = $"{cur}{_currentReport.EstimateTotal:0.00}";
            GstTotalText.Text = $"{cur}{_currentReport.TaxInvoiceTotal:0.00}";
            TaxTotalText.Text = $"{cur}{_currentReport.TaxTotal:0.00}";
            GrandTotalText.Text = $"{cur}{_currentReport.GrandTotal:0.00}";

            BillsGrid.ItemsSource = _currentReport.Invoices;
            TaxGrid.ItemsSource = _currentReport.TaxBreakdown;
            ItemsSalesGrid.ItemsSource = _currentReport.ItemBreakdown;
        }

        private void Generate_Click(object sender, RoutedEventArgs e) => LoadReport();

        private void ExportExcel_Click(object sender, RoutedEventArgs e)
        {
            if (_currentReport == null) return;
            var dlg = new SaveFileDialog
            {
                Filter = "Excel Workbook (*.xlsx)|*.xlsx",
                FileName = $"SalesReport-{_currentReport.FromDate:yyyyMMdd}-{_currentReport.ToDate:yyyyMMdd}.xlsx"
            };
            if (dlg.ShowDialog() != true) return;

            _ctx.ReportService.ExportSalesReportToExcel(_currentReport, dlg.FileName);
            _shell.SetStatus("Exported sales report to Excel");
            MessageBox.Show($"Excel report saved to:\n{dlg.FileName}", "Export Complete", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void ExportPdf_Click(object sender, RoutedEventArgs e)
        {
            if (_currentReport == null) return;
            var dlg = new SaveFileDialog
            {
                Filter = "PDF Document (*.pdf)|*.pdf",
                FileName = $"SalesReport-{_currentReport.FromDate:yyyyMMdd}-{_currentReport.ToDate:yyyyMMdd}.pdf"
            };
            if (dlg.ShowDialog() != true) return;

            _ctx.ReportService.ExportSalesReportToPdf(_currentReport, _ctx.Settings, dlg.FileName);
            _shell.SetStatus("Exported sales report to PDF");
            MessageBox.Show($"PDF report saved to:\n{dlg.FileName}", "Export Complete", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
