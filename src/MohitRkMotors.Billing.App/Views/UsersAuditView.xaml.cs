using System;
using System.Windows;
using System.Windows.Controls;
using MohitRkMotors.Billing.App.Services;
using MohitRkMotors.Billing.Core.Models;
using MohitRkMotors.Billing.Core.Services;

namespace MohitRkMotors.Billing.App.Views
{
    public partial class UsersAuditView : UserControl
    {
        private readonly AppContextService _ctx;
        private readonly MainWindow _shell;
        private AppUser _editingUser = new AppUser();

        public UsersAuditView(AppContextService ctx, MainWindow shell)
        {
            _ctx = ctx;
            _shell = shell;
            InitializeComponent();
            SaveUserBtn.IsEnabled = _ctx.CurrentUser.CanManageSettings;
            LoadUsers();
            LoadAudit();
        }

        private void LoadUsers() => UsersGrid.ItemsSource = _ctx.UserRepo.GetAll(includeInactive: true);
        private void LoadAudit() => AuditGrid.ItemsSource = _ctx.AuditRepo.GetRecent(200);

        private void NewUser_Click(object sender, RoutedEventArgs e)
        {
            _editingUser = new AppUser();
            EditorTitle.Text = "Add New User";
            UsernameBox.Text = string.Empty;
            DisplayNameBox.Text = string.Empty;
            RoleCombo.SelectedIndex = 0;
            PinBox.Clear();
            CanEditPricesCheck.IsChecked = true;
            CanGiveDiscountsCheck.IsChecked = true;
            CanCancelCheck.IsChecked = false;
            CanSettingsCheck.IsChecked = false;
            CanRestoreCheck.IsChecked = false;
            IsActiveCheck.IsChecked = true;
            UsersGrid.SelectedItem = null;
        }

        private void UsersGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!(UsersGrid.SelectedItem is AppUser u)) return;
            _editingUser = u;
            EditorTitle.Text = $"Edit User: {u.Username}";
            UsernameBox.Text = u.Username;
            DisplayNameBox.Text = u.DisplayName;
            RoleCombo.SelectedIndex = u.Role == UserRole.Owner ? 1 : 0;
            PinBox.Clear();
            CanEditPricesCheck.IsChecked = u.CanEditPrices;
            CanGiveDiscountsCheck.IsChecked = u.CanGiveDiscounts;
            CanCancelCheck.IsChecked = u.CanCancelInvoices;
            CanSettingsCheck.IsChecked = u.CanManageSettings;
            CanRestoreCheck.IsChecked = u.CanRestoreBackup;
            IsActiveCheck.IsChecked = u.IsActive;
        }

        private void SaveUser_Click(object sender, RoutedEventArgs e)
        {
            if (!_ctx.CurrentUser.CanManageSettings)
            {
                MessageBox.Show("Only administrators can manage users.", "Restricted", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                _editingUser.Username = UsernameBox.Text?.Trim();
                _editingUser.DisplayName = DisplayNameBox.Text?.Trim();
                _editingUser.Role = RoleCombo.SelectedIndex == 1 ? UserRole.Owner : UserRole.Operator;
                _editingUser.CanEditPrices = CanEditPricesCheck.IsChecked == true;
                _editingUser.CanGiveDiscounts = CanGiveDiscountsCheck.IsChecked == true;
                _editingUser.CanCancelInvoices = CanCancelCheck.IsChecked == true;
                _editingUser.CanManageSettings = CanSettingsCheck.IsChecked == true;
                _editingUser.CanRestoreBackup = CanRestoreCheck.IsChecked == true;
                _editingUser.IsActive = IsActiveCheck.IsChecked == true;

                if (!string.IsNullOrEmpty(PinBox.Password))
                    _editingUser.PinHash = SecurityHelper.HashSecret(PinBox.Password);
                else if (string.IsNullOrWhiteSpace(_editingUser.PinHash))
                    throw new InvalidOperationException("Please set a PIN / password for this user.");

                _ctx.UserRepo.Save(_editingUser);
                _ctx.AuditRepo.Log("SaveUser", "User", _editingUser.Username, $"Role={_editingUser.Role}", _ctx.CurrentUser.DisplayName);
                _shell.SetStatus($"Saved user '{_editingUser.Username}'");
                LoadUsers();
                LoadAudit();
                PinBox.Clear();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "User Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void RefreshAudit_Click(object sender, RoutedEventArgs e) => LoadAudit();
    }
}
