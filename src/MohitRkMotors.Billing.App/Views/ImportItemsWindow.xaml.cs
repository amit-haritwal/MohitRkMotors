using System;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using MohitRkMotors.Billing.App.Services;
using MohitRkMotors.Billing.Core.Models;

namespace MohitRkMotors.Billing.App.Views
{
    public partial class ImportItemsWindow : Window
    {
        private readonly AppContextService _ctx;
        private ImportPreviewResult _preview;

        public ImportItemsWindow(AppContextService ctx)
        {
            _ctx = ctx;
            InitializeComponent();
        }

        private void DownloadCsv_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog { Filter = "CSV File (*.csv)|*.csv", FileName = "item-import-template.csv" };
            if (dlg.ShowDialog() != true) return;
            _ctx.ImportService.ExportCsvTemplate(dlg.FileName);
            MessageBox.Show("CSV template saved.", "Template", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void DownloadExcel_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog { Filter = "Excel Workbook (*.xlsx)|*.xlsx", FileName = "item-import-template.xlsx" };
            if (dlg.ShowDialog() != true) return;
            _ctx.ImportService.ExportExcelTemplate(dlg.FileName);
            MessageBox.Show("Excel template saved.", "Template", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void ChooseFile_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Filter = "CSV or Excel (*.csv;*.xlsx)|*.csv;*.xlsx"
            };
            if (dlg.ShowDialog() != true) return;

            try
            {
                _preview = _ctx.ImportService.PreviewImport(dlg.FileName);
                PreviewGrid.ItemsSource = _preview.Rows;
                PreviewSummaryText.Text =
                    $"Total: {_preview.TotalRows}   |   Valid: {_preview.ValidRows}   |   Invalid: {_preview.InvalidRows}   |   Duplicates in file: {_preview.DuplicateRows}   |   Existing DB matches: {_preview.ExistingMatches}";
                ExecuteImportBtn.IsEnabled = _preview.ValidRows > 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Could not read file: {ex.Message}", "Import Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ExecuteImport_Click(object sender, RoutedEventArgs e)
        {
            if (_preview == null) return;
            var tag = (DuplicateBehaviorCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            var behavior = tag == "UpdateExisting"
                ? DuplicateImportBehavior.UpdateExisting
                : DuplicateImportBehavior.SkipDuplicates;

            var summary = _ctx.ImportService.ExecuteImport(_preview, behavior);
            MessageBox.Show(
                $"Import Complete:\n• Created: {summary.CreatedCount}\n• Updated: {summary.UpdatedCount}\n• Skipped: {summary.SkippedCount}\n• Invalid/Failed: {summary.FailedCount}",
                "Import Summary",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
