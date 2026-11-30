using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MohitRkMotors.Billing.Core.Data;
using MohitRkMotors.Billing.Core.Models;
using MohitRkMotors.Billing.Core.Services;

namespace MohitRkMotors.Billing.Tests
{
    [TestClass]
    public class BackupAndSecurityTests
    {
        private string _tempDir;
        private AppPaths _paths;

        [TestInitialize]
        public void Setup()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "MohitRkBackupTests_" + Guid.NewGuid().ToString("N"));
            _paths = new AppPaths(_tempDir);
            new DatabaseMigrator(_paths).InitializeAndMigrate();
        }

        [TestCleanup]
        public void Cleanup()
        {
            System.Data.SQLite.SQLiteConnection.ClearAllPools();
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }

        [TestMethod]
        public void BackupAndRestore_RoundTripsData_AndRejectsCorruptedFile()
        {
            var settingsRepo = new SettingsRepository(_paths);
            var auditRepo = new AuditRepository(_paths);
            var itemRepo = new ItemRepository(_paths);
            var backupService = new BackupService(_paths, settingsRepo, auditRepo);

            itemRepo.Save(new Item { ItemCode = "BK-1", Name = "Clutch Plate", SellingPrice = 1200m, TaxRate = 18m });

            var backupRes = backupService.CreateBackup();
            Assert.IsTrue(backupRes.Success);
            Assert.IsTrue(File.Exists(backupRes.FilePath));

            // Add another item after backup, then restore and confirm DB reverted cleanly
            itemRepo.Save(new Item { ItemCode = "BK-2", Name = "After Backup Item", SellingPrice = 100m, TaxRate = 18m });
            Assert.AreEqual(2, itemRepo.GetAll().Count);

            var restoreRes = backupService.RestoreBackup(backupRes.FilePath);
            Assert.IsTrue(restoreRes.Success);
            Assert.AreEqual(1, itemRepo.GetAll().Count);

            // Corrupted file must be rejected without damaging live DB
            var badFile = Path.Combine(_tempDir, "corrupted.db");
            File.WriteAllText(badFile, "not a sqlite database");
            var badRes = backupService.RestoreBackup(badFile);
            Assert.IsFalse(badRes.Success);
        }

        [TestMethod]
        public void SecurityHelper_HashesAndVerifiesPin()
        {
            var hash = SecurityHelper.HashSecret("4829");
            Assert.AreNotEqual("4829", hash);
            Assert.IsTrue(SecurityHelper.VerifySecret("4829", hash));
            Assert.IsFalse(SecurityHelper.VerifySecret("0000", hash));
        }
    }
}
