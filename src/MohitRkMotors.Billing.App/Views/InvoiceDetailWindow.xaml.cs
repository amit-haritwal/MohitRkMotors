using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using MohitRkMotors.Billing.App.Printing;
using MohitRkMotors.Billing.App.Services;
using MohitRkMotors.Billing.Core.Models;
using MohitRkMotors.Billing.Core.Services;

namespace MohitRkMotors.Billing.App.Views
{
    public partial class InvoiceDetailWindow : Window
    {
        private Invoice _invoice;
        private readonly AppContextService _ctx;
        private readonly bool _isUiReady;
        public bool EditRequested { get; private set; }

        public InvoiceDetailWindow(Invoice invoice, AppContextService ctx)
        {
            _invoice = invoice ?? throw new ArgumentNullException(nameof(invoice));
            _ctx = ctx ?? throw new ArgumentNullException(nameof(ctx));

            InitializeComponent();
            LoadPrinters();
            SelectPaperSize(_ctx.Settings.PaperSize);
            _isUiReady = true;
            RefreshView();
        }

        private void SelectPaperSize(PaperSizeOption size)
        {
            var tag = size.ToString();
            foreach (ComboBoxItem item in PaperSizeSelectorCombo.Items)
            {
                if (string.Equals(item.Tag?.ToString(), tag, StringComparison.Ordinal))
                {
                    PaperSizeSelectorCombo.SelectedItem = item;
                    return;
                }
            }
            PaperSizeSelectorCombo.SelectedIndex = 1; // A4 fallback
        }

        private PaperSizeOption GetSelectedPaperSize()
        {
            var tag = (PaperSizeSelectorCombo?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            return Enum.TryParse<PaperSizeOption>(tag, out var parsed) ? parsed : _ctx.Settings.PaperSize;
        }

        private BusinessSettings BuildEffectiveSettings()
        {
            var s = _ctx.Settings;
            var selectedPaper = GetSelectedPaperSize();
            if (selectedPaper == s.PaperSize) return s;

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
                DefaultPrinter = s.DefaultPrinter,
                EnablePaymentTracking = s.EnablePaymentTracking,
                TermsAndConditions = s.TermsAndConditions
            };
        }

        private void PaperSizeSelectorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isUiReady) return;
        }

        private void LoadPrinters()
        {
            PrinterSelectorCombo.Items.Clear();
            string defaultName = _ctx.Settings.DefaultPrinter;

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
                        PrinterSelectorCombo.Items.Add(q.FullName);
                    }
                }
            }
            catch { }

            if (!string.IsNullOrWhiteSpace(defaultName) && PrinterSelectorCombo.Items.Contains(defaultName))
                PrinterSelectorCombo.SelectedItem = defaultName;
            else if (PrinterSelectorCombo.Items.Count > 0)
                PrinterSelectorCombo.SelectedIndex = 0;
        }

        private void RefreshView()
        {
            TitleText.Text = $"{(_invoice.BillType == BillType.Estimate ? "Estimate" : "GST Invoice")} #{_invoice.InvoiceNumber} — {_invoice.CustomerNameSnapshot}";
            StatusBadgeText.Text = $"[{_invoice.Status}]";

            var cur = _ctx.Settings.CurrencySymbol;
            BillHeaderSummaryText.Text = $"Customer: {_invoice.CustomerNameSnapshot}   |   Phone: {_invoice.CustomerPhoneSnapshot}   |   Vehicle: {_invoice.VehicleNumberSnapshot} ({_invoice.VehicleNameSnapshot})";
            BillSubSummaryText.Text = $"Bill Date: {_invoice.InvoiceDate:dd-MM-yyyy hh:mm tt}   |   Variant: {(_invoice.BillType == BillType.Estimate ? "Kachha / Estimate (Non-GST)" : "GST Tax Invoice (Pakka)")}   |   Notes: {_invoice.Notes}";
            ItemsSummaryGrid.ItemsSource = _invoice.Items;
            BillTotalsFooterText.Text = $"Subtotal: {cur}{_invoice.Subtotal:0.00}   |   Discount: {cur}{_invoice.DiscountTotal + _invoice.InvoiceDiscountAmount:0.00}   |   Tax: {cur}{_invoice.TaxTotal:0.00}   |   Paid Service: {cur}{_invoice.PaidServiceAmount:0.00}   |   Grand Total: {cur}{_invoice.GrandTotal:0.00}";

            PaymentSummaryText.Text =
                $"Grand Total: {cur}{_invoice.GrandTotal:0.00}\nPaid: {cur}{_invoice.AmountPaid:0.00}   |   Balance Due: {cur}{_invoice.BalanceDue:0.00}";

            PayAmountBox.Text = _invoice.AmountPaid.ToString("0.00", CultureInfo.InvariantCulture);

            if (_invoice.Status == InvoiceStatus.Cancelled)
            {
                PayStatusBadgeText.Text = "CANCELLED";
                PayStatusBadgeText.Foreground = System.Windows.Media.Brushes.DimGray;
                PayStatusBadge.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(229, 231, 235));
            }
            else if (_invoice.BalanceDue <= 0.009m)
            {
                PayStatusBadgeText.Text = "PAID (100%)";
                PayStatusBadgeText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(6, 95, 70));
                PayStatusBadge.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(209, 250, 229));
            }
            else if (_invoice.AmountPaid > 0.009m)
            {
                PayStatusBadgeText.Text = "PARTIAL";
                PayStatusBadgeText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(146, 64, 14));
                PayStatusBadge.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(254, 243, 199));
            }
            else
            {
                PayStatusBadgeText.Text = "UNPAID";
                PayStatusBadgeText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(153, 27, 27));
                PayStatusBadge.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(254, 226, 226));
            }

            var isCancelled = _invoice.Status == InvoiceStatus.Cancelled;
            CancelBillBtn.Content = isCancelled ? "Uncancel Bill" : "Cancel Bill";
            CancelBillBtn.IsEnabled = true;
            EditBillBtn.IsEnabled = !isCancelled;
            MarkFullPaidBtn.IsEnabled = !isCancelled && _invoice.BalanceDue > 0.009m;
            MarkUnpaidBtn.IsEnabled = !isCancelled && _invoice.AmountPaid > 0.009m;
            AddPaymentBtn.IsEnabled = !isCancelled;
            IssueCreditBtn.IsEnabled = !isCancelled;

            PaymentsList.ItemsSource = _ctx.PaymentRepo.GetPaymentsForInvoice(_invoice.InvoiceId)
                .Select(p => $"{p.PaymentDate.ToLocalTime():dd-MM-yy}  {cur}{p.Amount:0.00} ({p.PaymentMode}) {p.Reference}")
                .ToList();

            CreditNotesList.ItemsSource = _ctx.InvoiceRepo.GetCreditNotesForInvoice(_invoice.InvoiceId)
                .Select(c => $"{c.CreditNoteNumber}  {cur}{c.Amount:0.00} — {c.Reason}")
                .ToList();
        }

        private void OpenSystemPdf_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var tempPdf = Path.Combine(Path.GetTempPath(), $"RKMotors_{_invoice.InvoiceNumber.Replace('/', '-')}_{DateTime.Now:yyyyMMddHHmmss}.pdf");
                InvoicePdfExporter.ExportToPdf(_invoice, BuildEffectiveSettings(), tempPdf);
                Process.Start(new ProcessStartInfo(tempPdf) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                _ctx.Logger.LogError("OpenSystemPdf", ex);
                MessageBox.Show($"Could not open PDF in system viewer: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void EditBill_Click(object sender, RoutedEventArgs e)
        {
            EditRequested = true;
            Close();
        }

        private void PrintDirect_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var selectedPrinter = PrinterSelectorCombo.SelectedItem?.ToString();
                if (InvoiceDocumentBuilder.PrintInvoice(_invoice, BuildEffectiveSettings(), showDialog: false, overridePrinterName: selectedPrinter))
                {
                    _ctx.AuditRepo.Log("PrintInvoice", "Invoice", _invoice.InvoiceNumber, $"Printed ({GetSelectedPaperSize()}) to {selectedPrinter ?? "Default"}");
                    MessageBox.Show($"Bill {_invoice.InvoiceNumber} sent to printer.", "Print Complete", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                _ctx.Logger.LogError("PrintDirect", ex);
                MessageBox.Show($"Printing failed: {ex.Message}", "Print Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void PrintWithDialog_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var selectedPrinter = PrinterSelectorCombo.SelectedItem?.ToString();
                if (InvoiceDocumentBuilder.PrintInvoice(_invoice, BuildEffectiveSettings(), showDialog: true, overridePrinterName: selectedPrinter))
                {
                    _ctx.AuditRepo.Log("PrintInvoice", "Invoice", _invoice.InvoiceNumber, $"Printed ({GetSelectedPaperSize()}) via Print Dialog");
                    MessageBox.Show("Bill sent to printer.", "Print", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                _ctx.Logger.LogError("PrintInvoice", ex);
                MessageBox.Show($"Printing failed: {ex.Message}", "Print Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ExportPdf_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog
            {
                Filter = "PDF Document (*.pdf)|*.pdf",
                FileName = $"{_invoice.InvoiceNumber.Replace('/', '-')}.pdf",
                InitialDirectory = Directory.Exists(_ctx.Settings.PermanentPdfFolder)
                    ? _ctx.Settings.PermanentPdfFolder
                    : _ctx.Paths.DefaultPdfDirectory
            };

            if (dlg.ShowDialog() != true) return;

            try
            {
                InvoicePdfExporter.ExportToPdf(_invoice, BuildEffectiveSettings(), dlg.FileName);
                _ctx.AuditRepo.Log("ExportPdf", "Invoice", _invoice.InvoiceNumber, $"Exported PDF ({GetSelectedPaperSize()}) to {dlg.FileName}");
                MessageBox.Show($"PDF saved to:\n{dlg.FileName}", "Export Complete", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                _ctx.Logger.LogError("ExportPdf", ex);
                MessageBox.Show($"PDF export failed: {ex.Message}", "Export Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Share_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var pdfDir = Directory.Exists(_ctx.Settings.PermanentPdfFolder)
                    ? _ctx.Settings.PermanentPdfFolder
                    : _ctx.Paths.DefaultPdfDirectory;
                var pdfPath = Path.Combine(pdfDir, $"{_invoice.InvoiceNumber.Replace('/', '-')}.pdf");
                InvoicePdfExporter.ExportToPdf(_invoice, _ctx.Settings, pdfPath);

                var message = Uri.EscapeDataString(
                    $"Hello {_invoice.CustomerNameSnapshot}, your {(_invoice.BillType == BillType.Estimate ? "Estimate" : "GST Invoice")} #{_invoice.InvoiceNumber} " +
                    $"for vehicle {_invoice.VehicleNumberSnapshot} is {_ctx.Settings.CurrencySymbol}{_invoice.GrandTotal:0.00}. — {_ctx.Settings.BusinessName}");

                var normPhone = NormalizationHelper.NormalizePhone(_invoice.CustomerPhoneSnapshot);
                var shareUrl = !string.IsNullOrEmpty(normPhone)
                    ? $"https://wa.me/91{normPhone}?text={message}"
                    : $"mailto:?subject={Uri.EscapeDataString($"{_ctx.Settings.BusinessName} Bill #{_invoice.InvoiceNumber}")}&body={message}";

                Process.Start(new ProcessStartInfo(shareUrl) { UseShellExecute = true });
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{pdfPath}\"") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Could not open share link: {ex.Message}", "Share", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void MarkFullPaid_Click(object sender, RoutedEventArgs e)
        {
            ApplyPaidAmount(_invoice.GrandTotal, "100% Paid");
        }

        private void MarkUnpaid_Click(object sender, RoutedEventArgs e)
        {
            ApplyPaidAmount(0m, "Marked Unpaid");
        }

        private void AddPayment_Click(object sender, RoutedEventArgs e)
        {
            if (!decimal.TryParse(PayAmountBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var amt) || amt < 0m)
            {
                MessageBox.Show("Enter a valid non-negative paid amount.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            ApplyPaidAmount(amt, PayRefBox.Text);
        }

        private void ApplyPaidAmount(decimal amount, string reference)
        {
            try
            {
                var mode = (PayModeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Cash";
                _ctx.PaymentRepo.SetInvoicePaidAmount(_invoice.InvoiceId, amount, mode, reference);
                _invoice = _ctx.InvoiceRepo.GetById(_invoice.InvoiceId);
                PayRefBox.Clear();
                RefreshView();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Payment Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void CancelBill_Click(object sender, RoutedEventArgs e)
        {
            if (_invoice.Status == InvoiceStatus.Cancelled)
            {
                var uncancelConfirm = MessageBox.Show(
                    $"Uncancel and restore {_invoice.InvoiceNumber} back to Finalized?",
                    "Confirm Uncancel",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (uncancelConfirm != MessageBoxResult.Yes) return;

                try
                {
                    _ctx.InvoiceRepo.UncancelInvoice(_invoice.InvoiceId, _ctx.Settings.EnableStockTracking);
                    _invoice = _ctx.InvoiceRepo.GetById(_invoice.InvoiceId);
                    RefreshView();
                    MessageBox.Show("Bill restored (uncancelled).", "Restored", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "Uncancel Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                return;
            }

            var confirm = MessageBox.Show(
                $"Cancel {_invoice.InvoiceNumber}? Finalized bill data stays archived, and stock (if tracked) will be restored.",
                "Confirm Cancellation",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;

            var reason = string.IsNullOrWhiteSpace(CreditReasonBox.Text) ? "Cancelled by operator" : CreditReasonBox.Text.Trim();
            try
            {
                _ctx.InvoiceRepo.CancelInvoice(_invoice.InvoiceId, reason, _ctx.Settings.EnableStockTracking);
                _invoice = _ctx.InvoiceRepo.GetById(_invoice.InvoiceId);
                RefreshView();
                MessageBox.Show("Bill cancelled.", "Cancelled", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Cancellation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void DeleteBill_Click(object sender, RoutedEventArgs e)
        {
            var confirm = MessageBox.Show(
                $"Permanently DELETE bill {_invoice.InvoiceNumber} ({_invoice.CustomerNameSnapshot})?\n\nThis removes the bill, its items, and payment records forever. Stock (if tracked) will be restored.",
                "Confirm Permanent Delete",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;

            try
            {
                _ctx.InvoiceRepo.DeleteInvoice(_invoice.InvoiceId, _ctx.Settings.EnableStockTracking);
                MessageBox.Show($"Bill {_invoice.InvoiceNumber} permanently deleted.", "Deleted", MessageBoxButton.OK, MessageBoxImage.Information);
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Delete Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void IssueCreditNote_Click(object sender, RoutedEventArgs e)
        {
            if (!decimal.TryParse(CreditAmountBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var amt) || amt <= 0m)
            {
                MessageBox.Show("Enter a positive credit note amount.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (string.IsNullOrWhiteSpace(CreditReasonBox.Text))
            {
                MessageBox.Show("Enter a reason for the credit note / return.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                var cn = _ctx.InvoiceRepo.IssueCreditNote(_invoice.InvoiceId, amt, CreditReasonBox.Text);
                CreditAmountBox.Clear();
                CreditReasonBox.Clear();
                RefreshView();
                MessageBox.Show($"Issued {cn.CreditNoteNumber} for {_ctx.Settings.CurrencySymbol}{cn.Amount:0.00}.", "Credit Note Issued", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Credit Note Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
