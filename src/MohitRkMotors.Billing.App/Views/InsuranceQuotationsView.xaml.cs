using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using MohitRkMotors.Billing.App.Printing;
using MohitRkMotors.Billing.App.Services;
using MohitRkMotors.Billing.Core.Models;
using MohitRkMotors.Billing.Core.Services;

namespace MohitRkMotors.Billing.App.Views
{
    public partial class InsuranceQuotationsView : UserControl
    {
        private readonly AppContextService _ctx;
        private readonly MainWindow _shell;
        private readonly bool _isUiReady;

        public InsuranceQuotationsView(AppContextService ctx, MainWindow shell)
        {
            _ctx = ctx ?? throw new ArgumentNullException(nameof(ctx));
            _shell = shell ?? throw new ArgumentNullException(nameof(shell));

            InitializeComponent();
            _isUiReady = true;
            LoadList();
        }

        private InsuranceQuotationStatus? GetSelectedStatusFilter()
        {
            var tag = (StatusFilterCombo?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            if (Enum.TryParse<InsuranceQuotationStatus>(tag, out var parsed))
                return parsed;
            return null;
        }

        private void LoadList()
        {
            if (!_isUiReady) return;
            var query = SearchBox.Text?.Trim();
            SearchPlaceholder.Visibility = string.IsNullOrEmpty(query) ? Visibility.Visible : Visibility.Collapsed;

            var list = _ctx.InsuranceQuotationRepo.Search(query, GetSelectedStatusFilter(), limit: 250);
            QuotationsGrid.ItemsSource = list;
            SummaryFooterText.Text = $"Showing {list.Count} insurance quotation(s). Estimates here do NOT affect Sales/GST reports or Stock.";
            UpdateActionButtons();
        }

        private void UpdateActionButtons()
        {
            var sel = QuotationsGrid.SelectedItem as InsuranceQuotation;
            ApproveQuickBtn.IsEnabled = sel != null && sel.Status != InsuranceQuotationStatus.Approved && sel.Status != InsuranceQuotationStatus.ConvertedToBill;
        }

        private InsuranceQuotation GetSelectedFullQuotation()
        {
            if (!(QuotationsGrid.SelectedItem is InsuranceQuotation row))
            {
                MessageBox.Show("Select a quotation from the list first.", "Selection Required", MessageBoxButton.OK, MessageBoxImage.Information);
                return null;
            }
            return _ctx.InsuranceQuotationRepo.GetById(row.QuotationId);
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => LoadList();
        private void Filter_Changed(object sender, SelectionChangedEventArgs e) => LoadList();
        private void QuotationsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateActionButtons();

        private void NewQuotation_Click(object sender, RoutedEventArgs e) => _shell.NavigateInsuranceQuotationEditor(null);

        private void EditSelected_Click(object sender, RoutedEventArgs e)
        {
            var q = GetSelectedFullQuotation();
            if (q != null) _shell.NavigateInsuranceQuotationEditor(q);
        }

        private void QuotationsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (QuotationsGrid.SelectedItem is InsuranceQuotation row)
            {
                var q = _ctx.InsuranceQuotationRepo.GetById(row.QuotationId);
                if (q != null) _shell.NavigateInsuranceQuotationEditor(q);
            }
        }

        private void PrintSelected_Click(object sender, RoutedEventArgs e)
        {
            var q = GetSelectedFullQuotation();
            if (q == null) return;
            var win = new InsuranceQuotationPreviewWindow(q, _ctx) { Owner = _shell };
            win.ShowDialog();
        }

        private void ExportPdfSelected_Click(object sender, RoutedEventArgs e)
        {
            var q = GetSelectedFullQuotation();
            if (q == null) return;

            var dlg = new SaveFileDialog
            {
                Filter = "PDF Document (*.pdf)|*.pdf",
                FileName = $"Quotation-{q.QuotationNumber.Replace('/', '-')}.pdf",
                InitialDirectory = Directory.Exists(_ctx.Settings.PermanentPdfFolder)
                    ? _ctx.Settings.PermanentPdfFolder
                    : _ctx.Paths.DefaultPdfDirectory
            };
            if (dlg.ShowDialog() != true) return;

            try
            {
                InsuranceQuotationPdfExporter.ExportToPdf(q, _ctx.Settings, dlg.FileName);
                _ctx.AuditRepo.Log("ExportInsuranceQuotationPdf", "InsuranceQuotation", q.QuotationNumber, $"Exported PDF to {dlg.FileName}");
                MessageBox.Show($"Quotation PDF saved to:\n{dlg.FileName}", "Export Complete", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                _ctx.Logger.LogError("ExportInsuranceQuotationPdf", ex);
                MessageBox.Show($"PDF export failed: {ex.Message}", "Export Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void SupplementarySelected_Click(object sender, RoutedEventArgs e)
        {
            if (!(QuotationsGrid.SelectedItem is InsuranceQuotation row))
            {
                MessageBox.Show("Select the initial quotation first to create a Supplementary Estimate.", "Selection Required", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var draft = _ctx.InsuranceQuotationRepo.CreateSupplementaryDraft(row.QuotationId, _ctx.Settings);
            _shell.NavigateInsuranceQuotationEditor(draft);
        }

        private void MarkApproved_Click(object sender, RoutedEventArgs e)
        {
            if (!(QuotationsGrid.SelectedItem is InsuranceQuotation row)) return;
            _ctx.InsuranceQuotationRepo.UpdateStatus(row.QuotationId, InsuranceQuotationStatus.Approved);
            LoadList();
        }

        private void ConvertToBillSelected_Click(object sender, RoutedEventArgs e)
        {
            var q = GetSelectedFullQuotation();
            if (q == null) return;
            var draft = InsuranceQuotationCalculator.ConvertToInvoiceDraft(q, _ctx.Settings);
            _shell.NavigateConvertQuotationToBill(draft, q.QuotationId);
        }

        private void DeleteSelected_Click(object sender, RoutedEventArgs e)
        {
            if (!(QuotationsGrid.SelectedItem is InsuranceQuotation row))
            {
                MessageBox.Show("Select a quotation to delete.", "Selection Required", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (MessageBox.Show($"Delete Insurance Quotation #{row.QuotationNumber} ({row.CustomerName}) permanently?",
                "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;

            _ctx.InsuranceQuotationRepo.Delete(row.QuotationId);
            LoadList();
        }
    }
}
