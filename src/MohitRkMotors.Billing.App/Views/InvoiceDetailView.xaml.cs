using System;
using System.Globalization;
using System.IO;
using System.Linq;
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
    public partial class InvoiceDetailView : UserControl
    {
        private Invoice _invoice;
        private readonly AppContextService _ctx;
        private readonly MainWindow _shell;

        public InvoiceDetailView(Invoice invoice, AppContextService ctx, MainWindow shell)
        {
            _invoice = invoice ?? throw new ArgumentNullException(nameof(invoice));
            _ctx = ctx ?? throw new ArgumentNullException(nameof(ctx));
            _shell = shell ?? throw new ArgumentNullException(nameof(shell));

            InitializeComponent();
            foreach (ComboBoxItem item in PayModeCombo.Items)
            {
                if (string.Equals(item.Content?.ToString(), _ctx.Settings.DefaultPaymentMode, StringComparison.OrdinalIgnoreCase))
                {
                    PayModeCombo.SelectedItem = item;
                    break;
                }
            }
            RefreshView();
        }

        private void RefreshView()
        {
            TitleText.Text = $"{(_invoice.BillType == BillType.Estimate ? "Kachha / Estimate" : "GST Tax Invoice")} #{_invoice.InvoiceNumber}";
            StatusBadgeText.Text = $"[{_invoice.Status}]";

            var cur = _ctx.Settings.CurrencySymbol;
            BillHeaderSummaryText.Text = $"Customer: {_invoice.CustomerNameSnapshot}   |   Phone: {_invoice.CustomerPhoneSnapshot}   |   Vehicle: {_invoice.VehicleNumberSnapshot} ({_invoice.VehicleNameSnapshot})";
            BillSubSummaryText.Text = $"Bill Date: {_invoice.InvoiceDate:dd-MM-yyyy hh:mm tt}   |   Notes: {_invoice.Notes}";
            ItemsSummaryGrid.ItemsSource = _invoice.Items;
            BillTotalsFooterText.Text = $"Subtotal: {cur}{_invoice.Subtotal:0.00}   |   Discount: {cur}{_invoice.DiscountTotal + _invoice.InvoiceDiscountAmount:0.00}   |   Tax: {cur}{_invoice.TaxTotal:0.00}   |   Paid Service: {cur}{_invoice.PaidServiceAmount:0.00}   |   Grand Total: {cur}{_invoice.GrandTotal:0.00}";

            var modeSummary = string.IsNullOrWhiteSpace(_invoice.PaymentMode) ? "-" : _invoice.PaymentMode;
            PaymentSummaryText.Text =
                $"Grand Total: {cur}{_invoice.GrandTotal:0.00}\nPaid: {cur}{_invoice.AmountPaid:0.00}   |   Balance Due: {cur}{_invoice.BalanceDue:0.00}\nMode: {modeSummary}";

            PayAmountBox.Text = _invoice.BalanceDue > 0.009m
                ? _invoice.BalanceDue.ToString("0.00", CultureInfo.InvariantCulture)
                : "0.00";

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
            var isFullPaid = _invoice.BalanceDue <= 0.009m;
            var isUnpaid = _invoice.AmountPaid <= 0.009m;

            CancelBillBtn.Content = isCancelled ? "Uncancel Bill" : "Cancel Bill";
            EditBillBtn.IsEnabled = !isCancelled;
            ReturnBtn.IsEnabled = !isCancelled;

            MarkFullPaidBtn.Visibility = (!isCancelled && !isFullPaid) ? Visibility.Visible : Visibility.Collapsed;
            MarkUnpaidBtn.Visibility = (!isCancelled && !isUnpaid) ? Visibility.Visible : Visibility.Collapsed;
            var canAddPay = !isCancelled && !isFullPaid;
            PayAmountBox.IsEnabled = canAddPay;
            PayModeCombo.IsEnabled = canAddPay;
            PayRefBox.IsEnabled = canAddPay;
            AddPaymentBtn.IsEnabled = canAddPay;

            var creditNotes = _ctx.InvoiceRepo.GetCreditNotesForInvoice(_invoice.InvoiceId);
            ReturnBtn.Content = creditNotes.Count > 0
                ? $"Returns / Credit Note ({creditNotes.Count})"
                : "Returns / Credit Note";

            var payments = _ctx.PaymentRepo.GetPaymentsForInvoice(_invoice.InvoiceId);
            _invoice.Payments = payments;
            PaymentLogHeaderText.Text = payments.Count > 0
                ? $"Payment Log ({payments.Count} {(payments.Count == 1 ? "entry" : "entries")})"
                : "Payment Log (No payments yet)";
            PaymentsGrid.ItemsSource = payments;
        }

        private void InvoiceDetailView_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.P && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                e.Handled = true;
                PrintPreview_Click(sender, e);
            }
        }

        private void Back_Click(object sender, RoutedEventArgs e)
        {
            _shell.NavigateBillsHistorySearch(focusSearch: false);
        }

        private void EditBill_Click(object sender, RoutedEventArgs e)
        {
            _shell.NavigateEditInvoice(_invoice);
        }

        private void PrintPreview_Click(object sender, RoutedEventArgs e)
        {
            var preview = new PrintPreviewWindow(_invoice, _ctx) { Owner = _shell };
            preview.ShowDialog();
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
                _ctx.AuditRepo.Log("ExportPdf", "Invoice", _invoice.InvoiceNumber, $"Exported PDF ({_ctx.Settings.PaperSize}) to {dlg.FileName}");
                MessageBox.Show($"PDF saved to:\n{dlg.FileName}", "Export Complete", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                _ctx.Logger.LogError("ExportPdf", ex);
                MessageBox.Show($"PDF export failed: {ex.Message}", "Export Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OpenReturnPopup_Click(object sender, RoutedEventArgs e)
        {
            var cur = _ctx.Settings.CurrencySymbol;
            var existing = _ctx.InvoiceRepo.GetCreditNotesForInvoice(_invoice.InvoiceId)
                .Select(c => $"{c.CreditNoteNumber}  {cur}{c.Amount:0.00} — {c.Reason}")
                .ToList();

            var win = new Window
            {
                Title = $"Returns / Credit Notes — {_invoice.InvoiceNumber}",
                Width = 420,
                Height = 360,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = _shell,
                ResizeMode = ResizeMode.NoResize,
                Background = System.Windows.Media.Brushes.White
            };

            var root = new StackPanel { Margin = new Thickness(16) };
            root.Children.Add(new TextBlock { Text = "Issue Credit Note / Return", FontSize = 15, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 10) });
            root.Children.Add(new TextBlock { Text = "Amount", FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 3) });
            var amtBox = new TextBox { Margin = new Thickness(0, 0, 0, 8) };
            root.Children.Add(amtBox);
            root.Children.Add(new TextBlock { Text = "Reason *", FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 3) });
            var reasonBox = new TextBox { Margin = new Thickness(0, 0, 0, 10) };
            root.Children.Add(reasonBox);

            var list = new ListBox { Height = 100, ItemsSource = existing, Margin = new Thickness(0, 8, 0, 10) };
            var issueBtn = new Button { Content = "Issue Credit Note", Style = (Style)Application.Current.FindResource("PrimaryButton"), HorizontalAlignment = HorizontalAlignment.Left };
            issueBtn.Click += (s, args) =>
            {
                if (!decimal.TryParse(amtBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var amt) || amt <= 0m)
                {
                    MessageBox.Show("Enter a positive credit note amount.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (string.IsNullOrWhiteSpace(reasonBox.Text))
                {
                    MessageBox.Show("Enter a reason for the credit note / return.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                try
                {
                    var cn = _ctx.InvoiceRepo.IssueCreditNote(_invoice.InvoiceId, amt, reasonBox.Text);
                    RefreshView();
                    MessageBox.Show($"Issued {cn.CreditNoteNumber} for {cur}{cn.Amount:0.00}.", "Credit Note Issued", MessageBoxButton.OK, MessageBoxImage.Information);
                    win.Close();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "Credit Note Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };

            root.Children.Add(issueBtn);
            root.Children.Add(new TextBlock { Text = "Issued Credit Notes", FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 3) });
            root.Children.Add(list);
            win.Content = root;
            win.ShowDialog();
        }

        private string SelectedPayMode() =>
            (PayModeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString()
            ?? (string.IsNullOrWhiteSpace(_ctx.Settings.DefaultPaymentMode) ? "Cash" : _ctx.Settings.DefaultPaymentMode);

        private void MarkFullPaid_Click(object sender, RoutedEventArgs e)
        {
            if (_invoice.BalanceDue <= 0.009m) return;
            var refText = string.IsNullOrWhiteSpace(PayRefBox.Text) ? "Final balance settled" : PayRefBox.Text.Trim();
            RecordInstallment(_invoice.BalanceDue, refText);
        }

        private void MarkUnpaid_Click(object sender, RoutedEventArgs e)
        {
            if (_invoice.Payments != null && _invoice.Payments.Count > 1)
            {
                if (MessageBox.Show($"Remove all {_invoice.Payments.Count} recorded payment entries and mark this bill Unpaid (₹0.00)?", "Reset Payments", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                    return;
            }

            try
            {
                _ctx.PaymentRepo.SetInvoicePaidAmount(_invoice.InvoiceId, 0m, SelectedPayMode(), "Marked Unpaid");
                _invoice = _ctx.InvoiceRepo.GetById(_invoice.InvoiceId);
                PayRefBox.Clear();
                RefreshView();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Payment Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void AddPayment_Click(object sender, RoutedEventArgs e)
        {
            if (!decimal.TryParse(PayAmountBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var amt) || amt <= 0m)
            {
                MessageBox.Show("Enter a valid positive payment amount.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            RecordInstallment(amt, PayRefBox.Text);
        }

        private void RecordInstallment(decimal amount, string reference)
        {
            try
            {
                _ctx.PaymentRepo.RecordPayment(_invoice.InvoiceId, amount, SelectedPayMode(), reference);
                _invoice = _ctx.InvoiceRepo.GetById(_invoice.InvoiceId);
                PayRefBox.Clear();
                RefreshView();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Payment Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void DeletePaymentRow_Click(object sender, RoutedEventArgs e)
        {
            if (_invoice.Status == InvoiceStatus.Cancelled)
            {
                MessageBox.Show("Uncancel the bill before removing payment entries.", "Cancelled Bill", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!(sender is FrameworkElement fe) || !(fe.DataContext is PaymentRecord rec))
                return;

            var cur = _ctx.Settings.CurrencySymbol;
            if (MessageBox.Show($"Remove payment entry of {cur}{rec.Amount:0.00} ({rec.PaymentMode}) on {rec.DisplayDate}?", "Delete Payment Entry", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            try
            {
                _ctx.PaymentRepo.DeletePayment(rec.PaymentId);
                _invoice = _ctx.InvoiceRepo.GetById(_invoice.InvoiceId);
                RefreshView();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Delete Payment Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void CancelBill_Click(object sender, RoutedEventArgs e)
        {
            if (_invoice.Status == InvoiceStatus.Cancelled)
            {
                if (MessageBox.Show($"Uncancel and restore {_invoice.InvoiceNumber} back to Finalized?", "Confirm Uncancel", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;
                try
                {
                    _ctx.InvoiceRepo.UncancelInvoice(_invoice.InvoiceId, _ctx.Settings.EnableStockTracking);
                    _invoice = _ctx.InvoiceRepo.GetById(_invoice.InvoiceId);
                    RefreshView();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "Uncancel Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                return;
            }

            if (MessageBox.Show($"Cancel {_invoice.InvoiceNumber}? Finalized bill data stays archived, and stock (if tracked) will be restored.", "Confirm Cancellation", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;

            try
            {
                _ctx.InvoiceRepo.CancelInvoice(_invoice.InvoiceId, "Cancelled by operator", _ctx.Settings.EnableStockTracking);
                _invoice = _ctx.InvoiceRepo.GetById(_invoice.InvoiceId);
                RefreshView();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Cancellation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void DeleteBill_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show($"Permanently DELETE bill {_invoice.InvoiceNumber} ({_invoice.CustomerNameSnapshot})?\n\nThis removes the bill, its items, and payment records forever.", "Confirm Permanent Delete", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;

            try
            {
                _ctx.InvoiceRepo.DeleteInvoice(_invoice.InvoiceId, _ctx.Settings.EnableStockTracking);
                _shell.NavigateBillsHistorySearch(focusSearch: false);
                MessageBox.Show($"Bill {_invoice.InvoiceNumber} permanently deleted.", "Deleted", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Delete Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
