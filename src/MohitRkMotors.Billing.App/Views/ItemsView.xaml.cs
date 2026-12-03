using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MohitRkMotors.Billing.App.Services;
using MohitRkMotors.Billing.Core.Models;

namespace MohitRkMotors.Billing.App.Views
{
    public partial class ItemsView : UserControl
    {
        private readonly AppContextService _ctx;
        private readonly MainWindow _shell;
        private Item _editingItem;

        public ItemsView(AppContextService ctx, MainWindow shell)
        {
            _ctx = ctx;
            _shell = shell;
            InitializeComponent();
            LoadItems();
            ResetEditor();
        }

        private void LoadItems()
        {
            var list = _ctx.ItemRepo.GetAll(ShowInactiveCheck.IsChecked == true, SearchBox.Text);
            ItemsGrid.ItemsSource = list;
        }

        private void ResetEditor()
        {
            _editingItem = new Item { Unit = "Pcs", TaxRate = _ctx.Settings.DefaultTaxRate, IsActive = true };
            EditorTitle.Text = "Add New Item";
            CodeBox.Text = string.Empty;
            NameBox.Text = string.Empty;
            BarcodeBox.Text = string.Empty;
            QrBox.Text = string.Empty;
            UnitCombo.Text = "Pcs";
            HsnSacCombo.Text = string.Empty;
            PriceBox.Text = "0.00";
            TaxCombo.Text = _ctx.Settings.DefaultTaxRate.ToString("0.##", CultureInfo.InvariantCulture);
            StockBox.Text = string.Empty;
            LowStockBox.Text = string.Empty;
            ToggleActiveBtn.Visibility = Visibility.Collapsed;
            ItemsGrid.SelectedItem = null;
        }

        private void SearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { LoadItems(); e.Handled = true; }
        }

        private void Search_Click(object sender, RoutedEventArgs e) => LoadItems();
        private void FilterChanged(object sender, RoutedEventArgs e) => LoadItems();
        private void ShowEditorPanel()
        {
            EditorPanel.Visibility = Visibility.Visible;
            EditorSpacerCol.Width = new GridLength(14);
            EditorCol.Width = new GridLength(1.0, GridUnitType.Star);
            NewItemBtn.Visibility = Visibility.Collapsed;
        }

        private void HideEditorPanel()
        {
            EditorPanel.Visibility = Visibility.Collapsed;
            EditorSpacerCol.Width = new GridLength(0);
            EditorCol.Width = new GridLength(0);
            NewItemBtn.Visibility = Visibility.Visible;
            ItemsGrid.SelectedItem = null;
        }

        private void CloseEditor_Click(object sender, RoutedEventArgs e) => HideEditorPanel();

        private void NewItem_Click(object sender, RoutedEventArgs e)
        {
            ResetEditor();
            ShowEditorPanel();
            CodeBox.Focus();
        }

        private void ItemsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!(ItemsGrid.SelectedItem is Item selected)) return;
            ShowEditorPanel();
            _editingItem = selected;
            EditorTitle.Text = $"Edit Item: {selected.ItemCode}";
            CodeBox.Text = selected.ItemCode;
            NameBox.Text = selected.Name;
            BarcodeBox.Text = selected.BarcodeValue ?? string.Empty;
            QrBox.Text = selected.QRValue ?? string.Empty;
            UnitCombo.Text = selected.Unit;
            HsnSacCombo.Text = selected.HsnSacCode ?? string.Empty;
            PriceBox.Text = selected.SellingPrice.ToString("0.00", CultureInfo.InvariantCulture);
            TaxCombo.Text = selected.TaxRate.ToString("0.##", CultureInfo.InvariantCulture);
            StockBox.Text = selected.StockQuantity?.ToString("0.##", CultureInfo.InvariantCulture) ?? string.Empty;
            LowStockBox.Text = selected.LowStockThreshold?.ToString("0.##", CultureInfo.InvariantCulture) ?? string.Empty;

            ToggleActiveBtn.Visibility = Visibility.Visible;
            ToggleActiveBtn.Content = selected.IsActive ? "Deactivate" : "Reactivate";
        }

        private void SaveItem_Click(object sender, RoutedEventArgs e)
        {
            if (!decimal.TryParse(PriceBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var price) || price < 0m)
            {
                MessageBox.Show("Enter a valid non-negative selling price.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!decimal.TryParse(TaxCombo.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var tax) || tax < 0m || tax > 100m)
            {
                MessageBox.Show("Enter a valid tax rate between 0 and 100.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            decimal? stock = null;
            if (!string.IsNullOrWhiteSpace(StockBox.Text))
            {
                if (!decimal.TryParse(StockBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var sVal))
                {
                    MessageBox.Show("Enter a valid numeric stock quantity or leave blank.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                stock = sVal;
            }

            decimal? lowStock = null;
            if (!string.IsNullOrWhiteSpace(LowStockBox.Text))
            {
                if (!decimal.TryParse(LowStockBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var lsVal))
                {
                    MessageBox.Show("Enter a valid numeric low-stock threshold or leave blank.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                lowStock = lsVal;
            }

            try
            {
                var itemCode = CodeBox.Text?.Trim();
                if (string.IsNullOrWhiteSpace(itemCode))
                {
                    itemCode = $"ITM-{DateTime.Now:HHmmss}";
                }
                _editingItem.ItemCode = itemCode;
                _editingItem.Name = NameBox.Text?.Trim();
                _editingItem.BarcodeValue = BarcodeBox.Text?.Trim();
                _editingItem.QRValue = QrBox.Text?.Trim();
                _editingItem.Unit = string.IsNullOrWhiteSpace(UnitCombo.Text) ? "Pcs" : UnitCombo.Text.Trim();
                _editingItem.HsnSacCode = HsnSacCombo.Text?.Trim() ?? string.Empty;
                _editingItem.SellingPrice = price;
                _editingItem.TaxRate = tax;
                _editingItem.StockQuantity = stock;
                _editingItem.LowStockThreshold = lowStock;

                _ctx.ItemRepo.Save(_editingItem);
                _shell.SetStatus($"Saved item '{_editingItem.ItemCode} - {_editingItem.Name}'");
                LoadItems();
                ResetEditor();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Save Item Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void ToggleActive_Click(object sender, RoutedEventArgs e)
        {
            if (_editingItem == null || _editingItem.ItemId == 0) return;

            var targetState = !_editingItem.IsActive;
            var actionWord = targetState ? "reactivate" : "deactivate";
            var confirm = MessageBox.Show($"Are you sure you want to {actionWord} '{_editingItem.Name}'?",
                "Confirm", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;

            _ctx.ItemRepo.SetActive(_editingItem.ItemId, targetState);
            LoadItems();
            ResetEditor();
        }

        private void Import_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new ImportItemsWindow(_ctx) { Owner = _shell };
            if (dlg.ShowDialog() == true)
            {
                LoadItems();
            }
        }
    }
}
