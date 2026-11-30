using System;
using System.Windows;
using MohitRkMotors.Billing.App.Services;
using MohitRkMotors.Billing.App.Views;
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

            if (Context.Settings.EnableMultiUserLogin)
            {
                var loginDialog = new PinPromptWindow((user, pin) => Context.UserRepo.Authenticate(user, pin));
                if (loginDialog.ShowDialog() != true || loginDialog.AuthenticatedUser == null)
                {
                    Shutdown(0);
                    return;
                }
                Context.CurrentUser = loginDialog.AuthenticatedUser;
                Context.AuditRepo.Log("UserLogin", "User", Context.CurrentUser.Username, "Signed in", Context.CurrentUser.DisplayName);
            }
            else if (Context.Settings.RequireOperatorPin && !string.IsNullOrWhiteSpace(Context.Settings.OperatorPinHash))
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
    }
}
