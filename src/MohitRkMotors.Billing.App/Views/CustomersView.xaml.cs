using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using MohitRkMotors.Billing.App.Services;
using MohitRkMotors.Billing.Core.Models;

namespace MohitRkMotors.Billing.App.Views
{
    public partial class CustomersView : UserControl
    {
        private readonly AppContextService _ctx;
        private readonly MainWindow _shell;
        private readonly bool _isUiReady;
        private Customer _editingCustomer = new Customer();
        private CustomerLedgerSummary _currentLedger;

        public CustomersView(AppContextService ctx, MainWindow shell)
        {
            _ctx = ctx;
            _shell = shell;
            InitializeComponent();
            _isUiReady = true;
            LoadCustomers();
        }

        private void LoadCustomers()
        {
            if (!_isUiReady) return;
            var tag = (CustomerTypeFilterCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "All";
            Enum.TryParse<CustomerTypeFilter>(tag, out var filter);
            CustomersGrid.ItemsSource = _ctx.CustomerRepo.Search(SearchBox.Text, filter);
        }

        private void CustomerTypeFilter_Changed(object sender, SelectionChangedEventArgs e) => LoadCustomers();
        private void SearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { LoadCustomers(); e.Handled = true; }
        }
        private void Search_Click(object sender, RoutedEventArgs e) => LoadCustomers();

        private void IsGstCustomerCheck_Changed(object sender, RoutedEventArgs e)
        {
            if (!_isUiReady) return;
            CustomerGstinEditPanel.Visibility = IsGstCustomerCheck.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ShowEditorPanel()
        {
            EditorPanel.Visibility = Visibility.Visible;
            EditorSpacerCol.Width = new GridLength(14);
            EditorCol.Width = new GridLength(1.2, GridUnitType.Star);
            NewCustomerBtn.Visibility = Visibility.Collapsed;
        }

        private void HideEditorPanel()
        {
            EditorPanel.Visibility = Visibility.Collapsed;
            EditorSpacerCol.Width = new GridLength(0);
            EditorCol.Width = new GridLength(0);
            NewCustomerBtn.Visibility = Visibility.Visible;
            CustomersGrid.SelectedItem = null;
        }

        private void CloseEditor_Click(object sender, RoutedEventArgs e) => HideEditorPanel();

        private void NewCustomer_Click(object sender, RoutedEventArgs e)
        {
            ShowEditorPanel();
            _editingCustomer = new Customer();
            _currentLedger = null;
            EditorTitle.Text = "Add Customer";
            NameBox.Text = string.Empty;
            PhoneBox.Text = string.Empty;
            AddressBox.Text = string.Empty;
            IsGstCustomerCheck.IsChecked = false;
            GstinBox.Text = string.Empty;
            CustomerGstinEditPanel.Visibility = Visibility.Collapsed;
            VehiclesList.ItemsSource = null;
            LedgerBillsGrid.ItemsSource = null;
            LedgerSummaryText.Text = "Select a customer to view account ledger & vehicles.";
            ExportStatementBtn.IsEnabled = false;
            CustomersGrid.SelectedItem = null;
            NameBox.Focus();
        }

        private void CustomersGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!(CustomersGrid.SelectedItem is Customer c)) return;
            ShowEditorPanel();
            _editingCustomer = c;
            EditorTitle.Text = $"Edit Customer #{c.CustomerId}";
            NameBox.Text = c.Name;
            PhoneBox.Text = c.Phone;
            AddressBox.Text = c.Address;
            IsGstCustomerCheck.IsChecked = c.IsGstCustomer;
            GstinBox.Text = c.GSTIN ?? string.Empty;
            CustomerGstinEditPanel.Visibility = c.IsGstCustomer ? Visibility.Visible : Visibility.Collapsed;
            VehiclesList.ItemsSource = _ctx.CustomerRepo.GetVehiclesForCustomer(c.CustomerId);
            RefreshCustomerLedger();
        }

        private void LedgerBillTypeCombo_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!_isUiReady || _editingCustomer.CustomerId == 0) return;
            RefreshCustomerLedger();
        }

        private void RefreshCustomerLedger()
        {
            if (_editingCustomer.CustomerId == 0) return;
            var tag = (LedgerBillTypeCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "All";
            Enum.TryParse<BillTypeFilter>(tag, out var billFilter);

            _currentLedger = _ctx.PaymentRepo.GetCustomerLedger(_editingCustomer.CustomerId, billFilter);
            LedgerBillsGrid.ItemsSource = _currentLedger.Invoices;
            var cur = _ctx.Settings.CurrencySymbol;
            LedgerSummaryText.Text =
                $"Bills: {_currentLedger.InvoiceCount}   |   Total Billed: {cur}{_currentLedger.TotalBilled:0.00}   |   Paid: {cur}{_currentLedger.TotalPaid:0.00}   |   Balance Due: {cur}{_currentLedger.OutstandingBalance:0.00}";
            ExportStatementBtn.IsEnabled = true;
        }

        private void LedgerBillsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (!(LedgerBillsGrid.SelectedItem is Invoice inv)) return;
            var full = _ctx.InvoiceRepo.GetById(inv.InvoiceId);
            if (full == null) return;
            _shell.NavigateInvoiceDetail(full);
        }

        private void SaveCustomer_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _editingCustomer.Name = NameBox.Text?.Trim();
                _editingCustomer.Phone = PhoneBox.Text?.Trim();
                _editingCustomer.Address = AddressBox.Text?.Trim();
                _editingCustomer.IsGstCustomer = IsGstCustomerCheck.IsChecked == true;
                _editingCustomer.GSTIN = _editingCustomer.IsGstCustomer ? GstinBox.Text?.Trim() : null;
                _ctx.CustomerRepo.Save(_editingCustomer);
                _shell.SetStatus($"Saved customer '{_editingCustomer.Name}'");
                LoadCustomers();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Customer Save Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void ExportStatement_Click(object sender, RoutedEventArgs e)
        {
            if (_currentLedger == null) return;
            var dlg = new SaveFileDialog
            {
                Filter = "PDF Document (*.pdf)|*.pdf",
                FileName = $"Statement-{_currentLedger.Name.Replace(' ', '_')}.pdf"
            };
            if (dlg.ShowDialog() != true) return;

            _ctx.ReportService.ExportCustomerStatementPdf(_currentLedger, _ctx.Settings, dlg.FileName);
            MessageBox.Show($"Customer statement saved to:\n{dlg.FileName}", "Export Complete", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
