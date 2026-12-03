using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MohitRkMotors.Billing.App.Services;
using MohitRkMotors.Billing.Core.Models;

namespace MohitRkMotors.Billing.App.Views
{
    public partial class SalaryView : UserControl
    {
        private readonly AppContextService _ctx;
        private readonly MainWindow _shell;
        private Employee _editingEmp;
        private readonly bool _isUiReady;

        public SalaryView(AppContextService ctx, MainWindow shell)
        {
            _ctx = ctx;
            _shell = shell;
            InitializeComponent();

            var currentMonth = DateTime.Today.ToString("yyyy-MM");
            PayMonthBox.Text = currentMonth;
            HistoryMonthFilterBox.Text = currentMonth;
            PayDatePicker.SelectedDate = DateTime.Today;
            AdvDatePicker.SelectedDate = DateTime.Today;
            EmpJoinDatePicker.SelectedDate = DateTime.Today;

            _isUiReady = true;
            RefreshAll();
            ResetEmployeeEditor();
        }

        private void RefreshAll()
        {
            LoadEmployees();
            LoadAdvances();
            LoadSalaryPayments();
            RefreshTopTotals();
        }

        private void RefreshTopTotals()
        {
            var cur = _ctx.Settings.CurrencySymbol;
            var thisMonth = DateTime.Today.ToString("yyyy-MM");
            var paidThisMonth = _ctx.SalaryRepo.GetSalaryPayments(thisMonth).Sum(p => p.AmountPaid);
            var pendingAdv = _ctx.SalaryRepo.GetAdvances(unsettledOnly: true).Sum(a => a.Amount);
            MonthlyTotalText.Text = $"Paid ({thisMonth}): {cur}{paidThisMonth:N2}";
            PendingAdvancesTotalText.Text = $"Pending Advances: {cur}{pendingAdv:N2}";
        }

        private void LoadEmployees()
        {
            var activeList = _ctx.SalaryRepo.GetEmployees(includeInactive: false);
            PayEmpCombo.ItemsSource = activeList;
            AdvEmpCombo.ItemsSource = activeList;
            if (PayEmpCombo.SelectedItem == null && activeList.Count > 0)
                PayEmpCombo.SelectedIndex = 0;
            if (AdvEmpCombo.SelectedItem == null && activeList.Count > 0)
                AdvEmpCombo.SelectedIndex = 0;

            EmployeesGrid.ItemsSource = _ctx.SalaryRepo.GetEmployees(ShowInactiveEmpCheck.IsChecked == true, EmpSearchBox.Text);
        }

        private void LoadAdvances()
        {
            AdvancesGrid.ItemsSource = _ctx.SalaryRepo.GetAdvances(unsettledOnly: PendingAdvOnlyCheck.IsChecked == true);
        }

        private void LoadSalaryPayments()
        {
            SalaryPaymentsGrid.ItemsSource = _ctx.SalaryRepo.GetSalaryPayments(HistoryMonthFilterBox.Text);
        }

        // --- TAB 1: PAY SALARY ---

        private void PayEmpCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) => LoadPaySummary();
        private void PayMonthBox_TextChanged(object sender, TextChangedEventArgs e) => LoadPaySummary();

        private void LoadPaySummary()
        {
            if (!_isUiReady) return;
            if (!(PayEmpCombo.SelectedItem is Employee emp))
            {
                PayEmpInfoText.Text = "Add an employee in the Employees tab first.";
                return;
            }

            var month = string.IsNullOrWhiteSpace(PayMonthBox.Text) ? DateTime.Today.ToString("yyyy-MM") : PayMonthBox.Text.Trim();
            var summary = _ctx.SalaryRepo.GetEmployeeSalarySummary(emp.EmployeeId, month);
            var cur = _ctx.Settings.CurrencySymbol;

            PayEmpInfoText.Text =
                $"Role: {emp.Role}  |  Type: {emp.SalaryTypeLabel} ({cur}{emp.BaseSalary:N2})\n" +
                $"Pending Advances: {cur}{summary.PendingAdvanceTotal:N2}  |  Already Paid ({month}): {cur}{summary.AlreadyPaidThisMonth:N2}";

            PayBaseBox.Text = summary.SuggestedBasePay.ToString("0.00", CultureInfo.InvariantCulture);
            PayAdvDeductBox.Text = summary.PendingAdvanceTotal.ToString("0.00", CultureInfo.InvariantCulture);
            PayBonusBox.Text = "0";
            UpdatePayNet();
        }

        private void PayCalcInput_Changed(object sender, TextChangedEventArgs e)
        {
            if (_isUiReady) UpdatePayNet();
        }

        private void UpdatePayNet()
        {
            decimal.TryParse(PayBaseBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var baseAmt);
            decimal.TryParse(PayAdvDeductBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var adv);
            decimal.TryParse(PayBonusBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var bonus);
            var net = Math.Max(0m, baseAmt - adv + bonus);
            PayNetText.Text = $"Net Payable: {_ctx.Settings.CurrencySymbol}{net:N2}";
            PayAmountNowBox.Text = net.ToString("0.00", CultureInfo.InvariantCulture);
        }

        private void PaySalary_Click(object sender, RoutedEventArgs e)
        {
            if (!(PayEmpCombo.SelectedItem is Employee emp))
            {
                MessageBox.Show("Please select an employee.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!decimal.TryParse(PayBaseBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var baseAmt) || baseAmt < 0m)
            {
                MessageBox.Show("Enter a valid base amount.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            decimal.TryParse(PayAdvDeductBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var advDed);
            decimal.TryParse(PayBonusBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var bonus);
            if (!decimal.TryParse(PayAmountNowBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var paidNow) || paidNow < 0m)
            {
                MessageBox.Show("Enter a valid paid amount.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var payment = new SalaryPayment
            {
                EmployeeId = emp.EmployeeId,
                SalaryMonth = string.IsNullOrWhiteSpace(PayMonthBox.Text) ? DateTime.Today.ToString("yyyy-MM") : PayMonthBox.Text.Trim(),
                PayDate = PayDatePicker.SelectedDate ?? DateTime.Today,
                BaseAmount = baseAmt,
                DaysWorked = emp.SalaryType == SalaryType.Daily ? 26m : 30m,
                AdvanceDeducted = Math.Max(0m, advDed),
                BonusOrOther = bonus,
                AmountPaid = paidNow,
                PaymentMode = (PayModeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Cash",
                Notes = PayNotesBox.Text?.Trim() ?? string.Empty
            };

            _ctx.SalaryRepo.PaySalary(payment, SettleAdvancesCheck.IsChecked == true);
            PayNotesBox.Clear();
            RefreshAll();
            LoadPaySummary();
            _shell.SetStatus($"Recorded salary payment for {emp.Name} ({_ctx.Settings.CurrencySymbol}{payment.AmountPaid:N2})");
            MessageBox.Show($"Salary payment recorded for {emp.Name}.", "Salary Paid", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void FilterSalaryHistory_Click(object sender, RoutedEventArgs e) => LoadSalaryPayments();

        private void ShowAllSalaryHistory_Click(object sender, RoutedEventArgs e)
        {
            HistoryMonthFilterBox.Text = string.Empty;
            LoadSalaryPayments();
        }

        private void DeleteSalaryPayment_Click(object sender, RoutedEventArgs e)
        {
            if (!(SalaryPaymentsGrid.SelectedItem is SalaryPayment row))
            {
                MessageBox.Show("Select a salary payment row first.", "Select Row", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var confirm = MessageBox.Show($"Delete salary payment for {row.EmployeeName} ({row.SalaryMonth})? Any settled advances linked to it will return to Pending.",
                "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;

            _ctx.SalaryRepo.DeleteSalaryPayment(row.SalaryPaymentId);
            RefreshAll();
            LoadPaySummary();
        }

        // --- TAB 2: ADVANCES / KHATA ---

        private void RecordAdvance_Click(object sender, RoutedEventArgs e)
        {
            if (!(AdvEmpCombo.SelectedItem is Employee emp))
            {
                MessageBox.Show("Please select an employee.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!decimal.TryParse(AdvAmountBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var amt) || amt <= 0m)
            {
                MessageBox.Show("Enter a positive advance amount.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var mode = (AdvModeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Cash";
            _ctx.SalaryRepo.RecordAdvance(emp.EmployeeId, AdvDatePicker.SelectedDate ?? DateTime.Today, amt, mode, AdvNotesBox.Text);
            AdvAmountBox.Clear();
            AdvNotesBox.Clear();
            RefreshAll();
            LoadPaySummary();
            _shell.SetStatus($"Recorded advance of {_ctx.Settings.CurrencySymbol}{amt:N2} for {emp.Name}");
        }

        private void AdvFilter_Changed(object sender, RoutedEventArgs e)
        {
            if (_isUiReady) LoadAdvances();
        }

        private void DeleteAdvance_Click(object sender, RoutedEventArgs e)
        {
            if (!(AdvancesGrid.SelectedItem is SalaryAdvance row))
            {
                MessageBox.Show("Select an advance row first.", "Select Row", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (MessageBox.Show($"Delete advance of {_ctx.Settings.CurrencySymbol}{row.Amount:N2} for {row.EmployeeName}?",
                "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;

            _ctx.SalaryRepo.DeleteAdvance(row.AdvanceId);
            RefreshAll();
            LoadPaySummary();
        }

        // --- TAB 3: EMPLOYEES MASTER ---

        private void ResetEmployeeEditor()
        {
            _editingEmp = new Employee { Role = "Mechanic", SalaryType = SalaryType.Monthly, JoiningDate = DateTime.Today, IsActive = true };
            EmpEditorTitle.Text = "Add New Employee";
            EmpNameBox.Text = string.Empty;
            EmpPhoneBox.Text = string.Empty;
            EmpRoleCombo.Text = "Mechanic";
            EmpSalaryTypeCombo.SelectedIndex = 0;
            EmpBaseSalaryBox.Text = "0";
            EmpJoinDatePicker.SelectedDate = DateTime.Today;
            EmpNotesBox.Text = string.Empty;
            EmpToggleActiveBtn.Visibility = Visibility.Collapsed;
            EmployeesGrid.SelectedItem = null;
        }

        private void EmpSearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { LoadEmployees(); e.Handled = true; }
        }

        private void EmpSearch_Click(object sender, RoutedEventArgs e) => LoadEmployees();
        private void EmpFilter_Changed(object sender, RoutedEventArgs e) { if (_isUiReady) LoadEmployees(); }
        private void ShowEmployeeEditorPanel()
        {
            EmpEditorPanel.Visibility = Visibility.Visible;
            EmpEditorSpacerCol.Width = new GridLength(14);
            EmpEditorCol.Width = new GridLength(0.95, GridUnitType.Star);
            NewEmployeeBtn.Visibility = Visibility.Collapsed;
        }

        private void HideEmployeeEditorPanel()
        {
            EmpEditorPanel.Visibility = Visibility.Collapsed;
            EmpEditorSpacerCol.Width = new GridLength(0);
            EmpEditorCol.Width = new GridLength(0);
            NewEmployeeBtn.Visibility = Visibility.Visible;
            EmployeesGrid.SelectedItem = null;
        }

        private void CloseEmployeeEditor_Click(object sender, RoutedEventArgs e) => HideEmployeeEditorPanel();

        private void NewEmployee_Click(object sender, RoutedEventArgs e)
        {
            ResetEmployeeEditor();
            ShowEmployeeEditorPanel();
            EmpNameBox.Focus();
        }

        private void EmployeesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!(EmployeesGrid.SelectedItem is Employee emp)) return;
            ShowEmployeeEditorPanel();
            _editingEmp = emp;
            EmpEditorTitle.Text = $"Edit: {emp.Name}";
            EmpNameBox.Text = emp.Name;
            EmpPhoneBox.Text = emp.Phone;
            EmpRoleCombo.Text = emp.Role;
            EmpSalaryTypeCombo.SelectedIndex = emp.SalaryType == SalaryType.Daily ? 1 : 0;
            EmpBaseSalaryBox.Text = emp.BaseSalary.ToString("0.00", CultureInfo.InvariantCulture);
            EmpJoinDatePicker.SelectedDate = emp.JoiningDate;
            EmpNotesBox.Text = emp.Notes;
            EmpToggleActiveBtn.Visibility = Visibility.Visible;
            EmpToggleActiveBtn.Content = emp.IsActive ? "Deactivate" : "Reactivate";
        }

        private void SaveEmployee_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(EmpNameBox.Text))
            {
                MessageBox.Show("Employee name is required.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!decimal.TryParse(EmpBaseSalaryBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var sal) || sal < 0m)
            {
                MessageBox.Show("Enter a valid non-negative base salary.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            _editingEmp.Name = EmpNameBox.Text.Trim();
            _editingEmp.Phone = EmpPhoneBox.Text?.Trim() ?? string.Empty;
            _editingEmp.Role = string.IsNullOrWhiteSpace(EmpRoleCombo.Text) ? "Mechanic" : EmpRoleCombo.Text.Trim();
            _editingEmp.SalaryType = EmpSalaryTypeCombo.SelectedIndex == 1 ? SalaryType.Daily : SalaryType.Monthly;
            _editingEmp.BaseSalary = sal;
            _editingEmp.JoiningDate = EmpJoinDatePicker.SelectedDate ?? DateTime.Today;
            _editingEmp.Notes = EmpNotesBox.Text?.Trim() ?? string.Empty;

            _ctx.SalaryRepo.SaveEmployee(_editingEmp);
            RefreshAll();
            ResetEmployeeEditor();
            _shell.SetStatus("Saved employee details");
        }

        private void ToggleEmployeeActive_Click(object sender, RoutedEventArgs e)
        {
            if (_editingEmp == null || _editingEmp.EmployeeId == 0) return;
            var target = !_editingEmp.IsActive;
            _ctx.SalaryRepo.SetEmployeeActive(_editingEmp.EmployeeId, target);
            RefreshAll();
            ResetEmployeeEditor();
        }
    }
}
