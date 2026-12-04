using System;
using System.Collections.Generic;
using System.IO;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using MohitRkMotors.Billing.App.Printing;
using MohitRkMotors.Billing.App.Services;
using MohitRkMotors.Billing.Core.Models;

namespace MohitRkMotors.Billing.App.Views
{
    public partial class InsuranceQuotationPreviewWindow : Window
    {
        private readonly InsuranceQuotation _quote;
        private readonly AppContextService _ctx;
        private readonly bool _isUiReady;
        private List<UIElement> _renderedPages = new List<UIElement>();
        private int _currentPageIndex;

        public InsuranceQuotationPreviewWindow(InsuranceQuotation quote, AppContextService ctx)
        {
            _quote = quote ?? throw new ArgumentNullException(nameof(quote));
            _ctx = ctx ?? throw new ArgumentNullException(nameof(ctx));

            InitializeComponent();
            QuoteTitleText.Text = $"{_quote.StageLabel} Quotation #{_quote.QuotationNumber} — {_quote.CustomerName} ({_quote.VehicleRegNumber})";
            LoadPrinters();
            SelectDefaultPaperAndOrientation();
            _isUiReady = true;
            RenderPreview();
        }

        private void LoadPrinters()
        {
            PrinterCombo.Items.Clear();
            var defaultName = _ctx.Settings.DefaultPrinter;
            try
            {
                using (var server = new LocalPrintServer())
                {
                    if (string.IsNullOrWhiteSpace(defaultName))
                    {
                        try { defaultName = server.DefaultPrintQueue?.FullName; } catch { }
                    }
                    foreach (var q in server.GetPrintQueues())
                    {
                        PrinterCombo.Items.Add(q.FullName);
                    }
                }
            }
            catch { }

            if (!string.IsNullOrWhiteSpace(defaultName) && PrinterCombo.Items.Contains(defaultName))
                PrinterCombo.SelectedItem = defaultName;
            else if (PrinterCombo.Items.Count > 0)
                PrinterCombo.SelectedIndex = 0;
        }

        private void SelectDefaultPaperAndOrientation()
        {
            // Default insurance quotation preview to A4 Portrait if user uses Thermal/A5 for small slips,
            // or respect A4/A5/Letter/Legal cleanly.
            var size = _ctx.Settings.PaperSize;
            var orient = _ctx.Settings.PaperOrientation;
            if (size == PaperSizeOption.Thermal80mm || size == PaperSizeOption.Thermal58mm)
            {
                size = PaperSizeOption.A4;
                orient = PageOrientationOption.Portrait;
            }
            else if (size == PaperSizeOption.A4Landscape)
            {
                size = PaperSizeOption.A4;
                orient = PageOrientationOption.Landscape;
            }
            else if (size == PaperSizeOption.A5Landscape)
            {
                size = PaperSizeOption.A5;
                orient = PageOrientationOption.Landscape;
            }

            if (orient == PageOrientationOption.Landscape)
                LandscapeRadio.IsChecked = true;
            else
                PortraitRadio.IsChecked = true;

            var tag = size.ToString();
            foreach (ComboBoxItem item in PaperSizeCombo.Items)
            {
                if (string.Equals(item.Tag?.ToString(), tag, StringComparison.Ordinal))
                {
                    PaperSizeCombo.SelectedItem = item;
                    return;
                }
            }
            PaperSizeCombo.SelectedIndex = 0; // A4
        }

        private PaperSizeOption GetSelectedPaperSize()
        {
            var tag = (PaperSizeCombo?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            return Enum.TryParse<PaperSizeOption>(tag, out var parsed) ? parsed : PaperSizeOption.A4;
        }

        private PageOrientationOption GetSelectedOrientation()
        {
            return LandscapeRadio?.IsChecked == true ? PageOrientationOption.Landscape : PageOrientationOption.Portrait;
        }

        private BusinessSettings BuildEffectiveSettings()
        {
            var s = _ctx.Settings;
            return new BusinessSettings
            {
                BusinessName = s.BusinessName,
                BusinessTagline = s.BusinessTagline,
                InvocationText = s.InvocationText,
                Address = s.Address,
                Phone = s.Phone,
                Email = s.Email,
                GSTIN = s.GSTIN,
                CurrencySymbol = s.CurrencySymbol,
                DateFormat = s.DateFormat,
                PaperSize = GetSelectedPaperSize(),
                PaperOrientation = GetSelectedOrientation(),
                DefaultPrinter = s.DefaultPrinter,
                InsuranceQuotationTerms = s.InsuranceQuotationTerms
            };
        }

        private void RenderPreview()
        {
            var effective = BuildEffectiveSettings();
            _renderedPages = InsuranceQuotationDocumentBuilder.BuildPreviewPages(_quote, effective, out _);
            if (_currentPageIndex >= _renderedPages.Count)
                _currentPageIndex = Math.Max(0, _renderedPages.Count - 1);

            DisplayCurrentPage(effective);
        }

        private void DisplayCurrentPage(BusinessSettings effective)
        {
            var total = Math.Max(1, _renderedPages.Count);
            if (_renderedPages.Count > 0)
                PageHostControl.Content = _renderedPages[_currentPageIndex];

            var (wMm, hMm) = InvoiceDocumentBuilder.GetPageDimensionsMm(effective.PaperSize, effective.PaperOrientation);
            TotalPagesBox.Text = total.ToString();
            PrevPageBtn.Visibility = total > 1 ? Visibility.Visible : Visibility.Collapsed;
            NextPageBtn.Visibility = total > 1 ? Visibility.Visible : Visibility.Collapsed;
            PrevPageBtn.IsEnabled = _currentPageIndex > 0;
            NextPageBtn.IsEnabled = _currentPageIndex < total - 1;

            PreviewDimensionBadge.Text = $"Page {_currentPageIndex + 1} of {total}   |   {wMm:0} x {hMm:0} mm ({effective.PaperOrientation})";
            PageSummaryText.Text =
                $"Size: {wMm:0} x {hMm:0} mm ({effective.PaperOrientation})\n" +
                $"Items: {_quote.Items.Count} across {total} page(s)\n" +
                $"Parts: {effective.CurrencySymbol}{_quote.PartsTotal:N2}\n" +
                $"Labour: {effective.CurrencySymbol}{_quote.LabourTotal:N2}\n" +
                $"G.Total: {effective.CurrencySymbol}{_quote.GrandTotal:N2}";
        }

        private void PrevPage_Click(object sender, RoutedEventArgs e)
        {
            if (_currentPageIndex > 0)
            {
                _currentPageIndex--;
                DisplayCurrentPage(BuildEffectiveSettings());
            }
        }

        private void NextPage_Click(object sender, RoutedEventArgs e)
        {
            if (_currentPageIndex < _renderedPages.Count - 1)
            {
                _currentPageIndex++;
                DisplayCurrentPage(BuildEffectiveSettings());
            }
        }

        private void PaperSizeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isUiReady) return;
            _currentPageIndex = 0;
            RenderPreview();
        }

        private void Orientation_Changed(object sender, RoutedEventArgs e)
        {
            if (!_isUiReady) return;
            _currentPageIndex = 0;
            RenderPreview();
        }

        private void Print_Click(object sender, RoutedEventArgs e)
        {
            if (!int.TryParse(CopiesBox.Text, out var copies) || copies < 1 || copies > 50)
            {
                MessageBox.Show("Enter copies between 1 and 50.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                var selectedPrinter = PrinterCombo.SelectedItem?.ToString();
                var effective = BuildEffectiveSettings();
                InsuranceQuotationDocumentBuilder.PrintQuotation(_quote, effective, showDialog: false, overridePrinterName: selectedPrinter, copies: copies);
                _ctx.AuditRepo.Log("PrintInsuranceQuotation", "InsuranceQuotation", _quote.QuotationNumber,
                    $"Printed {copies} copy/copies ({effective.PaperSize}, {effective.PaperOrientation}) to {selectedPrinter ?? "Default"}");
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                _ctx.Logger.LogError("InsuranceQuotationPreviewWindow.Print", ex);
                MessageBox.Show($"Printing failed: {ex.Message}", "Print Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ExportPdf_Click(object sender, RoutedEventArgs e)
        {
            var effective = BuildEffectiveSettings();
            var dlg = new SaveFileDialog
            {
                Filter = "PDF Document (*.pdf)|*.pdf",
                FileName = $"Quotation-{_quote.QuotationNumber.Replace('/', '-')}.pdf",
                InitialDirectory = Directory.Exists(_ctx.Settings.PermanentPdfFolder)
                    ? _ctx.Settings.PermanentPdfFolder
                    : _ctx.Paths.DefaultPdfDirectory
            };
            if (dlg.ShowDialog() != true) return;

            try
            {
                InsuranceQuotationPdfExporter.ExportToPdf(_quote, effective, dlg.FileName);
                _ctx.AuditRepo.Log("ExportInsuranceQuotationPdf", "InsuranceQuotation", _quote.QuotationNumber, $"Exported PDF to {dlg.FileName}");
                MessageBox.Show($"Quotation PDF saved to:\n{dlg.FileName}", "Export Complete", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                _ctx.Logger.LogError("InsuranceQuotationPreviewWindow.ExportPdf", ex);
                MessageBox.Show($"PDF export failed: {ex.Message}", "Export Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter || (e.Key == Key.P && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control))
            {
                e.Handled = true;
                Print_Click(sender, e);
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
