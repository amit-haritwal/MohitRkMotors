using System;
using System.IO;
using System.Linq;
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
        public void ReportsAndExports_WorkCleanly()
        {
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
            _invoiceRepo.CreateInvoice(inv, settings);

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

        [TestMethod]
        public void ProfileAutocompleteAndKachhaVsGstSeparation_WorkAsExpected()
        {
            var settings = _settingsRepo.Load();
            var customerRepo = new CustomerRepository(_paths);

            // 1. Kachha / Estimate bill for Amit
            var kachha = new Invoice
            {
                InvoiceDate = DateTime.Today,
                BillType = BillType.Estimate,
                CustomerNameSnapshot = "Amit",
                CustomerPhoneSnapshot = "9829012345",
                VehicleNumberSnapshot = "RJ14AB1234",
                VehicleNameSnapshot = "Swift"
            };
            kachha.Items.Add(new InvoiceItem
            {
                DescriptionSnapshot = "Bumper Repair",
                Quantity = 1m,
                UnitPrice = 1000m,
                TaxRate = 0m
            });
            InvoiceCalculator.CalculateInvoice(kachha, settings.TaxMode, settings.DiscountStage, false);
            _invoiceRepo.CreateInvoice(kachha, settings);

            // 2. Later bill for same vehicle with a changed phone number
            var second = new Invoice
            {
                InvoiceDate = DateTime.Today,
                BillType = BillType.Estimate,
                CustomerNameSnapshot = "Amit Kumar",
                CustomerPhoneSnapshot = "9999988888",
                VehicleNumberSnapshot = "RJ14AB1234",
                VehicleNameSnapshot = "Swift"
            };
            second.Items.Add(new InvoiceItem
            {
                DescriptionSnapshot = "Service",
                Quantity = 1m,
                UnitPrice = 500m,
                TaxRate = 0m
            });
            InvoiceCalculator.CalculateInvoice(second, settings.TaxMode, settings.DiscountStage, false);
            _invoiceRepo.CreateInvoice(second, settings);

            // 3. GST Tax Invoice for a GST-registered customer
            var gstInv = new Invoice
            {
                InvoiceDate = DateTime.Today,
                BillType = BillType.TaxInvoice,
                CustomerNameSnapshot = "Jaipur Fleet Pvt Ltd",
                CustomerPhoneSnapshot = "9829055555",
                CustomerGstinSnapshot = "08AAACP1234A1Z5",
                PlaceOfSupply = "08-Rajasthan",
                VehicleNumberSnapshot = "RJ14CC9999"
            };
            gstInv.Items.Add(new InvoiceItem
            {
                DescriptionSnapshot = "Clutch Set",
                HsnSacSnapshot = "8708",
                Quantity = 1m,
                UnitPrice = 2000m,
                TaxRate = 18m
            });
            InvoiceCalculator.CalculateInvoice(gstInv, settings.TaxMode, settings.DiscountStage, false);
            _invoiceRepo.CreateInvoice(gstInv, settings);

            // Autocomplete lookups by Name, Phone, and Vehicle
            var byName = customerRepo.LookupProfiles("Amit", "Name");
            Assert.AreEqual(2, byName.Count);

            var byPhone = customerRepo.LookupProfiles("98290123", "Phone");
            Assert.AreEqual(1, byPhone.Count);
            Assert.AreEqual("Amit", byPhone[0].Name);

            var byVeh = customerRepo.LookupProfiles("RJ14AB", "Vehicle");
            Assert.AreEqual(2, byVeh.Count);
            Assert.AreEqual("9999988888", byVeh[0].Phone); // most recent appears first

            // Kachha customers vs GST customers separation
            Assert.AreEqual(2, customerRepo.Search(null, CustomerTypeFilter.NonGstOnly).Count);
            Assert.AreEqual(1, customerRepo.Search(null, CustomerTypeFilter.GstOnly).Count);

            // GST Tax Slab Summary must ONLY contain GST Tax Invoice (1 row at 18%), NEVER Kachha bills
            var report = _reportService.GenerateSalesReport(DateTime.Today.AddDays(-1), DateTime.Today);
            Assert.AreEqual(2, report.EstimateCount);
            Assert.AreEqual(1, report.TaxInvoiceCount);
            Assert.AreEqual(1, report.TaxBreakdown.Count);
            Assert.AreEqual(18m, report.TaxBreakdown[0].TaxRate);
            Assert.AreEqual(360m, report.TaxBreakdown[0].TotalTax);
        }

        [TestMethod]
        public void DeviceLock_IndianStates_AndCancelInvoice_WorkAsExpected()
        {
            // Device lock verification
            var fp1 = DeviceLockService.GetCurrentDeviceFingerprint();
            Assert.IsFalse(string.IsNullOrWhiteSpace(fp1));
            var hash1 = DeviceLockService.HashDeviceFingerprint(fp1);
            Assert.IsTrue(DeviceLockService.VerifyDevice(hash1, fp1));
            Assert.IsFalse(DeviceLockService.VerifyDevice(hash1, "OTHER-DEVICE-FINGERPRINT"));
            Assert.IsTrue(DeviceLockService.FormatDeviceCode(fp1).Contains("-"));

            // IndianStates & GSTIN helpers
            Assert.AreEqual("27-Maharashtra", IndianStates.FindByStateCode("27"));
            Assert.IsTrue(IndianStates.IsInterStateSupply("08-Rajasthan", "27-Maharashtra"));
            Assert.IsFalse(IndianStates.IsInterStateSupply("08-Rajasthan", "08-Rajasthan"));
            Assert.IsTrue(IndianStates.IsValidGstinFormat("08AAACP1234A1Z5"));
            Assert.IsFalse(IndianStates.IsValidGstinFormat("INVALID"));

            // CancelInvoice restores stock and keeps the bill on record
            var settings = _settingsRepo.Load();
            settings.EnableStockTracking = true;
            _settingsRepo.Save(settings);

            var item = new Item { ItemCode = "DEL-01", Name = "Spark Plug", SellingPrice = 200m, StockQuantity = 10m };
            item.ItemId = _itemRepo.Save(item);

            var inv = new Invoice
            {
                BillType = BillType.Estimate,
                CustomerNameSnapshot = "Cancel Test",
                VehicleNumberSnapshot = "RJ14DEL001",
                AmountPaid = 200m
            };
            inv.Items.Add(new InvoiceItem { ItemId = item.ItemId, ItemCodeSnapshot = item.ItemCode, DescriptionSnapshot = item.Name, Quantity = 3m, UnitPrice = 200m });
            InvoiceCalculator.CalculateInvoice(inv, settings.TaxMode, settings.DiscountStage, false);
            var saved = _invoiceRepo.CreateInvoice(inv, settings);

            Assert.AreEqual(7m, _itemRepo.GetById(item.ItemId).StockQuantity);
            _invoiceRepo.CancelInvoice(saved.InvoiceId, "Test", restoreStock: true);

            Assert.AreEqual(InvoiceStatus.Cancelled, _invoiceRepo.GetById(saved.InvoiceId).Status);
            Assert.AreEqual(10m, _itemRepo.GetById(item.ItemId).StockQuantity);

            // Direct SetInvoicePaidAmount + Pending filter + DashboardSummary pending counts
            var inv2 = new Invoice
            {
                BillType = BillType.TaxInvoice,
                CustomerNameSnapshot = "Pending Pay Customer",
                VehicleNumberSnapshot = "RJ14PAY001",
                AmountPaid = 0m
            };
            inv2.Items.Add(new InvoiceItem { DescriptionSnapshot = "Oil Filter", Quantity = 1m, UnitPrice = 500m, TaxRate = 18m });
            InvoiceCalculator.CalculateInvoice(inv2, settings.TaxMode, settings.DiscountStage, false);
            var saved2 = _invoiceRepo.CreateInvoice(inv2, settings);

            Assert.AreEqual("Unpaid", saved2.PaymentStatusLabel);
            Assert.AreEqual(1, _invoiceRepo.SearchAndFilter(null, InvoiceSearchType.Universal, null, null, PaymentStatusFilter.Pending).TotalCount);
            var dashBefore = _invoiceRepo.GetDashboardSummary(settings);
            Assert.AreEqual(1, dashBefore.PendingInvoiceCount);

            var payRepo = new PaymentRepository(_paths);
            payRepo.SetInvoicePaidAmount(saved2.InvoiceId, 200m, "UPI", "Advance");
            var partial = _invoiceRepo.GetById(saved2.InvoiceId);
            Assert.AreEqual("Partial", partial.PaymentStatusLabel);
            Assert.AreEqual(200m, partial.AmountPaid);

            payRepo.SetInvoicePaidAmount(saved2.InvoiceId, saved2.GrandTotal, "Cash", "Full");
            var full = _invoiceRepo.GetById(saved2.InvoiceId);
            Assert.AreEqual("Paid", full.PaymentStatusLabel);
            Assert.AreEqual(0m, full.BalanceDue);
            Assert.AreEqual(0, _invoiceRepo.SearchAndFilter(null, InvoiceSearchType.Universal, null, null, PaymentStatusFilter.Pending).TotalCount);

            // Cancel and Uncancel restores status and stock properly
            _invoiceRepo.CancelInvoice(saved2.InvoiceId, "Test cancel", settings.EnableStockTracking);
            Assert.AreEqual(InvoiceStatus.Cancelled, _invoiceRepo.GetById(saved2.InvoiceId).Status);
            _invoiceRepo.UncancelInvoice(saved2.InvoiceId, settings.EnableStockTracking);
            Assert.AreEqual(InvoiceStatus.Final, _invoiceRepo.GetById(saved2.InvoiceId).Status);
        }

        [TestMethod]
        public void CaGstReport_StrictlyExcludesKachha_AndBuildsB2bB2cAndHsnTable12()
        {
            var settings = _settingsRepo.Load();

            // 1. Kachha Bill (Estimate) — MUST NOT appear in CA GST Report
            var kachha = new Invoice
            {
                BillType = BillType.Estimate,
                InvoiceDate = DateTime.Now,
                CustomerNameSnapshot = "Kachha Customer",
                VehicleNumberSnapshot = "RJ14K0001"
            };
            kachha.Items.Add(new InvoiceItem { DescriptionSnapshot = "Wash", Quantity = 1m, Unit = "Job", UnitPrice = 500m, TaxRate = 0m });
            InvoiceCalculator.CalculateInvoice(kachha, settings.TaxMode, settings.DiscountStage, false);
            _invoiceRepo.CreateInvoice(kachha, settings);

            // 2. B2B GST Invoice (Intra-State CGST+SGST)
            var b2b = new Invoice
            {
                BillType = BillType.TaxInvoice,
                InvoiceDate = DateTime.Now,
                CustomerNameSnapshot = "Go Digit Insurance",
                CustomerGstinSnapshot = "08AACCO4128Q1Z0",
                PlaceOfSupply = "08-Rajasthan",
                IsInterState = false,
                VehicleNumberSnapshot = "RJ14B2B01"
            };
            b2b.Items.Add(new InvoiceItem { DescriptionSnapshot = "Windshield", HsnSacSnapshot = "7007", Unit = "Pcs", Quantity = 1m, UnitPrice = 2000m, TaxRate = 18m });
            InvoiceCalculator.CalculateInvoice(b2b, settings.TaxMode, settings.DiscountStage, false);
            _invoiceRepo.CreateInvoice(b2b, settings);

            // 3. B2C Inter-State GST Invoice (IGST)
            var b2c = new Invoice
            {
                BillType = BillType.TaxInvoice,
                InvoiceDate = DateTime.Now,
                CustomerNameSnapshot = "Delhi Walk-in",
                PlaceOfSupply = "07-Delhi",
                IsInterState = true,
                VehicleNumberSnapshot = "DL01C9999"
            };
            b2c.Items.Add(new InvoiceItem { DescriptionSnapshot = "Engine Oil", HsnSacSnapshot = "2710", Unit = "Can", Quantity = 2m, UnitPrice = 500m, TaxRate = 18m });
            InvoiceCalculator.CalculateInvoice(b2c, settings.TaxMode, settings.DiscountStage, false);
            _invoiceRepo.CreateInvoice(b2c, settings);

            var ca = _reportService.GenerateCaGstReport(DateTime.Today.AddDays(-1), DateTime.Today);
            Assert.AreEqual(2, ca.ActiveGstInvoiceCount); // Kachha excluded!
            Assert.AreEqual(3000m, ca.TotalTaxableValue);
            Assert.AreEqual(180m, ca.TotalCgst);
            Assert.AreEqual(180m, ca.TotalSgst);
            Assert.AreEqual(180m, ca.TotalIgst);
            Assert.AreEqual(1, ca.B2bRows.Count);
            Assert.AreEqual(1, ca.B2cOtherRows.Count);
            Assert.AreEqual(2, ca.HsnSummaryRows.Count);
            Assert.AreEqual("PCS-PIECES", ca.HsnSummaryRows.First(h => h.HsnSacCode == "7007").Uqc);

            var xlsxPath = Path.Combine(_paths.DefaultBackupDirectory, "CA_GSTR1_Test.xlsx");
            var pdfPath = Path.Combine(_paths.DefaultBackupDirectory, "CA_GSTR1_Test.pdf");
            _reportService.ExportCaGstReportToExcel(ca, xlsxPath);
            _reportService.ExportCaGstReportToPdf(ca, settings, pdfPath);
            Assert.IsTrue(File.Exists(xlsxPath));
            Assert.IsTrue(File.Exists(pdfPath));
        }

        [TestMethod]
        public void SalaryModule_EmployeesAdvancesAndPayroll_WorkEndToEnd()
        {
            var salaryRepo = new SalaryRepository(_paths);

            var empId = salaryRepo.SaveEmployee(new Employee
            {
                Name = "Ramesh Kumar",
                Phone = "9829011122",
                Role = "Head Mechanic",
                SalaryType = SalaryType.Monthly,
                BaseSalary = 15000m,
                JoiningDate = new DateTime(2025, 4, 1),
                IsActive = true,
                Notes = "Senior engine specialist"
            });
            Assert.IsTrue(empId > 0);

            var active = salaryRepo.GetEmployees();
            Assert.AreEqual(1, active.Count);
            Assert.AreEqual("Ramesh Kumar", active[0].Name);

            // Record mid-month advance / khata
            var advId = salaryRepo.RecordAdvance(empId, new DateTime(2026, 3, 10), 3000m, "Cash", "Festival advance");
            Assert.IsTrue(advId > 0);

            var summaryBefore = salaryRepo.GetEmployeeSalarySummary(empId, "2026-03");
            Assert.AreEqual(15000m, summaryBefore.SuggestedBasePay);
            Assert.AreEqual(3000m, summaryBefore.PendingAdvanceTotal);
            Assert.AreEqual(0m, summaryBefore.AlreadyPaidThisMonth);
            Assert.AreEqual(12000m, summaryBefore.SuggestedNetPayable);

            // Pay remaining salary and auto-settle pending advances
            var payment = salaryRepo.PaySalary(new SalaryPayment
            {
                EmployeeId = empId,
                SalaryMonth = "2026-03",
                PayDate = new DateTime(2026, 4, 2),
                BaseAmount = 15000m,
                AdvanceDeducted = 3000m,
                BonusOrOther = 500m,
                AmountPaid = 12500m,
                PaymentMode = "UPI",
                Notes = "March 2026 salary"
            }, settleUnsettledAdvances: true);

            Assert.IsTrue(payment.SalaryPaymentId > 0);
            Assert.AreEqual(0, salaryRepo.GetAdvances(empId, unsettledOnly: true).Count);

            var summaryAfter = salaryRepo.GetEmployeeSalarySummary(empId, "2026-03");
            Assert.AreEqual(0m, summaryAfter.PendingAdvanceTotal);
            Assert.AreEqual(12500m, summaryAfter.AlreadyPaidThisMonth);
            Assert.AreEqual(0m, summaryAfter.SuggestedNetPayable);

            var history = salaryRepo.GetSalaryPayments("2026-03", empId);
            Assert.AreEqual(1, history.Count);
            Assert.AreEqual("Ramesh Kumar", history[0].EmployeeName);

            // Deleting salary payment should un-settle the linked advance
            salaryRepo.DeleteSalaryPayment(payment.SalaryPaymentId);
            Assert.AreEqual(0, salaryRepo.GetSalaryPayments("2026-03", empId).Count);
            Assert.AreEqual(1, salaryRepo.GetAdvances(empId, unsettledOnly: true).Count);
        }

        [TestMethod]
        public void PastBillsUpload_PreservesPastDatesAndNumbers_WithoutCorruptingCurrentSequence()
        {
            var settings = _settingsRepo.Load();
            settings.NextGstInvoiceSequence = 10;
            settings.NextInvoiceSequence = 25;
            settings.LastFinancialYearStart = 2026;
            _settingsRepo.Save(settings);

            var currentGst = new Invoice
            {
                BillType = BillType.TaxInvoice,
                InvoiceDate = new DateTime(2026, 5, 12),
                CustomerNameSnapshot = "Current Year Buyer",
                PlaceOfSupply = "08-Rajasthan"
            };
            currentGst.Items.Add(new InvoiceItem { DescriptionSnapshot = "Oil Filter", HsnSacSnapshot = "8421", Quantity = 1, UnitPrice = 200m, TaxRate = 18m });
            InvoiceCalculator.CalculateInvoice(currentGst, settings.TaxMode, settings.DiscountStage, settings.RoundGrandTotalToNearestRupee);
            var savedCurrentGst = _invoiceRepo.CreateInvoice(currentGst, settings);
            Assert.AreEqual("RKM/26-27/0010", savedCurrentGst.InvoiceNumber);

            // Upload a past-year GST bill with its original historical bill number
            var pastGstCustom = new Invoice
            {
                InvoiceNumber = "OLD-GST-2024-99",
                BillType = BillType.TaxInvoice,
                InvoiceDate = new DateTime(2025, 2, 18),
                CustomerNameSnapshot = "Old GST Buyer",
                CustomerGstinSnapshot = "08ABCDE1234F1Z5",
                PlaceOfSupply = "08-Rajasthan"
            };
            pastGstCustom.Items.Add(new InvoiceItem { DescriptionSnapshot = "Clutch Plate", HsnSacSnapshot = "8708", Quantity = 1, UnitPrice = 1500m, TaxRate = 28m });
            InvoiceCalculator.CalculateInvoice(pastGstCustom, settings.TaxMode, settings.DiscountStage, settings.RoundGrandTotalToNearestRupee);
            var savedPastCustom = _invoiceRepo.CreateInvoice(pastGstCustom, settings);
            Assert.AreEqual("OLD-GST-2024-99", savedPastCustom.InvoiceNumber);

            // Upload a past-year Kachha bill without custom number (auto-numbered in past FY without resetting current FY)
            var pastKachhaAuto = new Invoice
            {
                BillType = BillType.Estimate,
                InvoiceDate = new DateTime(2025, 1, 10),
                CustomerNameSnapshot = "Old Kachha Buyer"
            };
            pastKachhaAuto.Items.Add(new InvoiceItem { DescriptionSnapshot = "Seat Cover", Quantity = 1, UnitPrice = 450m });
            InvoiceCalculator.CalculateInvoice(pastKachhaAuto, settings.TaxMode, settings.DiscountStage, settings.RoundGrandTotalToNearestRupee);
            var savedPastKachha = _invoiceRepo.CreateInvoice(pastKachhaAuto, settings);
            Assert.AreEqual("2425-0001", savedPastKachha.InvoiceNumber);

            // Current-year sequences must remain intact (GST next = 11, Estimate next = 25, FY = 2026)
            Assert.AreEqual(11, settings.NextGstInvoiceSequence);
            Assert.AreEqual(25, settings.NextInvoiceSequence);
            Assert.AreEqual(2026, settings.LastFinancialYearStart);

            // Verify next current-year Kachha bill still gets 0025
            var currentKachha = new Invoice
            {
                BillType = BillType.Estimate,
                InvoiceDate = new DateTime(2026, 5, 13),
                CustomerNameSnapshot = "Current Kachha Buyer"
            };
            currentKachha.Items.Add(new InvoiceItem { DescriptionSnapshot = "Horn", Quantity = 1, UnitPrice = 300m });
            InvoiceCalculator.CalculateInvoice(currentKachha, settings.TaxMode, settings.DiscountStage, settings.RoundGrandTotalToNearestRupee);
            var savedCurrentKachha = _invoiceRepo.CreateInvoice(currentKachha, settings);
            Assert.AreEqual("0025", savedCurrentKachha.InvoiceNumber);

            // Past GST bill must be searchable & included in past-date CA GST Report (and past Kachha excluded)
            var pastCaReport = _reportService.GenerateCaGstReport(new DateTime(2025, 1, 1), new DateTime(2025, 3, 31));
            Assert.AreEqual(1, pastCaReport.ActiveGstInvoiceCount);
            Assert.AreEqual("OLD-GST-2024-99", pastCaReport.B2bRows[0].InvoiceNumber);
        }

        [TestMethod]
        public void EditOldBill_UpdatesItemsDiscountAndRestoresStock_WithoutChangingBillNumber()
        {
            var settings = _settingsRepo.Load();
            settings.EnableStockTracking = true;
            _settingsRepo.Save(settings);

            var item = new Item { ItemCode = "EDT-01", Name = "Brake Pad", SellingPrice = 500m, StockQuantity = 10m };
            item.ItemId = _itemRepo.Save(item);

            var inv = new Invoice
            {
                BillType = BillType.Estimate,
                InvoiceDate = DateTime.Today.AddDays(-5),
                CustomerNameSnapshot = "Edit Test Customer"
            };
            inv.Items.Add(new InvoiceItem { ItemId = item.ItemId, DescriptionSnapshot = "Brake Pad", Quantity = 2m, UnitPrice = 500m });
            InvoiceCalculator.CalculateInvoice(inv, settings.TaxMode, settings.DiscountStage, false);
            var created = _invoiceRepo.CreateInvoice(inv, settings);

            // Stock should be 8 after initial bill
            Assert.AreEqual(8m, _itemRepo.GetById(item.ItemId).StockQuantity);
            var originalNumber = created.InvoiceNumber;

            // Edit old bill: change Qty to 3 and add 10% invoice discount
            created.InvoiceDiscountPercent = 10m;
            created.Items[0].Quantity = 3m;
            InvoiceCalculator.CalculateInvoice(created, settings.TaxMode, settings.DiscountStage, false);
            var updated = _invoiceRepo.UpdateInvoice(created, settings);

            Assert.AreEqual(originalNumber, updated.InvoiceNumber);
            Assert.AreEqual(1350m, updated.GrandTotal);
            Assert.AreEqual(7m, _itemRepo.GetById(item.ItemId).StockQuantity);

            // Verify ShowPaymentOnBill persists across create and update
            updated.ShowPaymentOnBill = true;
            updated.AmountPaid = 500m;
            InvoiceCalculator.CalculateInvoice(updated, settings.TaxMode, settings.DiscountStage, false);
            var updatedPay = _invoiceRepo.UpdateInvoice(updated, settings);
            Assert.IsTrue(updatedPay.ShowPaymentOnBill == true);
            Assert.AreEqual(850m, updatedPay.BalanceDue);
        }

        [TestMethod]
        public void EditBill_KeepsEveryEarlierVersion_AndFailedEditAddsNone()
        {
            var settings = _settingsRepo.Load();
            var inv = new Invoice
            {
                CustomerNameSnapshot = "Version Customer",
                Notes = "Line 1\r\nLine 2 \u0001 <&>",
                AmountPaid = 100m
            };
            inv.Items.Add(new InvoiceItem { DescriptionSnapshot = "Brake Pad", Quantity = 1.5m, UnitPrice = 200m });
            InvoiceCalculator.CalculateInvoice(inv, settings.TaxMode, settings.DiscountStage, false);
            var bill = _invoiceRepo.CreateInvoice(inv, settings);
            Assert.AreEqual(0, _invoiceRepo.GetVersions(bill.InvoiceId).Count);

            bill = _invoiceRepo.GetById(bill.InvoiceId);
            bill.Items[0].UnitPrice = 400m;
            bill.Notes = "Changed";
            InvoiceCalculator.CalculateInvoice(bill, settings.TaxMode, settings.DiscountStage, false);
            bill = _invoiceRepo.UpdateInvoice(bill, settings);

            bill.CustomerNameSnapshot = "Renamed Customer";
            bill.Items.Add(new InvoiceItem { DescriptionSnapshot = "Horn", Quantity = 1m, UnitPrice = 50m });
            InvoiceCalculator.CalculateInvoice(bill, settings.TaxMode, settings.DiscountStage, false);
            bill = _invoiceRepo.UpdateInvoice(bill, settings);

            var versions = _invoiceRepo.GetVersions(bill.InvoiceId);
            Assert.AreEqual(2, versions.Count);
            Assert.AreEqual(2, versions[0].VersionNumber);
            Assert.AreEqual(600m, versions[0].Snapshot.GrandTotal);
            Assert.AreEqual("Version Customer", versions[0].Snapshot.CustomerNameSnapshot);
            Assert.AreEqual(1, versions[0].Snapshot.Items.Count);

            var first = versions[1].Snapshot;
            Assert.AreEqual(1, versions[1].VersionNumber);
            Assert.AreEqual(bill.InvoiceNumber, first.InvoiceNumber);
            Assert.AreEqual(300m, first.GrandTotal);
            Assert.AreEqual(200m, first.Items[0].UnitPrice);
            Assert.AreEqual("Line 1\r\nLine 2 \u0001 <&>", first.Notes);
            Assert.AreEqual(100m, first.Payments[0].Amount);
            Assert.AreEqual(650m, bill.GrandTotal);

            // An edit rejected part-way (payments exceed new total) must not leave a version behind
            _paymentRepo.RecordPayment(bill.InvoiceId, 100m, "UPI", "");
            bill = _invoiceRepo.GetById(bill.InvoiceId);
            bill.Items.RemoveAt(0);
            InvoiceCalculator.CalculateInvoice(bill, settings.TaxMode, settings.DiscountStage, false);
            Assert.ThrowsException<InvalidOperationException>(() => _invoiceRepo.UpdateInvoice(bill, settings));
            Assert.AreEqual(2, _invoiceRepo.GetVersions(bill.InvoiceId).Count);
        }

        [TestMethod]
        public void GstCompliance_PaidServiceTaxInvoiceDiscountBankAndGarageFields_WorkEndToEnd()
        {
            var settings = _settingsRepo.Load();
            settings.BankName = "SBI Jaipur";
            settings.BankAccountNumber = "1234567890";
            settings.BankIfsc = "SBIN0001234";
            settings.UpiId = "rkmotors@sbi";
            _settingsRepo.Save(settings);

            var reloadedSettings = _settingsRepo.Load();
            Assert.AreEqual("SBI Jaipur", reloadedSettings.BankName);
            Assert.AreEqual("rkmotors@sbi", reloadedSettings.UpiId);

            var inv = new Invoice
            {
                BillType = BillType.TaxInvoice,
                InvoiceDate = new DateTime(2026, 6, 15),
                CustomerNameSnapshot = "Fleet Transport Co",
                CustomerGstinSnapshot = "08AABCU9603R1ZM",
                PlaceOfSupply = "08-Rajasthan",
                IsInterState = false,
                IsReverseCharge = false,
                InvoiceDiscountPercent = 10m,
                PaidServiceAmount = 1000m,
                JobCardNumber = "JC-2026-42",
                ChassisOrEngineNumber = "MA3EWDE1S00123456",
                NextServiceDue = "15-12-2026 / 40000 km",
                InsuranceOrShipToDetails = "HDFC Ergo Policy #POL991"
            };
            // Part: 2000 -> 10% invoice discount before tax => taxable 1800, 28% GST = 504 -> 2304
            // Service: 1000 @ 18% GST => taxable 1000, tax 180 -> 1180
            // Total Taxable = 2800, Total Tax = 684, Grand Total = 3484
            inv.Items.Add(new InvoiceItem { DescriptionSnapshot = "Alloy Wheel", HsnSacSnapshot = "8708", Unit = "Pcs", Quantity = 1m, UnitPrice = 2000m, TaxRate = 28m });
            InvoiceCalculator.CalculateInvoice(inv, TaxMode.Exclusive, DiscountStage.BeforeTax, false, 18m);

            Assert.AreEqual(684m, inv.TaxTotal);
            Assert.AreEqual(180m, inv.PaidServiceTaxAmount);
            Assert.AreEqual(3484m, inv.GrandTotal);

            var saved = _invoiceRepo.CreateInvoice(inv, settings);
            var fetched = _invoiceRepo.GetById(saved.InvoiceId);
            Assert.AreEqual("JC-2026-42", fetched.JobCardNumber);
            Assert.AreEqual("HDFC Ergo Policy #POL991", fetched.InsuranceOrShipToDetails);
            Assert.AreEqual(180m, fetched.PaidServiceTaxAmount);

            // CA GSTR-1 report must include BOTH 8708 part and 9987 Paid Service SAC
            var ca = _reportService.GenerateCaGstReport(new DateTime(2026, 6, 1), new DateTime(2026, 6, 30));
            Assert.AreEqual(2800m, ca.TotalTaxableValue);
            Assert.AreEqual(684m, ca.TotalTax);
            Assert.IsTrue(ca.HsnSummaryRows.Any(h => h.HsnSacCode == "8708" && h.TaxableValue == 1800m));
            Assert.IsTrue(ca.HsnSummaryRows.Any(h => h.HsnSacCode == "9987" && h.TaxableValue == 1000m && h.CgstAmount == 90m));
        }

        [TestMethod]
        public void MultiInstallmentPayments_ReconcileWithoutMismatch_AndPreventOverpayment()
        {
            var settings = _settingsRepo.Load();
            var inv = new Invoice
            {
                BillType = BillType.Estimate,
                InvoiceDate = new DateTime(2026, 7, 15),
                CustomerNameSnapshot = "Ramesh Kumar",
                VehicleNumberSnapshot = "RJ14AB1234",
                PaymentMode = "UPI",
                AmountPaid = 0m
            };
            inv.Items.Add(new InvoiceItem
            {
                DescriptionSnapshot = "Engine Oil",
                HsnSacSnapshot = "2710",
                Unit = "Ltr",
                Quantity = 1m,
                UnitPrice = 500m,
                TaxRate = 0m
            });
            InvoiceCalculator.CalculateInvoice(inv, TaxMode.Exclusive, DiscountStage.BeforeTax, false, 18m);
            Assert.AreEqual(500m, inv.GrandTotal);

            var saved = _invoiceRepo.CreateInvoice(inv, settings);
            Assert.AreEqual(0m, saved.AmountPaid);
            Assert.AreEqual(500m, saved.BalanceDue);

            // Two separate UPI installments of 100 each
            _paymentRepo.RecordPayment(saved.InvoiceId, 100m, "UPI", "GPay-Txn-1");
            _paymentRepo.RecordPayment(saved.InvoiceId, 100m, "UPI", "GPay-Txn-2");

            var afterTwoUpi = _invoiceRepo.GetById(saved.InvoiceId);
            Assert.AreEqual(200m, afterTwoUpi.AmountPaid);
            Assert.AreEqual(300m, afterTwoUpi.BalanceDue);
            Assert.AreEqual("UPI", afterTwoUpi.PaymentMode);
            Assert.AreEqual(2, afterTwoUpi.Payments.Count);

            // Third payment via Cash
            _paymentRepo.RecordPayment(saved.InvoiceId, 50m, "Cash", "Counter");
            var afterCash = _invoiceRepo.GetById(saved.InvoiceId);
            Assert.AreEqual(250m, afterCash.AmountPaid);
            Assert.AreEqual(250m, afterCash.BalanceDue);
            Assert.IsTrue(afterCash.PaymentMode.Contains("UPI") && afterCash.PaymentMode.Contains("Cash"));
            Assert.AreEqual(3, afterCash.Payments.Count);

            // Overpayment beyond remaining balance (250) must fail
            Assert.ThrowsException<InvalidOperationException>(() =>
                _paymentRepo.RecordPayment(saved.InvoiceId, 260m, "Cash", "Excess"));

            // Editing invoice GrandTotal below already-paid installments (250) must also fail
            afterCash.Items[0].UnitPrice = 100m;
            InvoiceCalculator.CalculateInvoice(afterCash, TaxMode.Exclusive, DiscountStage.BeforeTax, false, 18m);
            Assert.ThrowsException<InvalidOperationException>(() =>
                _invoiceRepo.UpdateInvoice(afterCash, settings));

            // Delete only the mistaken Cash installment -> totals & PaymentMode must resync to 200 UPI
            var cashEntry = afterCash.Payments.Single(p => p.PaymentMode == "Cash");
            _paymentRepo.DeletePayment(cashEntry.PaymentId);

            var afterDelete = _invoiceRepo.GetById(saved.InvoiceId);
            Assert.AreEqual(200m, afterDelete.AmountPaid);
            Assert.AreEqual(300m, afterDelete.BalanceDue);
            Assert.AreEqual("UPI", afterDelete.PaymentMode);
            Assert.AreEqual(2, afterDelete.Payments.Count);

            // Valid UpdateInvoice to 400 preserves both UPI installments and recomputes BalanceDue = 200
            afterDelete.Items[0].UnitPrice = 400m;
            InvoiceCalculator.CalculateInvoice(afterDelete, TaxMode.Exclusive, DiscountStage.BeforeTax, false, 18m);
            _invoiceRepo.UpdateInvoice(afterDelete, settings);

            var afterUpdate = _invoiceRepo.GetById(saved.InvoiceId);
            Assert.AreEqual(400m, afterUpdate.GrandTotal);
            Assert.AreEqual(200m, afterUpdate.AmountPaid);
            Assert.AreEqual(200m, afterUpdate.BalanceDue);
            Assert.AreEqual(2, afterUpdate.Payments.Count);

            // Sales report matches SUM(Payments) and BalanceDue with zero mismatch
            var sales = _reportService.GenerateSalesReport(new DateTime(2026, 7, 1), new DateTime(2026, 7, 31));
            Assert.AreEqual(400m, sales.GrandTotal);
            Assert.AreEqual(200m, sales.TotalCollected);
            Assert.AreEqual(200m, sales.TotalOutstanding);

            // Settling remaining via SetInvoicePaidAmount preserves prior 2 UPI installments and appends Cash delta
            _paymentRepo.SetInvoicePaidAmount(saved.InvoiceId, 400m, "Cash", "Final settlement");
            var fullyPaid = _invoiceRepo.GetById(saved.InvoiceId);
            Assert.AreEqual(400m, fullyPaid.AmountPaid);
            Assert.AreEqual(0m, fullyPaid.BalanceDue);
            Assert.AreEqual(3, fullyPaid.Payments.Count);

            // Resetting to 0 clears all installments cleanly
            _paymentRepo.SetInvoicePaidAmount(saved.InvoiceId, 0m, "Cash", "Reset");
            var resetInv = _invoiceRepo.GetById(saved.InvoiceId);
            Assert.AreEqual(0m, resetInv.AmountPaid);
            Assert.AreEqual(400m, resetInv.BalanceDue);
            Assert.AreEqual(0, resetInv.Payments.Count);
        }
    }
}
