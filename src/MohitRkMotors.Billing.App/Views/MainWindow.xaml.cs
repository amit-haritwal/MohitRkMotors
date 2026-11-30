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
            var dbOk = _ctx.Migrator.CheckIntegrity();
            DbBackupStatusText.Text = $"DB: {(dbOk ? "Healthy" : "Check Needed")}   |   Backup: {_ctx.Settings.LastBackupStatus}";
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

        public void NavigateBillsHistorySearch(bool focusSearch = false)
        {
            MainContent.Content = new BillsHistorySearchView(_ctx, this, focusSearch);
            SetStatus("Invoice History & Search — type to search live");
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

        public void NavigateBackup()
        {
            MainContent.Content = new BackupView(_ctx, this);
            SetStatus("Backup & restore");
        }

        public void NavigateSettings()
        {
            MainContent.Content = new SettingsView(_ctx, this);
            SetStatus("Business & printer settings");
        }

        private void NavHome_Click(object sender, RoutedEventArgs e) => NavigateHome();
        private void NavNewInvoice_Click(object sender, RoutedEventArgs e) => NavigateNewInvoice();
        private void NavBillsSearch_Click(object sender, RoutedEventArgs e) => NavigateBillsHistorySearch(focusSearch: true);
        private void NavItems_Click(object sender, RoutedEventArgs e) => NavigateItems();
        private void NavCustomers_Click(object sender, RoutedEventArgs e) => NavigateCustomers();
        private void NavReports_Click(object sender, RoutedEventArgs e) => NavigateReports();
        private void NavBackup_Click(object sender, RoutedEventArgs e) => NavigateBackup();
        private void NavSettings_Click(object sender, RoutedEventArgs e) => NavigateSettings();

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (e.Key == Key.N) { NavigateNewInvoice(); e.Handled = true; }
                else if (e.Key == Key.H) { NavigateBillsHistorySearch(focusSearch: false); e.Handled = true; }
                else if (e.Key == Key.F) { NavigateBillsHistorySearch(focusSearch: true); e.Handled = true; }
            }
            else if (e.Key == Key.Escape && !(MainContent.Content is HomeView))
            {
                NavigateHome();
                e.Handled = true;
            }
        }
    }
}
