using System;
using System.Collections.Generic;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using MohitRkMotors.Billing.App.Printing;
using MohitRkMotors.Billing.App.Services;
using MohitRkMotors.Billing.Core.Models;
using MohitRkMotors.Billing.Core.Services;

namespace MohitRkMotors.Billing.App.Views
{
    public partial class AppStatusView : UserControl
    {
        private readonly AppContextService _ctx;

        public AppStatusView(AppContextService ctx)
        {
            _ctx = ctx;
            InitializeComponent();
            LoadInfo();
            LoadPrinters();
        }

        private void LoadInfo()
        {
            _ctx.ReloadSettings();
            var s = _ctx.Settings;
            var summary = _ctx.InvoiceRepo.GetDashboardSummary(s);

            BizNameText.Text = s.BusinessName;
            BizAddressText.Text = string.IsNullOrWhiteSpace(s.Address) ? "-" : s.Address;
            BizPhoneText.Text = string.IsNullOrWhiteSpace(s.Phone) ? "-" : s.Phone;
            BizGstinText.Text = $"{(string.IsNullOrWhiteSpace(s.GSTIN) ? "Not Configured" : s.GSTIN)}   |   {s.BusinessStateCodeAndName}";
            DefaultVariantText.Text = s.DefaultBillType == BillType.TaxInvoice ? "GST Tax Invoice (Pakka)" : "Kachha Bill / Estimate (Non-GST)";
            EstSeqText.Text = $"Prefix: {(string.IsNullOrWhiteSpace(s.InvoicePrefix) ? "(None)" : s.InvoicePrefix)}   |   Next #: {s.NextInvoiceSequence}";
            GstSeqText.Text = $"Prefix: {s.GstInvoicePrefix}   |   Next Seq: {s.NextGstInvoiceSequence}   |   FY Reset: {(s.ResetGstSequenceByFinancialYear ? "Yes" : "No")}";
            TaxPaperText.Text = $"Mode: {s.TaxMode}   |   Default GST: {s.DefaultTaxRate:0.##}%   |   SAC: {s.DefaultServiceSacCode}   |   Paper: {s.PaperSize}";
            DefaultPrinterText.Text = string.IsNullOrWhiteSpace(s.DefaultPrinter) ? "Windows Default Printer" : s.DefaultPrinter;

            DbStatusText.Text = summary.DatabaseHealthy ? "Database: Healthy (Connected Locally)" : "Database: Attention Needed";
            DbStatsText.Text = $"Total Active Bills: {summary.TotalInvoiceCount}   |   Catalogue Items: {summary.ActiveItemCount}   |   Latest Bill: {summary.LatestInvoiceNumber}";
            PendingStatsText.Text = $"Pending / Unpaid Bills: {summary.PendingInvoiceCount} bill(s)   |   Total Due: {s.CurrencySymbol}{summary.PendingTotalAmount:0.00}";
            BackupInfoText.Text = $"Last Backup: {summary.LastBackupStatus}";

            var fp = DeviceLockService.GetCurrentDeviceFingerprint();
            var code = DeviceLockService.FormatDeviceCode(fp);
            LicenseInfoText.Text = s.DeviceLockEnabled
                ? $"License: Single-Device Active   |   Device ID: {code}"
                : $"License: Standard   |   Device ID: {code}";
        }

        private void LoadPrinters()
        {
            TestPrinterCombo.Items.Clear();
            var queues = new List<string>();
            try
            {
                using (var server = new LocalPrintServer())
                {
                    foreach (var q in server.GetPrintQueues())
                    {
                        queues.Add(q.FullName);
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
                PrinterStatusText.Text = $"{queues.Count} printer(s) detected on this device.";
                var preferred = !string.IsNullOrWhiteSpace(_ctx.Settings.DefaultPrinter) && queues.Contains(_ctx.Settings.DefaultPrinter)
                    ? _ctx.Settings.DefaultPrinter
                    : queues[0];
                TestPrinterCombo.SelectedItem = preferred;
            }
        }

        private void TestPrintEstimate_Click(object sender, RoutedEventArgs e) => RunTestPrint(BillType.Estimate);
        private void TestPrintGst_Click(object sender, RoutedEventArgs e) => RunTestPrint(BillType.TaxInvoice);

        private void RunTestPrint(BillType billType)
        {
            var selectedPrinter = TestPrinterCombo.SelectedItem?.ToString();
            if (string.IsNullOrWhiteSpace(selectedPrinter))
            {
                MessageBox.Show("Please select a printer first.", "No Printer Selected", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var isGst = billType == BillType.TaxInvoice;
            var sample = new Invoice
            {
                InvoiceNumber = isGst ? "TEST-GST/0000" : "TEST-0000",
                InvoiceDate = DateTime.Now,
                CustomerNameSnapshot = "SAMPLE TEST CUSTOMER",
                CustomerPhoneSnapshot = "9999999999",
                VehicleNumberSnapshot = "RJ14TEST0001",
                VehicleNameSnapshot = "Sample Vehicle",
                PlaceOfSupply = _ctx.Settings.BusinessStateCodeAndName,
                BillType = billType,
                Status = InvoiceStatus.Final,
                Subtotal = 1000m,
                TaxTotal = isGst ? 180m : 0m,
                GrandTotal = isGst ? 1180m : 1000m,
                Notes = "TEST PRINT — NOT SAVED IN DATABASE",
                Items = new List<InvoiceItem>
                {
                    new InvoiceItem
                    {
                        DescriptionSnapshot = "Sample Service / Part",
                        HsnSacSnapshot = _ctx.Settings.DefaultServiceSacCode,
                        Quantity = 1,
                        Unit = "Job",
                        UnitPrice = 1000m,
                        TaxRate = isGst ? 18m : 0m,
                        TaxAmount = isGst ? 180m : 0m,
                        LineTotal = isGst ? 1180m : 1000m
                    }
                }
            };

            try
            {
                if (InvoiceDocumentBuilder.PrintInvoice(sample, _ctx.Settings, showDialog: false, overridePrinterName: selectedPrinter))
                    MessageBox.Show($"Sample test print sent to:\n{selectedPrinter}", "Test Print Sent", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Test print failed: {ex.Message}", "Printer Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
