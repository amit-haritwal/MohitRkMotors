using System;
using System.Globalization;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using MohitRkMotors.Billing.App.Services;
using MohitRkMotors.Billing.Core.Models;
using MohitRkMotors.Billing.Core.Services;

namespace MohitRkMotors.Billing.App.Views
{
    public partial class SettingsView : UserControl
    {
        private readonly AppContextService _ctx;
        private readonly MainWindow _shell;

        public SettingsView(AppContextService ctx, MainWindow shell)
        {
            _ctx = ctx;
            _shell = shell;
            InitializeComponent();
            LoadPrinters();
            LoadSettings();
        }

        private void LoadPrinters()
        {
            PrinterCombo.Items.Add(string.Empty);
            try
            {
                using (var server = new LocalPrintServer())
                {
                    foreach (var q in server.GetPrintQueues())
                    {
                        PrinterCombo.Items.Add(q.FullName);
                    }
                }
            }
            catch { }
        }

        private void LoadSettings()
        {
            _ctx.ReloadSettings();
            var s = _ctx.Settings;

            BusinessNameBox.Text = s.BusinessName;
            TaglineBox.Text = s.BusinessTagline;
            InvocationBox.Text = s.InvocationText;
            DefaultBillTypeCombo.SelectedIndex = s.DefaultBillType == BillType.TaxInvoice ? 1 : 0;
            LeftContactNameBox.Text = s.LeftContactName;
            LeftContactPhoneBox.Text = s.LeftContactPhone;
            RightContactNameBox.Text = s.RightContactName;
            RightContactPhoneBox.Text = s.RightContactPhone;
            PhoneBox.Text = s.Phone;
            EmailBox.Text = s.Email;
            AddressBox.Text = s.Address;
            GstinBox.Text = s.GSTIN;
            StateBox.Text = s.BusinessStateCodeAndName;
            DefaultSacBox.Text = s.DefaultServiceSacCode;
            LogoPathBox.Text = s.LogoPath;

            PrefixBox.Text = s.InvoicePrefix;
            NextSeqBox.Text = s.NextInvoiceSequence.ToString(CultureInfo.InvariantCulture);
            FyResetCheck.IsChecked = s.ResetSequenceByFinancialYear;
            GstPrefixBox.Text = s.GstInvoicePrefix;
            NextGstSeqBox.Text = s.NextGstInvoiceSequence.ToString(CultureInfo.InvariantCulture);
            GstFyResetCheck.IsChecked = s.ResetGstSequenceByFinancialYear;
            CurrencyBox.Text = s.CurrencySymbol;
            DateFormatBox.Text = s.DateFormat;
            DefaultTaxBox.Text = s.DefaultTaxRate.ToString("0.##", CultureInfo.InvariantCulture);
            TaxModeCombo.SelectedIndex = s.TaxMode == TaxMode.Inclusive ? 1 : 0;
            DiscountStageCombo.SelectedIndex = s.DiscountStage == DiscountStage.AfterTax ? 1 : 0;
            RoundRupeeCheck.IsChecked = s.RoundGrandTotalToNearestRupee;
            PaperSizeCombo.SelectedIndex = (int)s.PaperSize;
            PrinterCombo.Text = s.DefaultPrinter ?? string.Empty;
            PaymentTrackingCheck.IsChecked = s.EnablePaymentTracking;

            BackupFolderBox.Text = s.BackupFolder;
            PdfFolderBox.Text = s.PermanentPdfFolder;
            AutoPdfCheck.IsChecked = s.AutoSavePdfOnInvoiceSave;
            TermsBox.Text = s.TermsAndConditions;
            StockTrackingCheck.IsChecked = s.EnableStockTracking;
            AutoDailyBackupCheck.IsChecked = s.AutoDailyBackupEnabled;
            BackupRetentionBox.Text = s.AutoBackupRetentionCount.ToString(CultureInfo.InvariantCulture);
            RequirePinCheck.IsChecked = s.RequireOperatorPin;
        }

        private void BrowseLogo_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Image Files (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp" };
            if (dlg.ShowDialog() == true)
                LogoPathBox.Text = dlg.FileName;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            if (!int.TryParse(NextSeqBox.Text, out var nextSeq) || nextSeq < 1)
            {
                MessageBox.Show("Next estimate sequence must be a positive integer.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!int.TryParse(NextGstSeqBox.Text, out var nextGstSeq) || nextGstSeq < 1)
            {
                MessageBox.Show("Next GST invoice sequence must be a positive integer.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!int.TryParse(BackupRetentionBox.Text, out var retention) || retention < 1)
            {
                MessageBox.Show("Backup retention count must be at least 1.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!decimal.TryParse(DefaultTaxBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var defaultTax) || defaultTax < 0 || defaultTax > 100)
            {
                MessageBox.Show("Default tax rate must be between 0 and 100.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var s = _ctx.Settings;
            s.BusinessName = string.IsNullOrWhiteSpace(BusinessNameBox.Text) ? "R. K. Motors" : BusinessNameBox.Text.Trim();
            s.BusinessTagline = TaglineBox.Text?.Trim() ?? string.Empty;
            s.InvocationText = InvocationBox.Text?.Trim() ?? string.Empty;
            s.DefaultBillType = DefaultBillTypeCombo.SelectedIndex == 1 ? BillType.TaxInvoice : BillType.Estimate;
            s.LeftContactName = LeftContactNameBox.Text?.Trim() ?? string.Empty;
            s.LeftContactPhone = LeftContactPhoneBox.Text?.Trim() ?? string.Empty;
            s.RightContactName = RightContactNameBox.Text?.Trim() ?? string.Empty;
            s.RightContactPhone = RightContactPhoneBox.Text?.Trim() ?? string.Empty;
            s.Phone = PhoneBox.Text?.Trim() ?? string.Empty;
            s.Email = EmailBox.Text?.Trim() ?? string.Empty;
            s.Address = AddressBox.Text?.Trim() ?? string.Empty;
            s.GSTIN = GstinBox.Text?.Trim() ?? string.Empty;
            s.BusinessStateCodeAndName = string.IsNullOrWhiteSpace(StateBox.Text) ? "08-Rajasthan" : StateBox.Text.Trim();
            s.DefaultServiceSacCode = string.IsNullOrWhiteSpace(DefaultSacBox.Text) ? "9987" : DefaultSacBox.Text.Trim();
            s.LogoPath = LogoPathBox.Text?.Trim() ?? string.Empty;

            s.InvoicePrefix = PrefixBox.Text?.Trim().ToUpperInvariant() ?? string.Empty;
            s.NextInvoiceSequence = nextSeq;
            s.ResetSequenceByFinancialYear = FyResetCheck.IsChecked == true;
            s.GstInvoicePrefix = string.IsNullOrWhiteSpace(GstPrefixBox.Text) ? "RKM" : GstPrefixBox.Text.Trim().ToUpperInvariant();
            s.NextGstInvoiceSequence = nextGstSeq;
            s.ResetGstSequenceByFinancialYear = GstFyResetCheck.IsChecked == true;
            s.CurrencySymbol = string.IsNullOrWhiteSpace(CurrencyBox.Text) ? "₹" : CurrencyBox.Text.Trim();
            s.DateFormat = string.IsNullOrWhiteSpace(DateFormatBox.Text) ? "dd-MM-yyyy" : DateFormatBox.Text.Trim();
            s.DefaultTaxRate = defaultTax;
            s.TaxMode = TaxModeCombo.SelectedIndex == 1 ? TaxMode.Inclusive : TaxMode.Exclusive;
            s.DiscountStage = DiscountStageCombo.SelectedIndex == 1 ? DiscountStage.AfterTax : DiscountStage.BeforeTax;
            s.RoundGrandTotalToNearestRupee = RoundRupeeCheck.IsChecked == true;
            s.PaperSize = (PaperSizeOption)Math.Max(0, PaperSizeCombo.SelectedIndex);
            s.DefaultPrinter = PrinterCombo.Text?.Trim() ?? string.Empty;
            s.EnablePaymentTracking = PaymentTrackingCheck.IsChecked == true;

            s.BackupFolder = BackupFolderBox.Text?.Trim() ?? _ctx.Paths.DefaultBackupDirectory;
            s.PermanentPdfFolder = PdfFolderBox.Text?.Trim() ?? _ctx.Paths.DefaultPdfDirectory;
            s.AutoSavePdfOnInvoiceSave = AutoPdfCheck.IsChecked == true;
            s.TermsAndConditions = TermsBox.Text?.Trim() ?? string.Empty;
            s.EnableStockTracking = StockTrackingCheck.IsChecked == true;
            s.AutoDailyBackupEnabled = AutoDailyBackupCheck.IsChecked == true;
            s.AutoBackupRetentionCount = retention;

            var requirePin = RequirePinCheck.IsChecked == true;
            if (!string.IsNullOrEmpty(NewPinBox.Password))
            {
                s.OperatorPinHash = SecurityHelper.HashSecret(NewPinBox.Password);
                NewPinBox.Clear();
            }
            if (requirePin && string.IsNullOrWhiteSpace(s.OperatorPinHash))
            {
                MessageBox.Show("Please enter a PIN/password before enabling Operator PIN lock.", "PIN Required", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            s.RequireOperatorPin = requirePin;

            _ctx.SettingsRepo.Save(s);
            _ctx.AuditRepo.Log("UpdateSettings", "AppSettings", "Settings", "Updated business & print settings");
            _shell.RefreshShellHeader();
            _shell.SetStatus("Settings saved successfully");
            MessageBox.Show("Settings saved.", "Settings", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
