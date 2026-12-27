using System;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using MohitRkMotors.Billing.App.Printing;
using MohitRkMotors.Billing.App.Services;
using MohitRkMotors.Billing.Core.Models;

namespace MohitRkMotors.Billing.App.Views
{
    public partial class InvoiceVersionsWindow : Window
    {
        private readonly AppContextService _ctx;

        public InvoiceVersionsWindow(Invoice current, AppContextService ctx)
        {
            if (current == null) throw new ArgumentNullException(nameof(current));
            _ctx = ctx ?? throw new ArgumentNullException(nameof(ctx));

            InitializeComponent();
            var versions = _ctx.InvoiceRepo.GetVersions(current.InvoiceId);
            Title = $"Old Versions — Bill {current.InvoiceNumber}";
            IntroText.Text = $"The current bill is version {versions.Count + 1} (Grand Total {_ctx.Settings.CurrencySymbol}{current.GrandTotal:0.00}). These are the bills as they were before each edit.";
            VersionsGrid.ItemsSource = versions;
            if (versions.Count > 0) VersionsGrid.SelectedIndex = 0;
        }

        private void View_Click(object sender, RoutedEventArgs e)
        {
            if (!(VersionsGrid.SelectedItem is InvoiceVersion version)) return;
            var preview = new PrintPreviewWindow(version.Snapshot, _ctx) { Owner = this };
            preview.Title = $"Old Version {version.VersionNumber} — Bill {version.Snapshot.InvoiceNumber}";
            preview.ShowDialog();
        }

        private void ExportPdf_Click(object sender, RoutedEventArgs e)
        {
            if (!(VersionsGrid.SelectedItem is InvoiceVersion version)) return;
            var dlg = new SaveFileDialog
            {
                Filter = "PDF Document (*.pdf)|*.pdf",
                FileName = $"{version.Snapshot.InvoiceNumber.Replace('/', '-')}-v{version.VersionNumber}.pdf",
                InitialDirectory = Directory.Exists(_ctx.Settings.PermanentPdfFolder)
                    ? _ctx.Settings.PermanentPdfFolder
                    : _ctx.Paths.DefaultPdfDirectory
            };
            if (dlg.ShowDialog(this) != true) return;

            try
            {
                InvoicePdfExporter.ExportToPdf(version.Snapshot, _ctx.Settings, dlg.FileName);
                MessageBox.Show($"PDF saved to:\n{dlg.FileName}", "Export Complete", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                _ctx.Logger.LogError("ExportVersionPdf", ex);
                MessageBox.Show($"PDF export failed: {ex.Message}", "Export Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
