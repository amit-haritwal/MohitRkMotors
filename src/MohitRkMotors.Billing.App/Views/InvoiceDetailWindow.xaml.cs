using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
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

        public InvoiceDetailWindow(Invoice invoice, AppContextService ctx)
        {
            _invoice = invoice ?? throw new ArgumentNullException(nameof(invoice));
            _ctx = ctx ?? throw new ArgumentNullException(nameof(ctx));

            InitializeComponent();
            RefreshView();
        }

        private void RefreshView()
        {
            TitleText.Text = $"{(_invoice.BillType == BillType.Estimate ? "Estimate" : "GST Invoice")} #{_invoice.InvoiceNumber} — {_invoice.CustomerNameSnapshot}";
            StatusBadgeText.Text = $"[{_invoice.Status}] (Read-Only Snapshot)";
            PreviewViewer.Document = InvoiceDocumentBuilder.BuildFixedDocument(_invoice, _ctx.Settings);

            var cur = _ctx.Settings.CurrencySymbol;
            PaymentSummaryText.Text =
                $"Grand Total: {cur}{_invoice.GrandTotal:0.00}\nPaid: {cur}{_invoice.AmountPaid:0.00}   |   Balance Due: {cur}{_invoice.BalanceDue:0.00}";

            var isCancelled = _invoice.Status == InvoiceStatus.Cancelled;
            CancelBillBtn.IsEnabled = !isCancelled && _ctx.CurrentUser.CanCancelInvoices;
            AddPaymentBtn.IsEnabled = !isCancelled;
            IssueCreditBtn.IsEnabled = !isCancelled && _ctx.CurrentUser.CanCancelInvoices;

            PaymentsList.ItemsSource = _ctx.PaymentRepo.GetPaymentsForInvoice(_invoice.InvoiceId)
                .Select(p => $"{p.PaymentDate.ToLocalTime():dd-MM-yy}  {cur}{p.Amount:0.00} ({p.PaymentMode}) {p.Reference}")
                .ToList();

            CreditNotesList.ItemsSource = _ctx.InvoiceRepo.GetCreditNotesForInvoice(_invoice.InvoiceId)
                .Select(c => $"{c.CreditNoteNumber}  {cur}{c.Amount:0.00} — {c.Reason}")
                .ToList();
        }

        private void Print_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (InvoiceDocumentBuilder.PrintInvoice(_invoice, _ctx.Settings, showDialog: true))
                {
                    _ctx.AuditRepo.Log("PrintInvoice", "Invoice", _invoice.InvoiceNumber, "Printed via Windows PrintDialog", _ctx.CurrentUser.DisplayName);
                    MessageBox.Show("Invoice sent to printer.", "Print", MessageBoxButton.OK, MessageBoxImage.Information);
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
                InvoicePdfExporter.ExportToPdf(_invoice, _ctx.Settings, dlg.FileName);
                _ctx.AuditRepo.Log("ExportPdf", "Invoice", _invoice.InvoiceNumber, $"Exported PDF to {dlg.FileName}", _ctx.CurrentUser.DisplayName);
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

        private void AddPayment_Click(object sender, RoutedEventArgs e)
        {
            if (!decimal.TryParse(PayAmountBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var amt) || amt <= 0m)
            {
                MessageBox.Show("Enter a positive payment amount.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                var mode = (PayModeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Cash";
                _ctx.PaymentRepo.RecordPayment(_invoice.InvoiceId, amt, mode, PayRefBox.Text, _ctx.CurrentUser.DisplayName);
                _invoice = _ctx.InvoiceRepo.GetById(_invoice.InvoiceId);
                PayAmountBox.Clear();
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
            var confirm = MessageBox.Show(
                $"Cancel {_invoice.InvoiceNumber}? Finalized bill data stays archived for audit, and stock (if tracked) will be restored.",
                "Confirm Cancellation",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;

            var reason = string.IsNullOrWhiteSpace(CreditReasonBox.Text) ? "Cancelled by operator" : CreditReasonBox.Text.Trim();
            try
            {
                _ctx.InvoiceRepo.CancelInvoice(_invoice.InvoiceId, reason, _ctx.Settings.EnableStockTracking, _ctx.CurrentUser.DisplayName);
                _invoice = _ctx.InvoiceRepo.GetById(_invoice.InvoiceId);
                RefreshView();
                MessageBox.Show("Bill cancelled.", "Cancelled", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Cancellation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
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
                var cn = _ctx.InvoiceRepo.IssueCreditNote(_invoice.InvoiceId, amt, CreditReasonBox.Text, _ctx.CurrentUser.DisplayName);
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
