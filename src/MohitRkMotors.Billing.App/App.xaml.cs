using System;
using System.Windows;
using MohitRkMotors.Billing.App.Services;
using MohitRkMotors.Billing.App.Views;
using MohitRkMotors.Billing.Core.Models;
using MohitRkMotors.Billing.Core.Services;

namespace MohitRkMotors.Billing.App
{
    public partial class App : Application
    {
        public static AppContextService Context { get; private set; }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            DispatcherUnhandledException += (s, args) =>
            {
                Context?.Logger?.LogError("DispatcherUnhandledException", args.Exception);
                MessageBox.Show(
                    $"An unexpected error occurred:\n{args.Exception.Message}",
                    "Application Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                args.Handled = true;
            };

            try
            {
                Context = new AppContextService();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Failed to initialize local billing database:\n{ex.Message}",
                    "Startup Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                Shutdown(1);
                return;
            }

            if (!VerifyDeviceLicense(Context))
            {
                Shutdown(1);
                return;
            }

            if (Context.Settings.RequireOperatorPin && !string.IsNullOrWhiteSpace(Context.Settings.OperatorPinHash))
            {
                var pinDialog = new PinPromptWindow(pin => SecurityHelper.VerifySecret(pin, Context.Settings.OperatorPinHash));
                if (pinDialog.ShowDialog() != true)
                {
                    Shutdown(0);
                    return;
                }
            }

            var mainWindow = new MainWindow(Context);
            MainWindow = mainWindow;
            mainWindow.Show();
        }

        private static bool VerifyDeviceLicense(AppContextService ctx)
        {
            if (!ctx.Settings.DeviceLockEnabled)
                return true;

            var currentFp = DeviceLockService.GetCurrentDeviceFingerprint();
            if (string.IsNullOrWhiteSpace(ctx.Settings.LicensedDeviceHash))
            {
                ctx.Settings.LicensedDeviceHash = DeviceLockService.HashDeviceFingerprint(currentFp);
                ctx.SettingsRepo.UpdateSetting(nameof(BusinessSettings.LicensedDeviceHash), ctx.Settings.LicensedDeviceHash);
                ctx.AuditRepo.Log("DeviceBound", "License", DeviceLockService.FormatDeviceCode(currentFp), "Bound installation to initial device");
                return true;
            }

            if (DeviceLockService.VerifyDevice(ctx.Settings.LicensedDeviceHash, currentFp))
                return true;

            var deviceCode = DeviceLockService.FormatDeviceCode(currentFp);
            var hasAdminPwd = !string.IsNullOrWhiteSpace(ctx.Settings.AdminPasswordHash);

            if (!hasAdminPwd)
            {
                MessageBox.Show(
                    $"This installation is locked to another device and cannot be copied or run on this computer.\n\nDevice ID: {deviceCode}",
                    "Device License Mismatch",
                    MessageBoxButton.OK,
                    MessageBoxImage.Stop);
                return false;
            }

            var choice = MessageBox.Show(
                $"This installation is locked to another device and cannot be run here without authorization.\n\n" +
                $"Current Device ID: {deviceCode}\n\n" +
                "Are you the administrator and want to transfer/authorize this device now?",
                "Device License Mismatch",
                MessageBoxButton.YesNo,
                MessageBoxImage.Stop);

            if (choice != MessageBoxResult.Yes)
                return false;

            var authDialog = new PinPromptWindow(
                secret => SecurityHelper.VerifySecret(secret, ctx.Settings.AdminPasswordHash),
                "Authorize Device Transfer",
                $"Enter Admin Password to authorize Device ID {deviceCode}:",
                "Authorize Device");

            if (authDialog.ShowDialog() != true)
                return false;

            ctx.Settings.LicensedDeviceHash = DeviceLockService.HashDeviceFingerprint(currentFp);
            ctx.SettingsRepo.UpdateSetting(nameof(BusinessSettings.LicensedDeviceHash), ctx.Settings.LicensedDeviceHash);
            ctx.AuditRepo.Log("DeviceTransfer", "License", deviceCode, "Admin authorized device transfer");
            return true;
        }
    }
}
