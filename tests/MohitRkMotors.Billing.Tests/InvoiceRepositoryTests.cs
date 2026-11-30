using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MohitRkMotors.Billing.Core.Data;
using MohitRkMotors.Billing.Core.Models;
using MohitRkMotors.Billing.Core.Services;

namespace MohitRkMotors.Billing.Tests
{
    [TestClass]
    public class InvoiceRepositoryTests
    {
        private string _tempDir;
        private AppPaths _paths;
        private SettingsRepository _settingsRepo;
        private ItemRepository _itemRepo;
        private InvoiceRepository _invoiceRepo;

        [TestInitialize]
        public void Setup()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "MohitRkTests_" + Guid.NewGuid().ToString("N"));
            _paths = new AppPaths(_tempDir);
            new DatabaseMigrator(_paths).InitializeAndMigrate();
            _settingsRepo = new SettingsRepository(_paths);
            _itemRepo = new ItemRepository(_paths);
            _invoiceRepo = new InvoiceRepository(_paths);
        }

        [TestCleanup]
        public void Cleanup()
        {
            System.Data.SQLite.SQLiteConnection.ClearAllPools();
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }

        [TestMethod]
        public void SequentialNumberingAndNormalizedSearch_WorkAsExpected()
        {
            var settings = _settingsRepo.Load();
            Assert.AreEqual(11562, settings.NextInvoiceSequence);

            var item = new Item { ItemCode = "OIL-1", Name = "Synthetic Oil", SellingPrice = 500m, TaxRate = 18m };
            _itemRepo.Save(item);

            var inv1 = new Invoice
            {
                InvoiceDate = new DateTime(2026, 11, 20, 10, 0, 0),
                BillType = BillType.Estimate,
                CustomerNameSnapshot = "Ramesh Sharma",
                CustomerPhoneSnapshot = "+91 98290-12345",
                VehicleNumberSnapshot = "RJ-14 AB 4321",
                VehicleNameSnapshot = "Swift Dzire",
                KilometersSnapshot = "45210",
                PaidServiceAmount = 300m
            };
            inv1.Items.Add(new InvoiceItem
            {
                ItemId = item.ItemId,
                ItemCodeSnapshot = item.ItemCode,
                DescriptionSnapshot = item.Name,
                Quantity = 1m,
                Unit = "Ltr",
                UnitPrice = item.SellingPrice,
                TaxRate = item.TaxRate
            });
            InvoiceCalculator.CalculateInvoice(inv1, settings.TaxMode, settings.DiscountStage, false);

            var saved1 = _invoiceRepo.CreateInvoice(inv1, settings);
            Assert.AreEqual("11562", saved1.InvoiceNumber);

            // Modify item price later: saved invoice snapshot must remain unchanged
            item.SellingPrice = 999m;
            _itemRepo.Save(item);

            var reloaded = _invoiceRepo.GetById(saved1.InvoiceId);
            Assert.AreEqual(500m, reloaded.Items[0].UnitPrice);
            Assert.AreEqual(890m, reloaded.GrandTotal);
            Assert.AreEqual("Swift Dzire", reloaded.VehicleNameSnapshot);
            Assert.AreEqual("45210", reloaded.KilometersSnapshot);
            Assert.AreEqual(BillType.Estimate, reloaded.BillType);

            // Search by normalized phone (no spaces/prefix) & normalized vehicle (no dashes)
            Assert.AreEqual(1, _invoiceRepo.Search("9829012345", InvoiceSearchType.PhoneNumber).Count);
            Assert.AreEqual(1, _invoiceRepo.Search("rj14ab4321", InvoiceSearchType.VehicleNumber).Count);
            Assert.AreEqual(1, _invoiceRepo.Search("11562", InvoiceSearchType.InvoiceNumber).Count);
            Assert.AreEqual(1, _invoiceRepo.Search("Ramesh", InvoiceSearchType.CustomerName).Count);

            // Unified SearchAndFilter: empty returns latest bills; partial prefixes match live
            Assert.AreEqual(1, _invoiceRepo.SearchAndFilter("", InvoiceSearchType.Universal, null, null).TotalCount);
            Assert.AreEqual(1, _invoiceRepo.SearchAndFilter("Ram", InvoiceSearchType.Universal, null, null).TotalCount);
            Assert.AreEqual(1, _invoiceRepo.SearchAndFilter("RJ14", InvoiceSearchType.Universal, null, null).TotalCount);
            Assert.AreEqual(1, _invoiceRepo.SearchAndFilter("Swift", InvoiceSearchType.Universal, null, null).TotalCount);
        }
    }
}
