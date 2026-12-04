using System.Windows;
using System.Windows.Controls;
using MohitRkMotors.Billing.App.Services;

namespace MohitRkMotors.Billing.App.Views
{
    public partial class HomeView : UserControl
    {
        private readonly AppContextService _ctx;
        private readonly MainWindow _shell;

        public HomeView(AppContextService ctx, MainWindow shell)
        {
            _ctx = ctx;
            _shell = shell;
            InitializeComponent();
            LoadDashboard();
        }

        private void LoadDashboard()
        {
            _ctx.ReloadSettings();
            var summary = _ctx.InvoiceRepo.GetDashboardSummary(_ctx.Settings);

            BusinessTitleText.Text = _ctx.Settings.BusinessName;
            BusinessSubtitleText.Text = string.IsNullOrWhiteSpace(_ctx.Settings.BusinessTagline)
                ? "Offline Billing & Invoice Management"
                : _ctx.Settings.BusinessTagline;

            TodayCountText.Text = summary.TodayInvoiceCount.ToString();
            TodayTotalText.Text = $"{_ctx.Settings.CurrencySymbol}{summary.TodayBilledTotal:0.00}";
            PendingCountText.Text = $"{summary.PendingInvoiceCount} bill(s)";
            PendingAmountText.Text = $"{_ctx.Settings.CurrencySymbol}{summary.PendingTotalAmount:0.00} due";
            LatestInvoiceText.Text = summary.LatestInvoiceNumber;
            BackupStatusText.Text = summary.LastBackupStatus;
        }

        private void NewInvoice_Click(object sender, RoutedEventArgs e) => _shell.NavigateNewInvoice();
        private void BillsHistorySearch_Click(object sender, RoutedEventArgs e) => _shell.NavigateBillsHistorySearch(focusSearch: true);
        private void InsuranceQuotations_Click(object sender, RoutedEventArgs e) => _shell.NavigateInsuranceQuotations();
        private void PendingBills_Click(object sender, RoutedEventArgs e) => _shell.NavigateBillsHistorySearch(focusSearch: false, initialPaymentFilter: Core.Models.PaymentStatusFilter.Pending);
    }
}
