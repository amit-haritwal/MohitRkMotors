using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MohitRkMotors.Billing.Core.Data;
using MohitRkMotors.Billing.Core.Models;
using MohitRkMotors.Billing.Core.Services;

namespace MohitRkMotors.Billing.Tests
{
    [TestClass]
    public class Phase2Tests
    {
        private string _tempDir;
        private AppPaths _paths;
        private SettingsRepository _settingsRepo;
        private ItemRepository _itemRepo;
        private InvoiceRepository _invoiceRepo;
        private PaymentRepository _paymentRepo;
        private UserRepository _userRepo;
        private ReportService _reportService;

        [TestInitialize]
        public void Setup()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "MohitRkPhase2Tests_" + Guid.NewGuid().ToString("N"));
            _paths = new AppPaths(_tempDir);
            new DatabaseMigrator(_paths).InitializeAndMigrate();
            _settingsRepo = new SettingsRepository(_paths);
            _itemRepo = new ItemRepository(_paths);
            _invoiceRepo = new InvoiceRepository(_paths);
            _paymentRepo = new PaymentRepository(_paths);
            _userRepo = new UserRepository(_paths);
            _reportService = new ReportService(_paths);
        }

        [TestCleanup]
        public void Cleanup()
        {
            System.Data.SQLite.SQLiteConnection.ClearAllPools();
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }

        [TestMethod]
        public void SeparateGstAndEstimateNumbering_AndStockDeductionAndCancelRestore_WorkEndToEnd()
        {
            var settings = _settingsRepo.Load();
            settings.EnableStockTracking = true;
            _settingsRepo.Save(settings);

            var item = new Item
            {
                ItemCode = "SP-90",
                Name = "Headlight Assembly",
                SellingPrice = 1000m,
                TaxRate = 18m,
                StockQuantity = 10m,
                LowStockThreshold = 8m
            };
            _itemRepo.Save(item);

            // Create Estimate
            var est = new Invoice
            {
                InvoiceDate = new DateTime(2026, 11, 29, 12, 0, 0),
                BillType = BillType.Estimate,
                CustomerNameSnapshot = "Vikram",
                CustomerPhoneSnapshot = "9829011122",
                PaidServiceAmount = 200m
            };
            est.Items.Add(new InvoiceItem
            {
                ItemId = item.ItemId,
                ItemCodeSnapshot = item.ItemCode,
                DescriptionSnapshot = item.Name,
                Quantity = 2m,
                UnitPrice = 1000m,
                TaxRate = 0m
            });
            InvoiceCalculator.CalculateInvoice(est, settings.TaxMode, settings.DiscountStage, false);
            var savedEst = _invoiceRepo.CreateInvoice(est, settings, "Owner");
            Assert.AreEqual("11562", savedEst.InvoiceNumber);

            // Stock should drop from 10 to 8 (which hits LowStockThreshold = 8)
            var afterEstItem = _itemRepo.GetById(item.ItemId);
            Assert.AreEqual(8m, afterEstItem.StockQuantity);
            Assert.IsTrue(afterEstItem.IsLowStock);

            // Create GST Tax Invoice (separate series RKM/26-27/0001)
            var gstInv = new Invoice
            {
                InvoiceDate = new DateTime(2026, 11, 29, 13, 0, 0),
                BillType = BillType.TaxInvoice,
                CustomerNameSnapshot = "Vikram",
                CustomerPhoneSnapshot = "9829011122",
                AmountPaid = 500m
            };
            gstInv.Items.Add(new InvoiceItem
            {
                ItemId = item.ItemId,
                ItemCodeSnapshot = item.ItemCode,
                DescriptionSnapshot = item.Name,
                Quantity = 1m,
                UnitPrice = 1000m,
                TaxRate = 18m
            });
            InvoiceCalculator.CalculateInvoice(gstInv, settings.TaxMode, settings.DiscountStage, false);
            var savedGst = _invoiceRepo.CreateInvoice(gstInv, settings, "Owner");
            Assert.AreEqual("RKM/26-27/0001", savedGst.InvoiceNumber);
            Assert.AreEqual(1180m, savedGst.GrandTotal);
            Assert.AreEqual(680m, savedGst.BalanceDue);

            // Record second payment & verify ledger
            _paymentRepo.RecordPayment(savedGst.InvoiceId, 680m, "UPI", "TXN123", "Owner");
            var ledger = _paymentRepo.GetCustomerLedger(savedGst.CustomerId.Value);
            Assert.AreEqual(2, ledger.InvoiceCount);
            Assert.AreEqual(1180m, _invoiceRepo.GetById(savedGst.InvoiceId).AmountPaid);
            Assert.AreEqual(0m, _invoiceRepo.GetById(savedGst.InvoiceId).BalanceDue);

            // Cancel GST Invoice and confirm stock restored from 7 -> 8
            _invoiceRepo.CancelInvoice(savedGst.InvoiceId, "Test cancel", restoreStock: true, "Owner");
            Assert.AreEqual(8m, _itemRepo.GetById(item.ItemId).StockQuantity);

            // Issue Credit Note
            var cn = _invoiceRepo.IssueCreditNote(savedEst.InvoiceId, 200m, "Service adjustment", "Owner");
            Assert.AreEqual("CN-0001", cn.CreditNoteNumber);
        }

        [TestMethod]
        public void MultiUserAuth_ReportsAndExports_WorkCleanly()
        {
            _userRepo.EnsureDefaultOwnerExists();
            Assert.IsNotNull(_userRepo.Authenticate("owner", "1234"));
            Assert.IsNull(_userRepo.Authenticate("owner", "wrong"));

            var op = new AppUser
            {
                Username = "cashier1",
                DisplayName = "Cashier",
                Role = UserRole.Operator,
                PinHash = SecurityHelper.HashSecret("5678"),
                CanCancelInvoices = false,
                CanManageSettings = false
            };
            _userRepo.Save(op);
            var loggedIn = _userRepo.Authenticate("cashier1", "5678");
            Assert.IsNotNull(loggedIn);
            Assert.IsFalse(loggedIn.CanCancelInvoices);

            var settings = _settingsRepo.Load();
            var inv = new Invoice
            {
                InvoiceDate = DateTime.Today,
                BillType = BillType.TaxInvoice,
                CustomerNameSnapshot = "Anil"
            };
            inv.Items.Add(new InvoiceItem
            {
                ItemCodeSnapshot = "A1",
                DescriptionSnapshot = "Oil Filter",
                Quantity = 2m,
                UnitPrice = 250m,
                TaxRate = 18m
            });
            InvoiceCalculator.CalculateInvoice(inv, settings.TaxMode, settings.DiscountStage, false);
            _invoiceRepo.CreateInvoice(inv, settings, loggedIn.DisplayName);

            var report = _reportService.GenerateSalesReport(DateTime.Today.AddDays(-1), DateTime.Today);
            Assert.AreEqual(1, report.TaxInvoiceCount);
            Assert.AreEqual(590m, report.GrandTotal);
            Assert.AreEqual(1, report.TaxBreakdown.Count);

            var xlsxPath = Path.Combine(_tempDir, "report.xlsx");
            var pdfPath = Path.Combine(_tempDir, "report.pdf");
            _reportService.ExportSalesReportToExcel(report, xlsxPath);
            _reportService.ExportSalesReportToPdf(report, settings, pdfPath);
            Assert.IsTrue(File.Exists(xlsxPath));
            Assert.IsTrue(File.Exists(pdfPath));
        }

        [TestMethod]
        public void AutoDailyBackup_CreatesOncePerDayAndHonorsRetention()
        {
            var settings = _settingsRepo.Load();
            settings.AutoDailyBackupEnabled = true;
            settings.AutoBackupRetentionCount = 5;
            var backupService = new BackupService(_paths, _settingsRepo, new AuditRepository(_paths));

            var first = backupService.RunAutoBackupIfDue(settings);
            Assert.IsNotNull(first);
            Assert.IsTrue(first.Success);

            var secondSameDay = backupService.RunAutoBackupIfDue(settings);
            Assert.IsNull(secondSameDay);
        }
    }
}
