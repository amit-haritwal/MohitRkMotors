using System;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MohitRkMotors.Billing.App.Printing;
using MohitRkMotors.Billing.App.Services;
using MohitRkMotors.Billing.Core.Models;

namespace MohitRkMotors.Billing.App.Views
{
    public partial class PrintPreviewWindow : Window
    {
        private readonly Invoice _invoice;
        private readonly AppContextService _ctx;
        private readonly bool _isUiReady;

        public PrintPreviewWindow(Invoice invoice, AppContextService ctx)
        {
            _invoice = invoice ?? throw new ArgumentNullException(nameof(invoice));
            _ctx = ctx ?? throw new ArgumentNullException(nameof(ctx));

            InitializeComponent();
            BillTitleText.Text = $"{(_invoice.BillType == BillType.Estimate ? "Kachha / Estimate" : "GST Tax Invoice")} #{_invoice.InvoiceNumber} — {_invoice.CustomerNameSnapshot}";
            LoadPrinters();
            SelectPaperAndOrientation(_ctx.Settings.PaperSize, _ctx.Settings.PaperOrientation);
            ShowPaymentCheck.IsChecked = _invoice.ShowPaymentOnBill ?? _ctx.Settings.EnablePaymentTracking;
            CopyTypePanel.Visibility = _invoice.BillType == BillType.TaxInvoice ? Visibility.Visible : Visibility.Collapsed;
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

        private void SelectPaperAndOrientation(PaperSizeOption size, PageOrientationOption orientation)
        {
            if (size == PaperSizeOption.A4Landscape)
            {
                size = PaperSizeOption.A4;
                orientation = PageOrientationOption.Landscape;
            }
            else if (size == PaperSizeOption.A5Landscape)
            {
                size = PaperSizeOption.A5;
                orientation = PageOrientationOption.Landscape;
            }

            if (orientation == PageOrientationOption.Landscape)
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
            PaperSizeCombo.SelectedIndex = 1; // A4 fallback
        }

        private PaperSizeOption GetSelectedPaperSize()
        {
            var tag = (PaperSizeCombo?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            return Enum.TryParse<PaperSizeOption>(tag, out var parsed) ? parsed : _ctx.Settings.PaperSize;
        }

        private PageOrientationOption GetSelectedOrientation()
        {
            return LandscapeRadio?.IsChecked == true
                ? PageOrientationOption.Landscape
                : PageOrientationOption.Portrait;
        }

        private BusinessSettings BuildEffectiveSettings()
        {
            var s = _ctx.Settings;
            var selectedPaper = GetSelectedPaperSize();
            var selectedOrient = GetSelectedOrientation();
            var showPay = ShowPaymentCheck?.IsChecked == true;

            return new BusinessSettings
            {
                BusinessName = s.BusinessName,
                BusinessTagline = s.BusinessTagline,
                InvocationText = s.InvocationText,
                DocumentTitle = s.DocumentTitle,
                DefaultBillType = s.DefaultBillType,
                LeftContactName = s.LeftContactName,
                LeftContactPhone = s.LeftContactPhone,
                RightContactName = s.RightContactName,
                RightContactPhone = s.RightContactPhone,
                Address = s.Address,
                Phone = s.Phone,
                Email = s.Email,
                GSTIN = s.GSTIN,
                BusinessStateCodeAndName = s.BusinessStateCodeAndName,
                DefaultServiceSacCode = s.DefaultServiceSacCode,
                LogoPath = s.LogoPath,
                CurrencySymbol = s.CurrencySymbol,
                DateFormat = s.DateFormat,
                PaperSize = selectedPaper,
                PaperOrientation = selectedOrient,
                DefaultPrinter = s.DefaultPrinter,
                EnablePaymentTracking = showPay,
                BankName = s.BankName,
                BankAccountNumber = s.BankAccountNumber,
                BankIfsc = s.BankIfsc,
                UpiId = s.UpiId,
                TermsAndConditions = s.TermsAndConditions
            };
        }

        private string GetSelectedCopyLabel()
            => (CopyTypeCombo?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Original for Recipient";

        private void RenderPreview()
        {
            var effective = BuildEffectiveSettings();
            _invoice.ShowPaymentOnBill = effective.EnablePaymentTracking;
            var isThermal = effective.PaperSize == PaperSizeOption.Thermal80mm || effective.PaperSize == PaperSizeOption.Thermal58mm;
            PortraitRadio.IsEnabled = !isThermal;
            LandscapeRadio.IsEnabled = !isThermal;

            PageHostControl.Content = InvoiceDocumentBuilder.BuildPreviewPageElement(_invoice, effective, out _, GetSelectedCopyLabel());

            var (wMm, hMm) = InvoiceDocumentBuilder.GetPageDimensionsMm(effective.PaperSize, effective.PaperOrientation);
            var orientLabel = isThermal ? "Receipt Roll" : effective.PaperOrientation.ToString();
            PreviewDimensionBadge.Text = $"Page 1 of 1   |   {wMm:0} x {hMm:0} mm ({orientLabel})";
            PageSummaryText.Text = $"Size: {wMm:0} x {hMm:0} mm\nOrientation: {orientLabel}\nDocument fits cleanly on 1 page.";
        }

        private void PaperSizeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isUiReady) return;
            RenderPreview();
        }

        private void Orientation_Changed(object sender, RoutedEventArgs e)
        {
            if (!_isUiReady) return;
            RenderPreview();
        }

        private void ShowPayment_Changed(object sender, RoutedEventArgs e)
        {
            if (!_isUiReady) return;
            RenderPreview();
        }

        private void CopyTypeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isUiReady) return;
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
                InvoiceDocumentBuilder.PrintInvoice(_invoice, effective, showDialog: false, overridePrinterName: selectedPrinter, copies: copies, copyLabel: GetSelectedCopyLabel());
                _ctx.AuditRepo.Log("PrintInvoice", "Invoice", _invoice.InvoiceNumber,
                    $"Printed {copies} copy/copies ({effective.PaperSize}, {effective.PaperOrientation}) to {selectedPrinter ?? "Default"}");
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                _ctx.Logger.LogError("PrintPreviewWindow", ex);
                MessageBox.Show($"Printing failed: {ex.Message}", "Print Error", MessageBoxButton.OK, MessageBoxImage.Error);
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
