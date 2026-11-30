using System;
using System.Data.SQLite;
using System.IO;
using System.Linq;
using MohitRkMotors.Billing.Core.Data;
using MohitRkMotors.Billing.Core.Models;

namespace MohitRkMotors.Billing.Core.Services
{
    public class BackupResult
    {
        public bool Success { get; set; }
        public string FilePath { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
    }

    public class BackupService
    {
        private readonly AppPaths _paths;
        private readonly SettingsRepository _settingsRepo;
        private readonly AuditRepository _auditRepo;

        public BackupService(AppPaths paths, SettingsRepository settingsRepo, AuditRepository auditRepo)
        {
            _paths = paths ?? throw new ArgumentNullException(nameof(paths));
            _settingsRepo = settingsRepo ?? throw new ArgumentNullException(nameof(settingsRepo));
            _auditRepo = auditRepo ?? throw new ArgumentNullException(nameof(auditRepo));
        }

        public BackupResult CreateBackup(string targetDirectory = null)
        {
            var dir = string.IsNullOrWhiteSpace(targetDirectory)
                ? _paths.DefaultBackupDirectory
                : targetDirectory;

            Directory.CreateDirectory(dir);
            var fileName = $"MohitRkMotors-Backup-{DateTime.Now:yyyyMMdd-HHmmss}.db";
            var destinationPath = Path.Combine(dir, fileName);

            using (var source = new SQLiteConnection(_paths.BuildConnectionString()))
            using (var dest = new SQLiteConnection($"Data Source={destinationPath};Version=3;"))
            {
                source.Open();
                dest.Open();
                source.BackupDatabase(dest, "main", "main", -1, null, 0);
            }

            if (!VerifyBackupFile(destinationPath, out var reason))
            {
                TryDelete(destinationPath);
                UpdateBackupStatus($"Backup failed: {reason}");
                return new BackupResult { Success = false, Message = reason };
            }

            var timestamp = DateTime.Now.ToString("dd-MM-yyyy HH:mm");
            UpdateBackupStatus($"Success ({timestamp})");
            _auditRepo.Log("BackupDatabase", "Database", destinationPath, "Manual backup verified with integrity_check.");

            return new BackupResult
            {
                Success = true,
                FilePath = destinationPath,
                Message = $"Backup created and verified: {destinationPath}"
            };
        }

        public BackupResult RestoreBackup(string backupFilePath)
        {
            if (string.IsNullOrWhiteSpace(backupFilePath) || !File.Exists(backupFilePath))
                return new BackupResult { Success = false, Message = "Selected backup file does not exist." };

            if (!VerifyBackupFile(backupFilePath, out var reason))
                return new BackupResult { Success = false, Message = $"Backup file is invalid or corrupted: {reason}" };

            // Create a safety snapshot before overwriting live data
            var safetyDir = Path.Combine(_paths.DefaultBackupDirectory, "PreRestoreSafety");
            Directory.CreateDirectory(safetyDir);
            var safetyPath = Path.Combine(safetyDir, $"pre-restore-{DateTime.Now:yyyyMMdd-HHmmss}.db");

            if (File.Exists(_paths.DatabasePath))
            {
                using (var source = new SQLiteConnection(_paths.BuildConnectionString()))
                using (var safety = new SQLiteConnection($"Data Source={safetyPath};Version=3;"))
                {
                    source.Open();
                    safety.Open();
                    source.BackupDatabase(safety, "main", "main", -1, null, 0);
                }
            }

            SQLiteConnection.ClearAllPools();

            using (var backupConn = new SQLiteConnection($"Data Source={backupFilePath};Version=3;"))
            using (var liveConn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                backupConn.Open();
                liveConn.Open();
                backupConn.BackupDatabase(liveConn, "main", "main", -1, null, 0);
            }

            // Re-run migrator in case an older backup needs schema upgrades
            var migrator = new DatabaseMigrator(_paths);
            migrator.InitializeAndMigrate();

            _auditRepo.Log("RestoreDatabase", "Database", backupFilePath, $"Restored from backup. Safety copy saved at {safetyPath}");

            return new BackupResult
            {
                Success = true,
                FilePath = backupFilePath,
                Message = "Database restored successfully. A pre-restore safety copy was saved."
            };
        }

        public static bool VerifyBackupFile(string dbFilePath, out string failureReason)
        {
            try
            {
                using (var conn = new SQLiteConnection($"Data Source={dbFilePath};Version=3;"))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand("PRAGMA integrity_check;", conn))
                    {
                        var check = Convert.ToString(cmd.ExecuteScalar());
                        if (!string.Equals(check, "ok", StringComparison.OrdinalIgnoreCase))
                        {
                            failureReason = $"SQLite integrity check returned '{check}'.";
                            return false;
                        }
                    }

                    using (var tblCmd = new SQLiteCommand(
                        "SELECT COUNT(1) FROM sqlite_master WHERE type='table' AND name IN ('Invoices','Items','AppSettings');", conn))
                    {
                        var count = Convert.ToInt32(tblCmd.ExecuteScalar());
                        if (count < 3)
                        {
                            failureReason = "File does not contain required billing tables.";
                            return false;
                        }
                    }
                }

                failureReason = string.Empty;
                return true;
            }
            catch (Exception ex)
            {
                failureReason = ex.Message;
                return false;
            }
        }

        public BackupResult RunAutoBackupIfDue(BusinessSettings settings)
        {
            if (settings == null || !settings.AutoDailyBackupEnabled)
                return null;

            var dir = string.IsNullOrWhiteSpace(settings.BackupFolder)
                ? _paths.DefaultBackupDirectory
                : settings.BackupFolder;
            Directory.CreateDirectory(dir);

            var todayPrefix = $"MohitRkMotors-Backup-{DateTime.Now:yyyyMMdd}-";
            var alreadyBackedUpToday = Directory.GetFiles(dir, $"{todayPrefix}*.db").Length > 0;
            if (alreadyBackedUpToday)
                return null;

            var result = CreateBackup(dir);
            if (result.Success && settings.AutoBackupRetentionCount > 0)
            {
                var files = new DirectoryInfo(dir)
                    .GetFiles("MohitRkMotors-Backup-*.db")
                    .OrderByDescending(f => f.CreationTimeUtc)
                    .Skip(settings.AutoBackupRetentionCount);
                foreach (var old in files)
                {
                    TryDelete(old.FullName);
                }
            }
            return result;
        }

        private void UpdateBackupStatus(string status)
        {
            _settingsRepo.UpdateSetting("LastBackupTimestamp", DateTime.Now.ToString("dd-MM-yyyy HH:mm"));
            _settingsRepo.UpdateSetting("LastBackupStatus", status);
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
    }
}
