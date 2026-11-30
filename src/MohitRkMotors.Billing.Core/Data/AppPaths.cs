using System;
using System.IO;

namespace MohitRkMotors.Billing.Core.Data
{
    public class AppPaths
    {
        public string RootDirectory { get; }
        public string DataDirectory { get; }
        public string DatabasePath { get; }
        public string DefaultBackupDirectory { get; }
        public string DefaultPdfDirectory { get; }
        public string LogDirectory { get; }

        public AppPaths(string customRootDirectory = null)
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

            RootDirectory = string.IsNullOrWhiteSpace(customRootDirectory)
                ? Path.Combine(localAppData, "MohitRkMotors")
                : customRootDirectory;

            DataDirectory = Path.Combine(RootDirectory, "Data");
            DatabasePath = Path.Combine(DataDirectory, "billing.db");
            DefaultBackupDirectory = Path.Combine(RootDirectory, "Backups");
            DefaultPdfDirectory = string.IsNullOrWhiteSpace(customRootDirectory)
                ? Path.Combine(documents, "MohitRkMotors", "Invoices")
                : Path.Combine(RootDirectory, "Invoices");
            LogDirectory = Path.Combine(RootDirectory, "Logs");
        }

        public void EnsureDirectoriesExist()
        {
            Directory.CreateDirectory(RootDirectory);
            Directory.CreateDirectory(DataDirectory);
            Directory.CreateDirectory(DefaultBackupDirectory);
            Directory.CreateDirectory(DefaultPdfDirectory);
            Directory.CreateDirectory(LogDirectory);
        }

        public string BuildConnectionString()
        {
            return $"Data Source={DatabasePath};Version=3;Foreign Keys=True;BusyTimeout=5000;";
        }
    }
}
