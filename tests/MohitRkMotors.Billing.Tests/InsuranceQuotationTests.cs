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
    public class InsuranceQuotationTests
    {
        private string _tempDir;
        private AppPaths _paths;
        private SettingsRepository _settingsRepo;
        private InvoiceRepository _invoiceRepo;
        private InsuranceQuotationRepository _quoteRepo;
        private ReportService _reportService;

        [TestInitialize]
        public void Setup()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "MohitRkInsQuoteTests_" + Guid.NewGuid().ToString("N"));
            _paths = new AppPaths(_tempDir);
            new DatabaseMigrator(_paths).InitializeAndMigrate();
            _settingsRepo = new SettingsRepository(_paths);
            _invoiceRepo = new InvoiceRepository(_paths);
            _quoteRepo = new InsuranceQuotationRepository(_paths);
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
        public void CreateAndEditInsuranceQuotation_ComputesAllColumns_AndStaysIsolatedFromBillingAndGstReports()
        {
            var settings = _settingsRepo.Load();
            Assert.AreEqual("1114", _quoteRepo.PreviewNextNumber(settings));

            var q = new InsuranceQuotation
            {
                QuotationDate = new DateTime(2026, 8, 10),
                CustomerName = "Rajesh Sharma",
                Address = "Vaishali Nagar, Jaipur",
                Mobile = "9829011223",
                EngineNumber = "ENG8821",
                ChassisNumber = "MA3EWDE1S009911",
                PolicyNumber = "POL-2026-998",
                ClaimNumber = "CLM-441",
                InsuranceCompany = "HDFC Ergo General Insurance",
                VehicleRegNumber = "RJ14AB1113",
                VehicleModel = "Swift VXI",
                Kilometers = "42500",
                IncludeGst = false
            };

            q.Items.Add(new InsuranceQuotationItem
            {
                Particulars = "Bonat",
                PartMaterialType = "Metal",
                Quantity = 1m,
                PartRate = 6500m,
                PartsAmount = 6500m,
                OpeningFittingAmount = 600m,
                DentingCuttingAmount = 0m,
                PaintingAmount = 3200m
            });
            q.Items.Add(new InsuranceQuotationItem
            {
                Particulars = "Fr. Bumper",
                PartMaterialType = "Plastic",
                Quantity = 1m,
                PartRate = 4200m,
                PartsAmount = 4200m,
                OpeningFittingAmount = 400m,
                DentingCuttingAmount = 0m,
                PaintingAmount = 2800m
            });
            q.Items.Add(new InsuranceQuotationItem
            {
                Particulars = "Apron Straightening",
                PartMaterialType = "Labour",
                Quantity = 1m,
                PartsAmount = 0m,
                OpeningFittingAmount = 0m,
                DentingCuttingAmount = 1500m,
                PaintingAmount = 0m
            });

            var saved = _quoteRepo.Create(q, settings);
            Assert.AreEqual("1114", saved.QuotationNumber);
            Assert.AreEqual(10700m, saved.PartsTotal);
            Assert.AreEqual(1000m, saved.OpenFitTotal);
            Assert.AreEqual(1500m, saved.DentCutTotal);
            Assert.AreEqual(6000m, saved.PaintingTotal);
            Assert.AreEqual(8500m, saved.LabourTotal);
            Assert.AreEqual(0m, saved.PartsGstAmount);
            Assert.AreEqual(0m, saved.LabourGstAmount);
            Assert.AreEqual(19200m, saved.GrandTotal);

            // Next number advances cleanly
            var reloadedSettings = _settingsRepo.Load();
            Assert.AreEqual("1115", _quoteRepo.PreviewNextNumber(reloadedSettings));

            // Strict isolation from normal Invoices & GST reports
            Assert.AreEqual(0, _invoiceRepo.Search("", InvoiceSearchType.Universal).Count);
            Assert.AreEqual(0, _invoiceRepo.GetDashboardSummary(reloadedSettings).TotalInvoiceCount);
            var sales = _reportService.GenerateSalesReport(new DateTime(2026, 8, 1), new DateTime(2026, 8, 31));
            Assert.AreEqual(0, sales.TotalBills);
            Assert.AreEqual(0m, sales.GrandTotal);
            var ca = _reportService.GenerateCaGstReport(new DateTime(2026, 8, 1), new DateTime(2026, 8, 31));
            Assert.AreEqual(0, ca.ActiveGstInvoiceCount);
            Assert.AreEqual(0m, ca.TotalTaxableValue);

            // Search by policy, vehicle reg, insurer
            Assert.AreEqual(1, _quoteRepo.Search("POL-2026").Count);
            Assert.AreEqual(1, _quoteRepo.Search("rj14ab").Count);
            Assert.AreEqual(1, _quoteRepo.Search("HDFC Ergo").Count);

            // Enable GST breakdown on Update
            saved.IncludeGst = true;
            saved.PartsGstRate = 28m;
            saved.LabourGstRate = 18m;
            var updated = _quoteRepo.Update(saved);
            Assert.AreEqual(2996m, updated.PartsGstAmount);
            Assert.AreEqual(1530m, updated.LabourGstAmount);
            Assert.AreEqual(23726m, updated.GrandTotal);
        }

        [TestMethod]
        public void SupplementaryDraft_AndConvertToInvoiceDraft_PreserveInsuranceWorkflowCleanly()
        {
            var settings = _settingsRepo.Load();
            var initial = new InsuranceQuotation
            {
                QuotationDate = new DateTime(2026, 9, 5),
                CustomerName = "Mohit Verma",
                Mobile = "9876543210",
                VehicleRegNumber = "RJ14CC5566",
                VehicleModel = "Hyundai i20",
                PolicyNumber = "ICICI-9911",
                ClaimNumber = "CLM-772",
                InsuranceCompany = "ICICI Lombard General Insurance",
                EngineNumber = "ENG001",
                ChassisNumber = "CHS001"
            };
            initial.Items.Add(new InsuranceQuotationItem
            {
                Particulars = "Head Light LH",
                Quantity = 1m,
                PartRate = 3000m,
                PartsAmount = 3000m,
                OpeningFittingAmount = 250m
            });

            var savedInitial = _quoteRepo.Create(initial, settings);
            Assert.AreEqual("1114", savedInitial.QuotationNumber);

            // Create supplementary draft for extra post-dismantling damage
            var suppDraft = _quoteRepo.CreateSupplementaryDraft(savedInitial.QuotationId, settings);
            Assert.AreEqual(InsuranceEstimateStage.Supplementary, suppDraft.EstimateStage);
            Assert.AreEqual("1115", suppDraft.QuotationNumber);
            Assert.AreEqual("ICICI-9911", suppDraft.PolicyNumber);
            Assert.AreEqual(0, suppDraft.Items.Count);

            suppDraft.Items.Add(new InsuranceQuotationItem
            {
                Particulars = "Engine Cover",
                Quantity = 1m,
                PartRate = 1800m,
                PartsAmount = 1800m,
                PaintingAmount = 500m
            });
            var savedSupp = _quoteRepo.Create(suppDraft, settings);
            Assert.AreEqual("1115", savedSupp.QuotationNumber);
            Assert.AreEqual(InsuranceEstimateStage.Supplementary, savedSupp.EstimateStage);
            Assert.AreEqual(2300m, savedSupp.GrandTotal);

            // Convert initial quotation into an invoice draft, save it as real invoice, and mark quotation Billed
            var invDraft = InsuranceQuotationCalculator.ConvertToInvoiceDraft(savedInitial, settings);
            Assert.AreEqual("Mohit Verma", invDraft.CustomerNameSnapshot);
            Assert.AreEqual("RJ14CC5566", invDraft.VehicleNumberSnapshot);
            Assert.AreEqual(250m, invDraft.PaidServiceAmount);
            Assert.AreEqual(1, invDraft.Items.Count);
            Assert.AreEqual(3000m, invDraft.Items[0].UnitPrice);

            InvoiceCalculator.CalculateInvoice(invDraft, settings.TaxMode, settings.DiscountStage, settings.RoundGrandTotalToNearestRupee, settings.DefaultTaxRate);
            var createdInv = _invoiceRepo.CreateInvoice(invDraft, settings);
            _quoteRepo.UpdateStatus(savedInitial.QuotationId, InsuranceQuotationStatus.ConvertedToBill, createdInv.InvoiceId);

            var reloadedQuote = _quoteRepo.GetById(savedInitial.QuotationId);
            Assert.AreEqual(InsuranceQuotationStatus.ConvertedToBill, reloadedQuote.Status);
            Assert.AreEqual(createdInv.InvoiceId, reloadedQuote.ConvertedInvoiceId);
        }
    }
}
