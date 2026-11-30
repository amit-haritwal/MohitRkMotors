using System;
using System.Windows;
using System.Windows.Input;
using MohitRkMotors.Billing.App.Services;

namespace MohitRkMotors.Billing.App.Views
{
    public partial class MainWindow : Window
    {
        private readonly AppContextService _ctx;

        public MainWindow(AppContextService ctx)
        {
            _ctx = ctx ?? throw new ArgumentNullException(nameof(ctx));
            InitializeComponent();
            RefreshShellHeader();
            NavigateHome();
        }

        public void RefreshShellHeader()
        {
            SidebarBusinessName.Text = _ctx.Settings.BusinessName;
            SettingsNavBtn.IsEnabled = _ctx.CurrentUser.CanManageSettings;
            var dbOk = _ctx.Migrator.CheckIntegrity();
            DbBackupStatusText.Text = $"User: {_ctx.CurrentUser.DisplayName} ({_ctx.CurrentUser.Role})   |   DB: {(dbOk ? "Healthy" : "Check Needed")}   |   Backup: {_ctx.Settings.LastBackupStatus}";
        }

        public void SetStatus(string message)
        {
            StatusMessageText.Text = message;
        }

        public void NavigateHome()
        {
            RefreshShellHeader();
            MainContent.Content = new HomeView(_ctx, this);
            SetStatus("Home — Ready (Offline)");
        }

        public void NavigateNewInvoice()
        {
            MainContent.Content = new NewInvoiceView(_ctx, this);
            SetStatus("Creating new invoice — Tab/Enter for fast entry");
        }

        public void NavigateHistory()
        {
            MainContent.Content = new InvoiceHistoryView(_ctx, this);
            SetStatus("Viewing invoice history");
        }

        public void NavigateSearch()
        {
            MainContent.Content = new SearchInvoiceView(_ctx, this);
            SetStatus("Search saved invoices");
        }

        public void NavigateItems()
        {
            MainContent.Content = new ItemsView(_ctx, this);
            SetStatus("Managing item catalogue");
        }

        public void NavigateCustomers()
        {
            MainContent.Content = new CustomersView(_ctx, this);
            SetStatus("Viewing customers & account ledger");
        }

        public void NavigateReports()
        {
            MainContent.Content = new ReportsView(_ctx, this);
            SetStatus("Sales & GST reports");
        }

        public void NavigateUsers()
        {
            MainContent.Content = new UsersAuditView(_ctx, this);
            SetStatus("Users, permissions & audit log");
        }

        public void NavigateBackup()
        {
            MainContent.Content = new BackupView(_ctx, this);
            SetStatus("Backup & restore");
        }

        public void NavigateSettings()
        {
            if (!_ctx.CurrentUser.CanManageSettings)
            {
                MessageBox.Show("Your account does not have permission to change settings.", "Access Restricted", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            MainContent.Content = new SettingsView(_ctx, this);
            SetStatus("Business & printer settings");
        }

        private void NavHome_Click(object sender, RoutedEventArgs e) => NavigateHome();
        private void NavNewInvoice_Click(object sender, RoutedEventArgs e) => NavigateNewInvoice();
        private void NavItems_Click(object sender, RoutedEventArgs e) => NavigateItems();
        private void NavCustomers_Click(object sender, RoutedEventArgs e) => NavigateCustomers();
        private void NavReports_Click(object sender, RoutedEventArgs e) => NavigateReports();
        private void NavUsers_Click(object sender, RoutedEventArgs e) => NavigateUsers();
        private void NavBackup_Click(object sender, RoutedEventArgs e) => NavigateBackup();
        private void NavSettings_Click(object sender, RoutedEventArgs e) => NavigateSettings();

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (e.Key == Key.N) { NavigateNewInvoice(); e.Handled = true; }
                else if (e.Key == Key.H) { NavigateHistory(); e.Handled = true; }
                else if (e.Key == Key.F) { NavigateSearch(); e.Handled = true; }
            }
            else if (e.Key == Key.Escape && !(MainContent.Content is HomeView))
            {
                NavigateHome();
                e.Handled = true;
            }
        }
    }
}
