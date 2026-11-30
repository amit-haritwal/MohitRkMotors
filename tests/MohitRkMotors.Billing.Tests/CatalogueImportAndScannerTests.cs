using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MohitRkMotors.Billing.Core.Data;
using MohitRkMotors.Billing.Core.Models;
using MohitRkMotors.Billing.Core.Services;

namespace MohitRkMotors.Billing.Tests
{
    [TestClass]
    public class CatalogueImportAndScannerTests
    {
        private string _tempDir;
        private AppPaths _paths;
        private ItemRepository _itemRepo;
        private CatalogueImportService _importService;

        [TestInitialize]
        public void Setup()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "MohitRkImportTests_" + Guid.NewGuid().ToString("N"));
            _paths = new AppPaths(_tempDir);
            new DatabaseMigrator(_paths).InitializeAndMigrate();
            _itemRepo = new ItemRepository(_paths);
            _importService = new CatalogueImportService(_paths, _itemRepo);
        }

        [TestCleanup]
        public void Cleanup()
        {
            System.Data.SQLite.SQLiteConnection.ClearAllPools();
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }

        [TestMethod]
        public void CsvImport_DetectsDuplicatesAndInvalidRows_AndResolvesScanCodes()
        {
            var csvPath = Path.Combine(_tempDir, "items.csv");
            File.WriteAllText(csvPath,
                "ItemCode,Name,BarcodeValue,QRValue,Unit,SellingPrice,TaxRate,StockQuantity\n" +
                "P-01,Brake Pad,8900001,QR-P01,Set,350,18,10\n" +
                "P-01,Duplicate Code,8900002,,Pcs,100,18,5\n" +
                ",Missing Code,8900003,,Pcs,bad_price,18,\n");

            var preview = _importService.PreviewImport(csvPath);
            Assert.AreEqual(3, preview.TotalRows);
            Assert.AreEqual(1, preview.ValidRows);
            Assert.AreEqual(2, preview.InvalidRows);

            var summary = _importService.ExecuteImport(preview, DuplicateImportBehavior.SkipDuplicates);
            Assert.AreEqual(1, summary.CreatedCount);
            Assert.AreEqual(2, summary.FailedCount);

            Assert.IsNotNull(_itemRepo.ResolveByScanCode("8900001"));
            Assert.IsNotNull(_itemRepo.ResolveByScanCode("QR-P01"));
            Assert.IsNotNull(_itemRepo.ResolveByScanCode("P-01"));
            Assert.IsNull(_itemRepo.ResolveByScanCode("UNKNOWN-999"));
        }
    }
}
