using System;
using System.Collections.Generic;
using System.Globalization;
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
    public partial class SettingsView : UserControl
    {
        private readonly AppContextService _ctx;
        private readonly MainWindow _shell;
        private bool _isAdminUnlocked;

        public SettingsView(AppContextService ctx, MainWindow shell, bool adminUnlocked = false)
        {
            _ctx = ctx;
            _shell = shell;
            _isAdminUnlocked = adminUnlocked;
            InitializeComponent();
            StateCombo.ItemsSource = IndianStates.All;
            LoadPrinters();
            LoadSettings();
            LoadStatusPanel();
            ApplyAccessMode();
        }

        private void ApplyAccessMode()
        {
            var vis = _isAdminUnlocked ? Visibility.Visible : Visibility.Collapsed;
            BusinessGstTab.Visibility = vis;
            AdminStatusTab.Visibility = vis;
            AdminNumberingBorder.Visibility = vis;
            AdminFoldersBorder.Visibility = vis;

            if (!_isAdminUnlocked)
            {
                SettingsTabs.SelectedItem = BillingPrintTab;
            }
        }

        private void LoadPrinters()
        {
            PrinterCombo.Items.Clear();
            TestPrinterCombo.Items.Clear();
            PrinterCombo.Items.Add(string.Empty);

            var queues = new List<string>();
            try
            {
                using (var server = new LocalPrintServer())
                {
                    foreach (var q in server.GetPrintQueues())
                    {
                        queues.Add(q.FullName);
                        PrinterCombo.Items.Add(q.FullName);
                        TestPrinterCombo.Items.Add(q.FullName);
                    }
                }
            }
            catch { }

            if (queues.Count == 0)
            {
                PrinterStatusText.Text = "No local Windows printers detected.";
            }
            else
            {
                PrinterStatusText.Text = $"{queues.Count} printer(s) detected on this Windows device.";
                var preferred = !string.IsNullOrWhiteSpace(_ctx.Settings.DefaultPrinter) && queues.Contains(_ctx.Settings.DefaultPrinter)
                    ? _ctx.Settings.DefaultPrinter
                    : queues[0];
                TestPrinterCombo.SelectedItem = preferred;
            }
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
            StateCombo.Text = s.BusinessStateCodeAndName;
            DefaultSacBox.Text = s.DefaultServiceSacCode;
            LogoPathBox.Text = s.LogoPath;
            BankNameBox.Text = s.BankName;
            BankAccountBox.Text = s.BankAccountNumber;
            BankIfscBox.Text = s.BankIfsc;
            UpiIdBox.Text = s.UpiId;

            PrefixBox.Text = s.InvoicePrefix;
            NextSeqBox.Text = s.NextInvoiceSequence.ToString(CultureInfo.InvariantCulture);
            FyResetCheck.IsChecked = s.ResetSequenceByFinancialYear;
            GstPrefixBox.Text = s.GstInvoicePrefix;
            NextGstSeqBox.Text = s.NextGstInvoiceSequence.ToString(CultureInfo.InvariantCulture);
            GstFyResetCheck.IsChecked = s.ResetGstSequenceByFinancialYear;
            InsQuotePrefixBox.Text = s.InsuranceQuotationPrefix;
            NextInsQuoteSeqBox.Text = s.NextInsuranceQuotationSequence.ToString(CultureInfo.InvariantCulture);
            CurrencyBox.Text = s.CurrencySymbol;
            DateFormatBox.Text = s.DateFormat;
            DefaultTaxBox.Text = s.DefaultTaxRate.ToString("0.##", CultureInfo.InvariantCulture);
            TaxModeCombo.SelectedIndex = s.TaxMode == TaxMode.Inclusive ? 1 : 0;
            DiscountStageCombo.SelectedIndex = s.DiscountStage == DiscountStage.AfterTax ? 1 : 0;
            RoundRupeeCheck.IsChecked = s.RoundGrandTotalToNearestRupee;
            foreach (ComboBoxItem item in PaperSizeCombo.Items)
            {
                if (string.Equals(item.Tag?.ToString(), s.PaperSize.ToString(), StringComparison.Ordinal))
                {
                    PaperSizeCombo.SelectedItem = item;
                    break;
                }
            }
            if (PaperSizeCombo.SelectedIndex < 0) PaperSizeCombo.SelectedIndex = 1;
            OrientationCombo.SelectedIndex = s.PaperOrientation == PageOrientationOption.Landscape ? 1 : 0;
            PrinterCombo.Text = s.DefaultPrinter ?? string.Empty;
            PaymentTrackingCheck.IsChecked = s.EnablePaymentTracking;
            DefaultPaymentStatusCombo.SelectedIndex = string.Equals(s.DefaultPaymentStatus, "Full", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            foreach (ComboBoxItem item in DefaultPaymentModeCombo.Items)
            {
                if (string.Equals(item.Content?.ToString(), s.DefaultPaymentMode, StringComparison.OrdinalIgnoreCase))
                {
                    DefaultPaymentModeCombo.SelectedItem = item;
                    break;
                }
            }
            if (DefaultPaymentModeCombo.SelectedIndex < 0) DefaultPaymentModeCombo.SelectedIndex = 0;

            BackupFolderBox.Text = s.BackupFolder;
            PdfFolderBox.Text = s.PermanentPdfFolder;
            AutoPdfCheck.IsChecked = s.AutoSavePdfOnInvoiceSave;
            TermsBox.Text = s.TermsAndConditions;
            StockTrackingCheck.IsChecked = s.EnableStockTracking;
            AutoDailyBackupCheck.IsChecked = s.AutoDailyBackupEnabled;
            BackupRetentionBox.Text = s.AutoBackupRetentionCount.ToString(CultureInfo.InvariantCulture);

            DeviceLockCheck.IsChecked = s.DeviceLockEnabled;
            RequirePinCheck.IsChecked = s.RequireOperatorPin;
        }

        private void LoadStatusPanel()
        {
            var summary = _ctx.InvoiceRepo.GetDashboardSummary(_ctx.Settings);
            StatusDbHealthText.Text = summary.DatabaseHealthy
                ? "Database Status: Healthy (Connected Locally)"
                : "Database Status: Attention Needed";
            StatusDbHealthText.Foreground = summary.DatabaseHealthy
                ? System.Windows.Media.Brushes.DarkGreen
                : System.Windows.Media.Brushes.DarkRed;

            StatusDbPathText.Text = $"Database File: {_ctx.Paths.DatabasePath}";
            StatusStatsText.Text = $"Active Catalogue Items: {summary.ActiveItemCount}   |   Low-Stock Items: {summary.LowStockItemCount}   |   Latest Bill: {summary.LatestInvoiceNumber}";
            StatusBackupText.Text = $"Last Backup: {summary.LastBackupStatus}";

            var fp = DeviceLockService.GetCurrentDeviceFingerprint();
            var code = DeviceLockService.FormatDeviceCode(fp);
            var verified = DeviceLockService.VerifyDevice(_ctx.Settings.LicensedDeviceHash, fp);
            DeviceLockStatusText.Text = _ctx.Settings.DeviceLockEnabled
                ? (verified ? "Single-Device Lock: Active & Verified" : "Single-Device Lock: Not Bound to This Device")
                : "Single-Device Lock: Disabled";
            DeviceIdText.Text = $"Current Device ID: {code}";
        }

        private void BrowseLogo_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Image Files (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp" };
            if (dlg.ShowDialog() == true)
                LogoPathBox.Text = dlg.FileName;
        }

        private void RefreshPrinters_Click(object sender, RoutedEventArgs e)
        {
            LoadPrinters();
        }

        private void RebindDevice_Click(object sender, RoutedEventArgs e)
        {
            var fp = DeviceLockService.GetCurrentDeviceFingerprint();
            var code = DeviceLockService.FormatDeviceCode(fp);
            _ctx.Settings.LicensedDeviceHash = DeviceLockService.HashDeviceFingerprint(fp);
            _ctx.Settings.DeviceLockEnabled = true;
            DeviceLockCheck.IsChecked = true;
            _ctx.SettingsRepo.UpdateSetting(nameof(BusinessSettings.LicensedDeviceHash), _ctx.Settings.LicensedDeviceHash);
            _ctx.SettingsRepo.UpdateSetting(nameof(BusinessSettings.DeviceLockEnabled), bool.TrueString);
            _ctx.AuditRepo.Log("RebindDevice", "License", code, "Device license re-bound to current machine");
            LoadStatusPanel();
            MessageBox.Show($"Installation bound to current device:\n{code}", "Device Bound", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void TestPrintEstimate_Click(object sender, RoutedEventArgs e) => RunTestPrint(BillType.Estimate);

        private void TestPrintGst_Click(object sender, RoutedEventArgs e) => RunTestPrint(BillType.TaxInvoice);

        private void RunTestPrint(BillType billType)
        {
            var selectedPrinter = TestPrinterCombo.SelectedItem?.ToString();
            if (string.IsNullOrWhiteSpace(selectedPrinter))
            {
                MessageBox.Show("Please select a printer first (or check Windows printer setup).", "No Printer Selected", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var sample = BuildSampleInvoice(billType);
            try
            {
                if (InvoiceDocumentBuilder.PrintInvoice(sample, _ctx.Settings, showDialog: false, overridePrinterName: selectedPrinter))
                {
                    MessageBox.Show($"Sample {(billType == BillType.Estimate ? "Kachha Estimate" : "GST Tax Invoice")} sent to:\n{selectedPrinter}", "Test Print Sent", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                _ctx.Logger.LogError("TestPrint", ex);
                MessageBox.Show($"Test print failed: {ex.Message}", "Printer Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private Invoice BuildSampleInvoice(BillType billType)
        {
            var isGst = billType == BillType.TaxInvoice;
            var items = new List<InvoiceItem>
            {
                new InvoiceItem
                {
                    ItemCodeSnapshot = "OIL-5W30",
                    DescriptionSnapshot = "Sample Engine Oil 5W30 (4L)",
                    HsnSacSnapshot = "2710",
                    Quantity = 1,
                    Unit = "Can",
                    UnitPrice = 2000m,
                    TaxRate = isGst ? 18m : 0m,
                    TaxAmount = isGst ? 360m : 0m,
                    LineTotal = isGst ? 2360m : 2000m
                },
                new InvoiceItem
                {
                    ItemCodeSnapshot = "LAB-SVC",
                    DescriptionSnapshot = "Sample General Service & Inspection",
                    HsnSacSnapshot = _ctx.Settings.DefaultServiceSacCode,
                    Quantity = 1,
                    Unit = "Job",
                    UnitPrice = 1000m,
                    TaxRate = isGst ? 18m : 0m,
                    TaxAmount = isGst ? 180m : 0m,
                    LineTotal = isGst ? 1180m : 1000m
                }
            };

            return new Invoice
            {
                InvoiceNumber = isGst ? "TEST-GST/0000" : "TEST-0000",
                InvoiceDate = DateTime.Now,
                CustomerNameSnapshot = "SAMPLE TEST CUSTOMER",
                CustomerPhoneSnapshot = "9999999999",
                CustomerAddressSnapshot = "Jaipur, Rajasthan",
                CustomerGstinSnapshot = isGst ? "08AAAAA0000A1Z5" : string.Empty,
                VehicleNumberSnapshot = "RJ14TEST0001",
                VehicleNameSnapshot = "Sample Vehicle",
                KilometersSnapshot = "25000",
                PlaceOfSupply = _ctx.Settings.BusinessStateCodeAndName,
                IsInterState = false,
                BillType = billType,
                Status = InvoiceStatus.Final,
                Subtotal = 3000m,
                TaxTotal = isGst ? 540m : 0m,
                GrandTotal = isGst ? 3540m : 3000m,
                Notes = "TEST PRINT — NOT SAVED IN DATABASE",
                Items = items
            };
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            if (!decimal.TryParse(DefaultTaxBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var defaultTax) || defaultTax < 0 || defaultTax > 100)
            {
                MessageBox.Show("Default tax rate must be between 0 and 100.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var s = _ctx.Settings;

            if (_isAdminUnlocked)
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
                if (!int.TryParse(NextInsQuoteSeqBox.Text, out var nextInsSeq) || nextInsSeq < 1)
                {
                    MessageBox.Show("Next insurance quotation sequence must be a positive integer.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (!int.TryParse(BackupRetentionBox.Text, out var retention) || retention < 1)
                {
                    MessageBox.Show("Backup retention count must be at least 1.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                var gstin = GstinBox.Text?.Trim().ToUpperInvariant() ?? string.Empty;
                if (!string.IsNullOrEmpty(gstin) && !IndianStates.IsValidGstinFormat(gstin))
                {
                    var proceed = MessageBox.Show(
                        "The Business GSTIN does not match standard 15-character GSTIN format (e.g. 08AAAAA0000A1Z5). Save anyway?",
                        "GSTIN Format Check",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning);
                    if (proceed != MessageBoxResult.Yes) return;
                }

                s.BusinessName = string.IsNullOrWhiteSpace(BusinessNameBox.Text) ? "R. K. Motors" : BusinessNameBox.Text.Trim();
                s.BusinessTagline = TaglineBox.Text?.Trim() ?? string.Empty;
                s.InvocationText = InvocationBox.Text?.Trim() ?? string.Empty;
                s.LeftContactName = LeftContactNameBox.Text?.Trim() ?? string.Empty;
                s.LeftContactPhone = LeftContactPhoneBox.Text?.Trim() ?? string.Empty;
                s.RightContactName = RightContactNameBox.Text?.Trim() ?? string.Empty;
                s.RightContactPhone = RightContactPhoneBox.Text?.Trim() ?? string.Empty;
                s.Phone = PhoneBox.Text?.Trim() ?? string.Empty;
                s.Email = EmailBox.Text?.Trim() ?? string.Empty;
                s.Address = AddressBox.Text?.Trim() ?? string.Empty;
                s.GSTIN = gstin;
                s.BusinessStateCodeAndName = string.IsNullOrWhiteSpace(StateCombo.Text) ? "08-Rajasthan" : StateCombo.Text.Trim();
                s.DefaultServiceSacCode = string.IsNullOrWhiteSpace(DefaultSacBox.Text) ? "9987" : DefaultSacBox.Text.Trim();
                s.LogoPath = LogoPathBox.Text?.Trim() ?? string.Empty;
                s.BankName = BankNameBox.Text?.Trim() ?? string.Empty;
                s.BankAccountNumber = BankAccountBox.Text?.Trim() ?? string.Empty;
                s.BankIfsc = BankIfscBox.Text?.Trim().ToUpperInvariant() ?? string.Empty;
                s.UpiId = UpiIdBox.Text?.Trim() ?? string.Empty;

                s.InvoicePrefix = PrefixBox.Text?.Trim().ToUpperInvariant() ?? string.Empty;
                s.NextInvoiceSequence = nextSeq;
                s.ResetSequenceByFinancialYear = FyResetCheck.IsChecked == true;
                s.GstInvoicePrefix = string.IsNullOrWhiteSpace(GstPrefixBox.Text) ? "RKM" : GstPrefixBox.Text.Trim().ToUpperInvariant();
                s.NextGstInvoiceSequence = nextGstSeq;
                s.ResetGstSequenceByFinancialYear = GstFyResetCheck.IsChecked == true;
                s.InsuranceQuotationPrefix = InsQuotePrefixBox.Text?.Trim().ToUpperInvariant() ?? string.Empty;
                s.NextInsuranceQuotationSequence = nextInsSeq;

                s.BackupFolder = BackupFolderBox.Text?.Trim() ?? _ctx.Paths.DefaultBackupDirectory;
                s.PermanentPdfFolder = PdfFolderBox.Text?.Trim() ?? _ctx.Paths.DefaultPdfDirectory;
                s.AutoSavePdfOnInvoiceSave = AutoPdfCheck.IsChecked == true;
                s.TermsAndConditions = TermsBox.Text?.Trim() ?? string.Empty;
                s.EnableStockTracking = StockTrackingCheck.IsChecked == true;
                s.AutoDailyBackupEnabled = AutoDailyBackupCheck.IsChecked == true;
                s.AutoBackupRetentionCount = retention;

                s.DeviceLockEnabled = DeviceLockCheck.IsChecked == true;
                if (!string.IsNullOrEmpty(NewAdminPwdBox.Password))
                {
                    if (NewAdminPwdBox.Password.Length < 4)
                    {
                        MessageBox.Show("Admin Password must be at least 4 characters.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                    s.AdminPasswordHash = SecurityHelper.HashSecret(NewAdminPwdBox.Password);
                    NewAdminPwdBox.Clear();
                }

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
            }

            // Open Billing, Tax, Payment & Printer settings (available to all users)
            s.DefaultBillType = DefaultBillTypeCombo.SelectedIndex == 1 ? BillType.TaxInvoice : BillType.Estimate;
            s.CurrencySymbol = string.IsNullOrWhiteSpace(CurrencyBox.Text) ? "₹" : CurrencyBox.Text.Trim();
            s.DateFormat = string.IsNullOrWhiteSpace(DateFormatBox.Text) ? "dd-MM-yyyy" : DateFormatBox.Text.Trim();
            s.DefaultTaxRate = defaultTax;
            s.TaxMode = TaxModeCombo.SelectedIndex == 1 ? TaxMode.Inclusive : TaxMode.Exclusive;
            s.DiscountStage = DiscountStageCombo.SelectedIndex == 1 ? DiscountStage.AfterTax : DiscountStage.BeforeTax;
            s.RoundGrandTotalToNearestRupee = RoundRupeeCheck.IsChecked == true;
            var paperTag = (PaperSizeCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            s.PaperSize = Enum.TryParse<PaperSizeOption>(paperTag, out var parsedPaper) ? parsedPaper : PaperSizeOption.A4;
            s.PaperOrientation = OrientationCombo.SelectedIndex == 1 ? PageOrientationOption.Landscape : PageOrientationOption.Portrait;
            s.DefaultPrinter = PrinterCombo.Text?.Trim() ?? string.Empty;
            s.EnablePaymentTracking = PaymentTrackingCheck.IsChecked == true;
            s.DefaultPaymentStatus = (DefaultPaymentStatusCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Unpaid";
            s.DefaultPaymentMode = (DefaultPaymentModeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Cash";

            _ctx.SettingsRepo.Save(s);
            _ctx.AuditRepo.Log("UpdateSettings", "AppSettings", "Settings", _isAdminUnlocked ? "Updated business, GST, security & print settings" : "Updated billing, tax & printer settings");
            _shell.RefreshShellHeader();
            LoadStatusPanel();
            _shell.SetStatus("Settings saved successfully");
            MessageBox.Show("Settings saved.", "Settings", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
