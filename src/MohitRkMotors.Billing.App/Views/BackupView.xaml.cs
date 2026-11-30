using System;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using MohitRkMotors.Billing.App.Services;

namespace MohitRkMotors.Billing.App.Views
{
    public partial class BackupView : System.Windows.Controls.UserControl
    {
        private readonly AppContextService _ctx;
        private readonly MainWindow _shell;

        public BackupView(AppContextService ctx, MainWindow shell)
        {
            _ctx = ctx;
            _shell = shell;
            InitializeComponent();
            RefreshInfo();
        }

        private void RefreshInfo()
        {
            _ctx.ReloadSettings();
            DbPathText.Text = $"Live Database: {_ctx.Paths.DatabasePath}\nDefault Backup Folder: {_ctx.Settings.BackupFolder}";
            BackupStatusText.Text = $"Last Backup Status: {_ctx.Settings.LastBackupStatus}";
            _shell.RefreshShellHeader();
        }

        private void CreateBackup_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var res = _ctx.BackupService.CreateBackup(_ctx.Settings.BackupFolder);
                RefreshInfo();
                MessageBox.Show(res.Message, res.Success ? "Backup Created" : "Backup Failed",
                    MessageBoxButton.OK, res.Success ? MessageBoxImage.Information : MessageBoxImage.Error);
            }
            catch (Exception ex)
            {
                _ctx.Logger.LogError("CreateBackup", ex);
                MessageBox.Show($"Backup failed: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void CreateBackupCustom_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog
            {
                Filter = "SQLite Backup (*.db)|*.db",
                FileName = $"MohitRkMotors-Backup-{DateTime.Now:yyyyMMdd-HHmmss}.db"
            };
            if (dlg.ShowDialog() != true) return;

            try
            {
                var targetDir = Path.GetDirectoryName(dlg.FileName);
                var res = _ctx.BackupService.CreateBackup(targetDir);
                RefreshInfo();
                MessageBox.Show(res.Message, res.Success ? "Backup Created" : "Backup Failed",
                    MessageBoxButton.OK, res.Success ? MessageBoxImage.Information : MessageBoxImage.Error);
            }
            catch (Exception ex)
            {
                _ctx.Logger.LogError("CreateBackupCustom", ex);
                MessageBox.Show($"Backup failed: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void VerifyIntegrity_Click(object sender, RoutedEventArgs e)
        {
            var ok = _ctx.Migrator.CheckIntegrity();
            MessageBox.Show(
                ok ? "Database integrity check passed (PRAGMA integrity_check = ok)." : "Database integrity check failed!",
                "Integrity Check",
                MessageBoxButton.OK,
                ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }

        private void Restore_Click(object sender, RoutedEventArgs e)
        {
            if (!_ctx.CurrentUser.CanRestoreBackup)
            {
                MessageBox.Show("Your user account does not have permission to restore backups.", "Access Restricted", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var dlg = new OpenFileDialog
            {
                Filter = "SQLite Backup (*.db)|*.db",
                InitialDirectory = Directory.Exists(_ctx.Settings.BackupFolder)
                    ? _ctx.Settings.BackupFolder
                    : _ctx.Paths.DefaultBackupDirectory
            };
            if (dlg.ShowDialog() != true) return;

            var confirm = MessageBox.Show(
                $"Are you sure you want to restore from:\n{dlg.FileName}\n\nThis will replace your current live invoices and items (a safety copy will be saved first).",
                "Confirm Database Restore",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;

            try
            {
                var res = _ctx.BackupService.RestoreBackup(dlg.FileName);
                RefreshInfo();
                MessageBox.Show(res.Message, res.Success ? "Restore Complete" : "Restore Failed",
                    MessageBoxButton.OK, res.Success ? MessageBoxImage.Information : MessageBoxImage.Error);
            }
            catch (Exception ex)
            {
                _ctx.Logger.LogError("RestoreBackup", ex);
                MessageBox.Show($"Restore failed: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
