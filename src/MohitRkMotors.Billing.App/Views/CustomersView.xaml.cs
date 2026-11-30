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
        private Customer _editingCustomer = new Customer();
        private CustomerLedgerSummary _currentLedger;

        public CustomersView(AppContextService ctx, MainWindow shell)
        {
            _ctx = ctx;
            _shell = shell;
            InitializeComponent();
            LoadCustomers();
        }

        private void LoadCustomers()
        {
            CustomersGrid.ItemsSource = _ctx.CustomerRepo.Search(SearchBox.Text);
        }

        private void SearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { LoadCustomers(); e.Handled = true; }
        }

        private void Search_Click(object sender, RoutedEventArgs e) => LoadCustomers();

        private void NewCustomer_Click(object sender, RoutedEventArgs e)
        {
            _editingCustomer = new Customer();
            _currentLedger = null;
            EditorTitle.Text = "Add Customer";
            NameBox.Text = string.Empty;
            PhoneBox.Text = string.Empty;
            AddressBox.Text = string.Empty;
            GstinBox.Text = string.Empty;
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
            _editingCustomer = c;
            EditorTitle.Text = $"Edit Customer #{c.CustomerId}";
            NameBox.Text = c.Name;
            PhoneBox.Text = c.Phone;
            AddressBox.Text = c.Address;
            GstinBox.Text = c.GSTIN ?? string.Empty;
            VehiclesList.ItemsSource = _ctx.CustomerRepo.GetVehiclesForCustomer(c.CustomerId);

            _currentLedger = _ctx.PaymentRepo.GetCustomerLedger(c.CustomerId);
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
            var detail = new InvoiceDetailWindow(full, _ctx) { Owner = _shell };
            detail.ShowDialog();
            if (_editingCustomer.CustomerId > 0)
            {
                _currentLedger = _ctx.PaymentRepo.GetCustomerLedger(_editingCustomer.CustomerId);
                LedgerBillsGrid.ItemsSource = _currentLedger.Invoices;
            }
        }

        private void SaveCustomer_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _editingCustomer.Name = NameBox.Text?.Trim();
                _editingCustomer.Phone = PhoneBox.Text?.Trim();
                _editingCustomer.Address = AddressBox.Text?.Trim();
                _editingCustomer.GSTIN = GstinBox.Text?.Trim();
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
