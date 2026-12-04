using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Navigation;
using MohitRkMotors.Billing.App.Services;
using MohitRkMotors.Billing.Core.Models;
using MohitRkMotors.Billing.Core.Services;

namespace MohitRkMotors.Billing.App.Views
{
    public partial class MainWindow : Window
    {
        private readonly AppContextService _ctx;
        private readonly Button[] _navButtons;
        private static readonly Brush ActiveNavBg = new SolidColorBrush(Color.FromRgb(37, 99, 235));
        private static readonly Brush InactiveNavBg = Brushes.Transparent;

        public MainWindow(AppContextService ctx)
        {
            _ctx = ctx ?? throw new ArgumentNullException(nameof(ctx));
            InitializeComponent();
            _navButtons = new[]
            {
                NavHomeBtn, NavNewInvoiceBtn, NavBillsSearchBtn, NavInsuranceQuotesBtn,
                NavItemsBtn, NavCustomersBtn, NavSalaryBtn, NavReportsBtn,
                NavBackupBtn, NavSettingsBtn, NavAppStatusBtn
            };
            RefreshShellHeader();
            NavigateHome();
        }

        private void HighlightActiveNav(Button activeButton)
        {
            foreach (var btn in _navButtons)
            {
                if (btn == null) continue;
                var isActive = btn == activeButton;
                btn.Background = isActive ? ActiveNavBg : InactiveNavBg;
                btn.FontWeight = isActive ? FontWeights.Bold : FontWeights.Normal;
            }
        }

        public void RefreshShellHeader()
        {
            SidebarBusinessName.Text = _ctx.Settings.BusinessName;
            var dbOk = _ctx.Migrator.CheckIntegrity();
            DbBackupStatusText.Text = $"DB: {(dbOk ? "Healthy" : "Check Needed")} | Backup: {_ctx.Settings.LastBackupStatus}";
        }

        public void SetStatus(string message)
        {
            StatusMessageText.Text = message;
        }

        public void NavigateHome()
        {
            RefreshShellHeader();
            HighlightActiveNav(NavHomeBtn);
            MainContent.Content = new HomeView(_ctx, this);
            SetStatus("Home — Ready (Offline)");
        }

        public void NavigateNewInvoice()
        {
            HighlightActiveNav(NavNewInvoiceBtn);
            MainContent.Content = new NewInvoiceView(_ctx, this);
            SetStatus("Creating new invoice — Tab/Enter for fast entry");
        }

        public void NavigateEditInvoice(Invoice invoice)
        {
            if (invoice == null) return;
            HighlightActiveNav(NavNewInvoiceBtn);
            MainContent.Content = new NewInvoiceView(_ctx, this, invoice);
            SetStatus($"Editing Bill {invoice.InvoiceNumber}");
        }

        public void NavigateInvoiceDetail(Invoice invoice)
        {
            if (invoice == null) return;
            HighlightActiveNav(NavBillsSearchBtn);
            MainContent.Content = new InvoiceDetailView(invoice, _ctx, this);
            SetStatus($"Viewing Bill {invoice.InvoiceNumber}");
        }

        public void NavigateBillsHistorySearch(bool focusSearch = false, PaymentStatusFilter initialPaymentFilter = PaymentStatusFilter.All)
        {
            HighlightActiveNav(NavBillsSearchBtn);
            MainContent.Content = new BillsHistorySearchView(_ctx, this, focusSearch, initialPaymentFilter);
            SetStatus("Invoice History & Search — type to search live");
        }

        public void NavigateInsuranceQuotations()
        {
            HighlightActiveNav(NavInsuranceQuotesBtn);
            MainContent.Content = new InsuranceQuotationsView(_ctx, this);
            SetStatus("Insurance Quotations — separate from sales & GST bills");
        }

        public void NavigateInsuranceQuotationEditor(InsuranceQuotation quote = null)
        {
            HighlightActiveNav(NavInsuranceQuotesBtn);
            MainContent.Content = new InsuranceQuotationEditorView(_ctx, this, quote);
            SetStatus(quote != null && quote.QuotationId > 0
                ? $"Editing Insurance Quotation #{quote.QuotationNumber}"
                : "Creating new Insurance Quotation (Parts + Ope./Fitt + Dent/Cutt. + Painting)");
        }

        public void NavigateConvertQuotationToBill(Invoice draft, long quotationId)
        {
            if (draft == null) return;
            HighlightActiveNav(NavNewInvoiceBtn);
            MainContent.Content = new NewInvoiceView(_ctx, this, draft, isDraftFromQuotation: true, sourceQuotationId: quotationId);
            SetStatus("Draft Bill pre-filled from approved Insurance Quotation — review and Save");
        }

        public void NavigateItems()
        {
            HighlightActiveNav(NavItemsBtn);
            MainContent.Content = new ItemsView(_ctx, this);
            SetStatus("Managing item catalogue");
        }

        public void NavigateCustomers()
        {
            HighlightActiveNav(NavCustomersBtn);
            MainContent.Content = new CustomersView(_ctx, this);
            SetStatus("Viewing customers & account ledger");
        }

        public void NavigateSalary()
        {
            HighlightActiveNav(NavSalaryBtn);
            MainContent.Content = new SalaryView(_ctx, this);
            SetStatus("Staff & Salary management");
        }

        public void NavigateReports()
        {
            HighlightActiveNav(NavReportsBtn);
            MainContent.Content = new ReportsView(_ctx, this);
            SetStatus("Sales & GST reports");
        }

        public void NavigateBackup()
        {
            HighlightActiveNav(NavBackupBtn);
            MainContent.Content = new BackupView(_ctx, this);
            SetStatus("Backup & restore");
        }

        public void NavigateAppStatus()
        {
            HighlightActiveNav(NavAppStatusBtn);
            MainContent.Content = new AppStatusView(_ctx);
            SetStatus("Application status & configuration (Read-Only)");
        }

        public bool VerifyAdminAccess(string actionDescription, Window owner = null)
        {
            _ctx.ReloadSettings();
            if (string.IsNullOrWhiteSpace(_ctx.Settings.AdminPasswordHash))
            {
                var setupDialog = PinPromptWindow.CreateSetupDialog(
                    "Set Admin Password",
                    $"Create an Admin Password before accessing {actionDescription}:");
                setupDialog.Owner = owner ?? this;
                if (setupDialog.ShowDialog() != true)
                    return false;

                _ctx.Settings.AdminPasswordHash = SecurityHelper.HashSecret(setupDialog.EnteredSecret);
                _ctx.SettingsRepo.UpdateSetting(nameof(BusinessSettings.AdminPasswordHash), _ctx.Settings.AdminPasswordHash);
                _ctx.AuditRepo.Log("AdminPasswordSet", "Security", "Admin", "Initial admin password configured");
                return true;
            }

            var authDialog = new PinPromptWindow(
                secret => SecurityHelper.VerifySecret(secret, _ctx.Settings.AdminPasswordHash),
                "Admin Authorization",
                $"Enter Admin Password to {actionDescription}:",
                "Unlock");
            authDialog.Owner = owner ?? this;
            return authDialog.ShowDialog() == true;
        }

        public void NavigateSettings(bool adminUnlocked = false)
        {
            if (adminUnlocked && !VerifyAdminAccess("open Admin Settings (Business, GST & Security)"))
                return;

            HighlightActiveNav(NavSettingsBtn);
            MainContent.Content = new SettingsView(_ctx, this, adminUnlocked);
            SetStatus(adminUnlocked ? "Admin Settings Unlocked" : "Billing, Tax & Printer Settings");
        }

        private void NavHome_Click(object sender, RoutedEventArgs e) => NavigateHome();
        private void NavNewInvoice_Click(object sender, RoutedEventArgs e) => NavigateNewInvoice();
        private void NavBillsSearch_Click(object sender, RoutedEventArgs e) => NavigateBillsHistorySearch(focusSearch: true);
        private void NavInsuranceQuotes_Click(object sender, RoutedEventArgs e) => NavigateInsuranceQuotations();
        private void NavItems_Click(object sender, RoutedEventArgs e) => NavigateItems();
        private void NavCustomers_Click(object sender, RoutedEventArgs e) => NavigateCustomers();
        private void NavSalary_Click(object sender, RoutedEventArgs e) => NavigateSalary();
        private void NavReports_Click(object sender, RoutedEventArgs e) => NavigateReports();
        private void NavBackup_Click(object sender, RoutedEventArgs e) => NavigateBackup();
        private void NavSettings_Click(object sender, RoutedEventArgs e) => NavigateSettings(adminUnlocked: false);
        private void NavAppStatus_Click(object sender, RoutedEventArgs e) => NavigateAppStatus();

        private void PortfolioLink_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
            }
            catch { }
            e.Handled = true;
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.S)
            {
                NavigateSettings(adminUnlocked: true);
                e.Handled = true;
            }
            else if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (e.Key == Key.N) { NavigateNewInvoice(); e.Handled = true; }
                else if (e.Key == Key.Q) { NavigateInsuranceQuotations(); e.Handled = true; }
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
