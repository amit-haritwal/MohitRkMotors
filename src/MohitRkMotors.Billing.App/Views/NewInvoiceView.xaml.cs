using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using MohitRkMotors.Billing.App.Infrastructure;
using MohitRkMotors.Billing.App.Printing;
using MohitRkMotors.Billing.App.Services;
using MohitRkMotors.Billing.Core.Models;
using MohitRkMotors.Billing.Core.Services;

namespace MohitRkMotors.Billing.App.Views
{
    public class EditableInvoiceLine : ObservableObject
    {
        private int _serialNumber;
        private string _itemCodeSnapshot = string.Empty;
        private string _descriptionSnapshot = string.Empty;
        private string _hsnSacSnapshot = string.Empty;
        private decimal _quantity = 1m;
        private string _unit = "Pcs";
        private decimal _unitPrice;
        private decimal _discountPercent;
        private decimal _taxRate;
        private decimal _discountAmount;
        private decimal _taxAmount;
        private decimal _lineTotal;

        public long? ItemId { get; set; }
        public decimal CatalogTaxRate { get; set; }

        public int SerialNumber
        {
            get => _serialNumber;
            set => SetProperty(ref _serialNumber, value);
        }

        public string ItemCodeSnapshot
        {
            get => _itemCodeSnapshot;
            set => SetProperty(ref _itemCodeSnapshot, value);
        }

        public string DescriptionSnapshot
        {
            get => _descriptionSnapshot;
            set => SetProperty(ref _descriptionSnapshot, value);
        }

        public string HsnSacSnapshot
        {
            get => _hsnSacSnapshot;
            set => SetProperty(ref _hsnSacSnapshot, value);
        }

        public decimal Quantity
        {
            get => _quantity;
            set => SetProperty(ref _quantity, value);
        }

        public string Unit
        {
            get => _unit;
            set => SetProperty(ref _unit, value);
        }

        public decimal UnitPrice
        {
            get => _unitPrice;
            set => SetProperty(ref _unitPrice, value);
        }

        public decimal DiscountPercent
        {
            get => _discountPercent;
            set => SetProperty(ref _discountPercent, value);
        }

        public decimal TaxRate
        {
            get => _taxRate;
            set => SetProperty(ref _taxRate, value);
        }

        public decimal DiscountAmount
        {
            get => _discountAmount;
            set => SetProperty(ref _discountAmount, value);
        }

        public decimal TaxAmount
        {
            get => _taxAmount;
            set => SetProperty(ref _taxAmount, value);
        }

        public decimal LineTotal
        {
            get => _lineTotal;
            set => SetProperty(ref _lineTotal, value);
        }
    }

    public partial class NewInvoiceView : UserControl
    {
        private readonly AppContextService _ctx;
        private readonly MainWindow _shell;
        private readonly ObservableCollection<EditableInvoiceLine> _lines = new ObservableCollection<EditableInvoiceLine>();
        private readonly bool _isUiReady;
        private bool _isRecalculating;
        private bool _isAddingFromPicker;
        private bool _isFillingProfile;
        private bool _isSaved;
        private long? _editingInvoiceId;
        private string _editingInvoiceNumber;
        private long? _sourceQuotationId;

        public NewInvoiceView(AppContextService ctx, MainWindow shell, Invoice editingInvoice = null, bool isDraftFromQuotation = false, long? sourceQuotationId = null)
        {
            _ctx = ctx;
            _shell = shell;
            InitializeComponent();
            _isUiReady = true;

            LinesGrid.ItemsSource = _lines;
            LoadInitialState();

            if (editingInvoice != null)
            {
                LoadEditingInvoice(editingInvoice);
                if (isDraftFromQuotation)
                {
                    _editingInvoiceId = null;
                    _editingInvoiceNumber = null;
                    _sourceQuotationId = sourceQuotationId;
                    InvoiceNumberText.Text = _ctx.InvoiceRepo.PreviewNextInvoiceNumber(_ctx.Settings, DateTime.Today, GetSelectedBillType());
                    SaveBtn.Content = "Save Bill";
                    SavePrintBtn.Content = "Save & Print";
                    SaveAndNewBtn.Visibility = Visibility.Visible;
                }
            }
        }

        private void LoadInitialState()
        {
            _ctx.ReloadSettings();
            HeaderBusinessText.Text = _ctx.Settings.BusinessName;
            HeaderAddressText.Text = string.Join(" | ", new[] { _ctx.Settings.Address, _ctx.Settings.Phone }.Where(s => !string.IsNullOrWhiteSpace(s)));
            InvoiceDatePicker.SelectedDate = DateTime.Today;
            BillTypeCombo.SelectedIndex = _ctx.Settings.DefaultBillType == BillType.TaxInvoice ? 1 : 0;
            InvoiceNumberText.Text = _ctx.InvoiceRepo.PreviewNextInvoiceNumber(_ctx.Settings, DateTime.Today, GetSelectedBillType());
            PlaceOfSupplyCombo.ItemsSource = IndianStates.All;
            PlaceOfSupplyCombo.Text = _ctx.Settings.BusinessStateCodeAndName;
            InterStateCheck.IsChecked = false;

            PaymentQuickCombo.SelectedIndex = string.Equals(_ctx.Settings.DefaultPaymentStatus, "Full", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            foreach (ComboBoxItem modeItem in PaymentModeCombo.Items)
            {
                if (string.Equals(modeItem.Content?.ToString(), _ctx.Settings.DefaultPaymentMode, StringComparison.OrdinalIgnoreCase))
                {
                    PaymentModeCombo.SelectedItem = modeItem;
                    break;
                }
            }
            if (PaymentModeCombo.SelectedIndex < 0) PaymentModeCombo.SelectedIndex = 0;
            ShowPaymentOnBillCheck.IsChecked = _ctx.Settings.EnablePaymentTracking;

            var items = _ctx.ItemRepo.GetAll(includeInactive: false);
            ItemPickerCombo.ItemsSource = items;

            ApplyBillVariantVisibility();
            RecalculateTotals();
            Loaded += (s, e) => CustomerNameBox.Focus();
        }

        private BillType GetSelectedBillType()
        {
            var tag = (BillTypeCombo?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            return tag == "TaxInvoice" ? BillType.TaxInvoice : BillType.Estimate;
        }

        private void BillTypeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isUiReady) return;
            if (_editingInvoiceId.HasValue)
            {
                InvoiceNumberText.Text = _editingInvoiceNumber;
            }
            else
            {
                var date = InvoiceDatePicker?.SelectedDate ?? DateTime.Today;
                InvoiceNumberText.Text = _ctx.InvoiceRepo.PreviewNextInvoiceNumber(_ctx.Settings, date, GetSelectedBillType());
            }
            ApplyBillVariantVisibility();
            RecalculateTotals();
        }

        private void LoadEditingInvoice(Invoice inv)
        {
            _isRecalculating = true;
            try
            {
                _editingInvoiceId = inv.InvoiceId;
                _editingInvoiceNumber = inv.InvoiceNumber;

                BillTypeCombo.SelectedIndex = inv.BillType == BillType.TaxInvoice ? 1 : 0;
                InvoiceNumberText.Text = inv.InvoiceNumber;
                InvoiceDatePicker.SelectedDate = inv.InvoiceDate.Date;

                CustomerNameBox.Text = inv.CustomerNameSnapshot ?? string.Empty;
                PhoneBox.Text = inv.CustomerPhoneSnapshot ?? string.Empty;
                VehicleBox.Text = inv.VehicleNumberSnapshot ?? string.Empty;
                VehicleNameBox.Text = inv.VehicleNameSnapshot ?? string.Empty;
                KilometersBox.Text = inv.KilometersSnapshot ?? string.Empty;
                AddressBox.Text = inv.CustomerAddressSnapshot ?? string.Empty;
                CustomerGstinBox.Text = inv.CustomerGstinSnapshot ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(inv.PlaceOfSupply))
                    PlaceOfSupplyCombo.Text = inv.PlaceOfSupply;
                InterStateCheck.IsChecked = inv.IsInterState;
                IsReverseChargeCheck.IsChecked = inv.IsReverseCharge;
                NotesBox.Text = inv.Notes ?? string.Empty;
                JobCardBox.Text = inv.JobCardNumber ?? string.Empty;
                ChassisBox.Text = inv.ChassisOrEngineNumber ?? string.Empty;
                NextServiceDueBox.Text = inv.NextServiceDue ?? string.Empty;
                InsuranceShipToBox.Text = inv.InsuranceOrShipToDetails ?? string.Empty;

                InvoiceDiscountBox.Text = inv.InvoiceDiscountPercent.ToString("0.##", CultureInfo.InvariantCulture);
                PaidServiceBox.Text = inv.PaidServiceAmount.ToString("0.##", CultureInfo.InvariantCulture);
                AmountPaidBox.Text = inv.AmountPaid.ToString("0.##", CultureInfo.InvariantCulture);

                foreach (ComboBoxItem item in PaymentModeCombo.Items)
                {
                    if (string.Equals(item.Content?.ToString(), inv.PaymentMode, StringComparison.OrdinalIgnoreCase))
                    {
                        PaymentModeCombo.SelectedItem = item;
                        break;
                    }
                }

                if (inv.AmountPaid <= 0.009m)
                    PaymentQuickCombo.SelectedIndex = 0;
                else if (inv.BalanceDue <= 0.009m)
                    PaymentQuickCombo.SelectedIndex = 1;
                else
                    PaymentQuickCombo.SelectedIndex = 2;

                ShowPaymentOnBillCheck.IsChecked = inv.ShowPaymentOnBill ?? _ctx.Settings.EnablePaymentTracking;

                if (inv.Payments != null && inv.Payments.Count > 1)
                {
                    PaymentQuickCombo.IsEnabled = false;
                    AmountPaidBox.IsEnabled = false;
                    PaymentModeCombo.IsEnabled = false;
                    PaymentQuickCombo.ToolTip = "Multiple installments recorded — manage payments in Bill Details";
                    AmountPaidBox.ToolTip = "Multiple installments recorded — manage payments in Bill Details";
                }

                _lines.Clear();
                foreach (var item in inv.Items)
                {
                    AddLineInternal(new EditableInvoiceLine
                    {
                        ItemId = item.ItemId,
                        ItemCodeSnapshot = item.ItemCodeSnapshot ?? string.Empty,
                        DescriptionSnapshot = item.DescriptionSnapshot ?? string.Empty,
                        HsnSacSnapshot = item.HsnSacSnapshot ?? string.Empty,
                        Quantity = item.Quantity,
                        Unit = string.IsNullOrWhiteSpace(item.Unit) ? "Pcs" : item.Unit,
                        UnitPrice = item.UnitPrice,
                        DiscountPercent = item.DiscountPercent,
                        TaxRate = item.TaxRate,
                        CatalogTaxRate = item.TaxRate
                    });
                }

                SaveBtn.Content = "Update Bill";
                SavePrintBtn.Content = "Update & Print";
                SaveAndNewBtn.Visibility = Visibility.Collapsed;
            }
            finally
            {
                _isRecalculating = false;
            }

            ApplyBillVariantVisibility();
            RecalculateTotals();
        }

        private void ApplyBillVariantVisibility()
        {
            if (TaxLabelText == null || TaxTotalText == null || TaxColumn == null || HsnColumn == null || GstCustomerFieldsPanel == null)
                return;

            var isGst = GetSelectedBillType() == BillType.TaxInvoice;
            var vis = isGst ? Visibility.Visible : Visibility.Collapsed;
            TaxLabelText.Visibility = vis;
            TaxTotalText.Visibility = vis;
            TaxColumn.Visibility = vis;
            HsnColumn.Visibility = vis;
            GstCustomerFieldsPanel.Visibility = vis;

            if (isGst)
            {
                foreach (var line in _lines)
                {
                    if (line.TaxRate <= 0m)
                        line.TaxRate = line.CatalogTaxRate > 0m ? line.CatalogTaxRate : _ctx.Settings.DefaultTaxRate;
                }
            }
        }

        // --- Live Autocomplete for Customer Name, Phone, and Vehicle Number ---

        private void ProfileField_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isUiReady || _isFillingProfile) return;

            var tb = sender as TextBox;
            if (tb == null) return;

            GetPopupAndFieldType(tb, out var popup, out var list, out var fieldType);
            if (popup == null || list == null) return;

            var text = tb.Text?.Trim();
            if (string.IsNullOrEmpty(text))
            {
                popup.IsOpen = false;
                return;
            }

            var matches = _ctx.CustomerRepo.LookupProfiles(text, fieldType, limit: 8);
            if (matches.Count > 0)
            {
                list.ItemsSource = matches;
                popup.IsOpen = true;
            }
            else
            {
                popup.IsOpen = false;
            }
        }

        private void ProfileBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            var tb = sender as TextBox;
            GetPopupAndFieldType(tb, out var popup, out var list, out _);
            if (popup == null || list == null) return;

            if (e.Key == Key.Down && popup.IsOpen && list.Items.Count > 0)
            {
                list.SelectedIndex = 0;
                list.Focus();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && popup.IsOpen)
            {
                popup.IsOpen = false;
                e.Handled = true;
            }
        }

        private void ProfileBox_LostFocus(object sender, RoutedEventArgs e)
        {
            var tb = sender as TextBox;
            GetPopupAndFieldType(tb, out var popup, out var list, out _);
            if (popup == null || list == null) return;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!list.IsKeyboardFocusWithin && !tb.IsKeyboardFocusWithin)
                    popup.IsOpen = false;
            }));
        }

        private void SuggestList_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (sender is ListBox lb && lb.SelectedItem is CustomerVehicleProfile profile)
            {
                ApplySelectedProfile(profile);
            }
        }

        private void SuggestList_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && sender is ListBox lb && lb.SelectedItem is CustomerVehicleProfile profile)
            {
                ApplySelectedProfile(profile);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                CloseAllProfilePopups();
                e.Handled = true;
            }
        }

        private void ApplySelectedProfile(CustomerVehicleProfile profile)
        {
            _isFillingProfile = true;
            try
            {
                CustomerNameBox.Text = profile.Name ?? string.Empty;
                PhoneBox.Text = profile.Phone ?? string.Empty;
                VehicleBox.Text = profile.VehicleNumber ?? string.Empty;
                VehicleNameBox.Text = profile.VehicleName ?? string.Empty;
                AddressBox.Text = profile.Address ?? string.Empty;
                CustomerGstinBox.Text = profile.GSTIN ?? string.Empty;
                CloseAllProfilePopups();
                ScanFeedbackText.Text = $"Loaded previous details for '{profile.Name}'. You can edit phone/name anytime.";
            }
            finally
            {
                _isFillingProfile = false;
            }
        }

        private void CloseAllProfilePopups()
        {
            if (NameSuggestPopup != null) NameSuggestPopup.IsOpen = false;
            if (PhoneSuggestPopup != null) PhoneSuggestPopup.IsOpen = false;
            if (VehicleSuggestPopup != null) VehicleSuggestPopup.IsOpen = false;
        }

        private void GetPopupAndFieldType(TextBox tb, out Popup popup, out ListBox list, out string fieldType)
        {
            if (tb == CustomerNameBox)
            {
                popup = NameSuggestPopup;
                list = NameSuggestList;
                fieldType = "Name";
            }
            else if (tb == PhoneBox)
            {
                popup = PhoneSuggestPopup;
                list = PhoneSuggestList;
                fieldType = "Phone";
            }
            else if (tb == VehicleBox)
            {
                popup = VehicleSuggestPopup;
                list = VehicleSuggestList;
                fieldType = "Vehicle";
            }
            else
            {
                popup = null;
                list = null;
                fieldType = "Name";
            }
        }

        // --- Item Search & Auto-Add Picker (Name, Code, HSN/SAC) ---

        private void ItemPickerCombo_PreviewKeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Up || e.Key == Key.Down || e.Key == Key.Enter || e.Key == Key.Escape)
                return;

            var query = ItemPickerCombo.Text?.Trim() ?? string.Empty;
            var view = System.Windows.Data.CollectionViewSource.GetDefaultView(ItemPickerCombo.ItemsSource);
            if (view == null) return;

            if (string.IsNullOrEmpty(query))
            {
                view.Filter = null;
            }
            else
            {
                view.Filter = obj =>
                {
                    if (!(obj is Item it)) return false;
                    return (it.Name != null && it.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                           (it.ItemCode != null && it.ItemCode.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                           (it.HsnSacCode != null && it.HsnSacCode.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
                };
            }
            ItemPickerCombo.IsDropDownOpen = true;
        }

        private void ItemPickerCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isUiReady || _isAddingFromPicker) return;
            if (ItemPickerCombo.SelectedItem is Item selected)
            {
                _isAddingFromPicker = true;
                try
                {
                    AddCatalogItem(selected);
                    ScanFeedbackText.Text = $"Added '{selected.Name}' ({selected.ItemCode})";
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        ItemPickerCombo.SelectedItem = null;
                        ItemPickerCombo.Text = string.Empty;
                    }));
                }
                finally
                {
                    _isAddingFromPicker = false;
                }
            }
        }

        private void ItemPickerCombo_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;

            if (ItemPickerCombo.SelectedItem is Item item)
            {
                AddCatalogItem(item);
                ItemPickerCombo.SelectedItem = null;
                ItemPickerCombo.Text = string.Empty;
                return;
            }

            var typed = ItemPickerCombo.Text?.Trim();
            if (string.IsNullOrEmpty(typed)) return;

            var byCode = _ctx.ItemRepo.ResolveByScanCode(typed) ??
                         _ctx.ItemRepo.GetAll(false, typed).FirstOrDefault();
            if (byCode != null)
            {
                AddCatalogItem(byCode);
                ScanFeedbackText.Text = $"Added '{byCode.Name}' ({byCode.ItemCode})";
                ItemPickerCombo.Text = string.Empty;
            }
            else
            {
                AddLineInternal(new EditableInvoiceLine
                {
                    ItemCodeSnapshot = string.Empty,
                    DescriptionSnapshot = typed,
                    HsnSacSnapshot = _ctx.Settings.DefaultServiceSacCode,
                    Quantity = 1m,
                    Unit = "Pcs",
                    UnitPrice = 0m,
                    TaxRate = GetSelectedBillType() == BillType.TaxInvoice ? _ctx.Settings.DefaultTaxRate : 0m
                });
                ScanFeedbackText.Text = $"Added '{typed}' — enter price in the table.";
                ItemPickerCombo.Text = string.Empty;
            }
        }

        private void AddCatalogItem(Item item)
        {
            var existing = _lines.FirstOrDefault(l => l.ItemId == item.ItemId);
            if (existing != null)
            {
                existing.Quantity += 1m;
            }
            else
            {
                var isGst = GetSelectedBillType() == BillType.TaxInvoice;
                var itemGstRate = item.TaxRate > 0m ? item.TaxRate : _ctx.Settings.DefaultTaxRate;
                AddLineInternal(new EditableInvoiceLine
                {
                    ItemId = item.ItemId,
                    CatalogTaxRate = itemGstRate,
                    ItemCodeSnapshot = item.ItemCode,
                    DescriptionSnapshot = item.Name,
                    HsnSacSnapshot = string.IsNullOrWhiteSpace(item.HsnSacCode) ? _ctx.Settings.DefaultServiceSacCode : item.HsnSacCode,
                    Quantity = 1m,
                    Unit = item.Unit,
                    UnitPrice = item.SellingPrice,
                    TaxRate = isGst ? itemGstRate : 0m
                });
            }

            RecalculateTotals();
        }

        private void AddCustomLine_Click(object sender, RoutedEventArgs e)
        {
            AddLineInternal(new EditableInvoiceLine
            {
                ItemCodeSnapshot = string.Empty,
                DescriptionSnapshot = string.Empty,
                HsnSacSnapshot = _ctx.Settings.DefaultServiceSacCode,
                Quantity = 1m,
                Unit = "Pcs",
                UnitPrice = 0m,
                TaxRate = GetSelectedBillType() == BillType.TaxInvoice ? _ctx.Settings.DefaultTaxRate : 0m
            });
            RecalculateTotals();
        }

        private void AddLineInternal(EditableInvoiceLine line)
        {
            line.PropertyChanged += Line_PropertyChanged;
            _lines.Add(line);
            RenumberSerials();
        }

        private static bool IsBlankLine(EditableInvoiceLine line)
        {
            return line != null &&
                   !line.ItemId.HasValue &&
                   string.IsNullOrWhiteSpace(line.DescriptionSnapshot) &&
                   string.IsNullOrWhiteSpace(line.ItemCodeSnapshot) &&
                   line.UnitPrice == 0m;
        }

        private void RenumberSerials()
        {
            for (var i = 0; i < _lines.Count; i++)
            {
                _lines[i].SerialNumber = i + 1;
            }
        }

        private void Line_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (_isRecalculating) return;
            if (e.PropertyName == nameof(EditableInvoiceLine.Quantity) ||
                e.PropertyName == nameof(EditableInvoiceLine.UnitPrice) ||
                e.PropertyName == nameof(EditableInvoiceLine.DiscountPercent) ||
                e.PropertyName == nameof(EditableInvoiceLine.TaxRate))
            {
                RecalculateTotals();
            }
        }

        private void RemoveLine_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is EditableInvoiceLine line)
            {
                line.PropertyChanged -= Line_PropertyChanged;
                _lines.Remove(line);
                RenumberSerials();
                RecalculateTotals();
            }
        }

        private void LinesGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(RecalculateTotals));
        }

        private void TotalsCheck_Changed(object sender, RoutedEventArgs e)
        {
            if (!_isUiReady || _isRecalculating) return;
            RecalculateTotals();
        }

        private void TotalsInput_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isUiReady || _isRecalculating) return;
            if (sender == AmountPaidBox && PaymentQuickCombo != null && PaymentQuickCombo.SelectedIndex != 2)
            {
                _isRecalculating = true;
                PaymentQuickCombo.SelectedIndex = 2; // Switch to Custom when user types an amount
                _isRecalculating = false;
            }
            RecalculateTotals();
        }

        private Invoice BuildInvoiceModel()
        {
            var selectedDate = InvoiceDatePicker.SelectedDate ?? DateTime.Today;
            var invoiceDateTime = selectedDate.Date.Add(DateTime.Now.TimeOfDay);
            var billType = GetSelectedBillType();

            decimal.TryParse(InvoiceDiscountBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var invDiscPct);
            decimal.TryParse(PaidServiceBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var paidService);
            decimal.TryParse(AmountPaidBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var paid);

            var invoice = new Invoice
            {
                InvoiceId = _editingInvoiceId ?? 0,
                InvoiceNumber = _editingInvoiceNumber,
                InvoiceDate = invoiceDateTime,
                BillType = billType,
                CustomerNameSnapshot = CustomerNameBox.Text?.Trim() ?? string.Empty,
                CustomerPhoneSnapshot = PhoneBox.Text?.Trim() ?? string.Empty,
                VehicleNumberSnapshot = VehicleBox.Text?.Trim() ?? string.Empty,
                KilometersSnapshot = KilometersBox.Text?.Trim() ?? string.Empty,
                VehicleNameSnapshot = VehicleNameBox.Text?.Trim() ?? string.Empty,
                CustomerAddressSnapshot = AddressBox.Text?.Trim() ?? string.Empty,
                CustomerGstinSnapshot = billType == BillType.TaxInvoice ? (CustomerGstinBox.Text?.Trim().ToUpperInvariant() ?? string.Empty) : string.Empty,
                PlaceOfSupply = billType == BillType.TaxInvoice
                    ? (string.IsNullOrWhiteSpace(PlaceOfSupplyCombo.Text) ? _ctx.Settings.BusinessStateCodeAndName : PlaceOfSupplyCombo.Text.Trim())
                    : string.Empty,
                IsInterState = billType == BillType.TaxInvoice && InterStateCheck.IsChecked == true,
                IsReverseCharge = billType == BillType.TaxInvoice && IsReverseChargeCheck?.IsChecked == true,
                Notes = NotesBox.Text?.Trim() ?? string.Empty,
                JobCardNumber = JobCardBox?.Text?.Trim() ?? string.Empty,
                ChassisOrEngineNumber = ChassisBox?.Text?.Trim().ToUpperInvariant() ?? string.Empty,
                NextServiceDue = NextServiceDueBox?.Text?.Trim() ?? string.Empty,
                InsuranceOrShipToDetails = InsuranceShipToBox?.Text?.Trim() ?? string.Empty,
                InvoiceDiscountPercent = invDiscPct,
                PaidServiceAmount = Math.Max(0m, paidService),
                AmountPaid = Math.Max(0m, paid),
                PaymentMode = (PaymentModeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Cash",
                ShowPaymentOnBill = ShowPaymentOnBillCheck?.IsChecked == true,
                Status = InvoiceStatus.Final
            };

            foreach (var l in _lines)
            {
                if (IsBlankLine(l)) continue;
                invoice.Items.Add(new InvoiceItem
                {
                    ItemId = l.ItemId,
                    ItemCodeSnapshot = l.ItemCodeSnapshot,
                    DescriptionSnapshot = l.DescriptionSnapshot,
                    HsnSacSnapshot = billType == BillType.TaxInvoice ? (l.HsnSacSnapshot ?? string.Empty) : string.Empty,
                    Quantity = l.Quantity,
                    Unit = l.Unit,
                    UnitPrice = l.UnitPrice,
                    DiscountPercent = l.DiscountPercent,
                    TaxRate = billType == BillType.TaxInvoice ? l.TaxRate : 0m
                });
            }

            return invoice;
        }

        private void RecalculateTotals()
        {
            if (!_isUiReady || _isRecalculating || SubtotalText == null || PaidServiceBox == null || AmountPaidBox == null || BalanceDueText == null)
                return;

            _isRecalculating = true;
            try
            {
                var invoice = BuildInvoiceModel();
                var summary = InvoiceCalculator.CalculateInvoice(
                    invoice,
                    _ctx.Settings.TaxMode,
                    _ctx.Settings.DiscountStage,
                    _ctx.Settings.RoundGrandTotalToNearestRupee,
                    _ctx.Settings.DefaultTaxRate);

                for (var i = 0; i < _lines.Count && i < invoice.Items.Count; i++)
                {
                    _lines[i].DiscountAmount = invoice.Items[i].DiscountAmount;
                    _lines[i].TaxAmount = invoice.Items[i].TaxAmount;
                    _lines[i].LineTotal = invoice.Items[i].LineTotal;
                }

                var cur = _ctx.Settings.CurrencySymbol;
                SubtotalText.Text = $"{cur}{summary.Subtotal:0.00}";
                DiscountTotalText.Text = $"-{cur}{summary.DiscountTotal:0.00}";
                PaidServiceText.Text = $"{cur}{invoice.PaidServiceAmount:0.00}";
                TaxTotalText.Text = $"{cur}{summary.TaxTotal:0.00}";
                GrandTotalText.Text = $"{cur}{summary.GrandTotal:0.00}";

                var payTag = (PaymentQuickCombo?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
                if (payTag == "Full")
                {
                    AmountPaidBox.Text = summary.GrandTotal.ToString("0.00", CultureInfo.InvariantCulture);
                    invoice.AmountPaid = summary.GrandTotal;
                    invoice.BalanceDue = 0m;
                }
                else if (payTag == "Unpaid")
                {
                    AmountPaidBox.Text = "0";
                    invoice.AmountPaid = 0m;
                    invoice.BalanceDue = summary.GrandTotal;
                }

                if (invoice.BalanceDue <= 0.009m && summary.GrandTotal > 0m)
                {
                    BalanceDueText.Text = "Paid (100%)";
                    BalanceDueText.Foreground = System.Windows.Media.Brushes.DarkGreen;
                }
                else if (invoice.AmountPaid > 0.009m)
                {
                    BalanceDueText.Text = $"Partial | Bal: {cur}{invoice.BalanceDue:0.00}";
                    BalanceDueText.Foreground = System.Windows.Media.Brushes.DarkOrange;
                }
                else
                {
                    BalanceDueText.Text = $"Unpaid | Bal: {cur}{invoice.BalanceDue:0.00}";
                    BalanceDueText.Foreground = System.Windows.Media.Brushes.Crimson;
                }
            }
            finally
            {
                _isRecalculating = false;
            }
        }

        private void PaymentQuickCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isUiReady || _isRecalculating) return;
            RecalculateTotals();
        }

        private void CustomerGstinBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isUiReady) return;
            var gstin = CustomerGstinBox.Text?.Trim() ?? string.Empty;
            if (gstin.Length >= 2)
            {
                var matchedState = IndianStates.FindByStateCode(gstin.Substring(0, 2));
                if (!string.IsNullOrEmpty(matchedState))
                {
                    PlaceOfSupplyCombo.Text = matchedState;
                    InterStateCheck.IsChecked = IndianStates.IsInterStateSupply(_ctx.Settings.BusinessStateCodeAndName, matchedState);
                }
            }
        }

        private void PlaceOfSupplyCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isUiReady) return;
            var pos = (PlaceOfSupplyCombo.SelectedItem as string) ?? PlaceOfSupplyCombo.Text;
            if (!string.IsNullOrWhiteSpace(pos))
                InterStateCheck.IsChecked = IndianStates.IsInterStateSupply(_ctx.Settings.BusinessStateCodeAndName, pos);
        }

        private Invoice SaveCurrentInvoice()
        {
            LinesGrid.CommitEdit(DataGridEditingUnit.Cell, true);
            LinesGrid.CommitEdit(DataGridEditingUnit.Row, true);
            RecalculateTotals();

            if (string.IsNullOrWhiteSpace(CustomerNameBox.Text))
            {
                MessageBox.Show("Please enter the Customer Name.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                CustomerNameBox.Focus();
                return null;
            }

            var activeLines = _lines.Where(l => !IsBlankLine(l)).ToList();
            if (activeLines.Count == 0)
            {
                MessageBox.Show("Please add at least one item or service to the bill.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                ItemPickerCombo.Focus();
                return null;
            }

            foreach (var l in activeLines)
            {
                if (string.IsNullOrWhiteSpace(l.DescriptionSnapshot) || l.Quantity <= 0 || l.UnitPrice < 0)
                {
                    MessageBox.Show("Each line item must have a description, quantity > 0, and non-negative price.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return null;
                }
            }

            var invoice = BuildInvoiceModel();
            if (invoice.BillType == BillType.TaxInvoice)
            {
                if (!string.IsNullOrWhiteSpace(invoice.CustomerGstinSnapshot) && !IndianStates.IsValidGstinFormat(invoice.CustomerGstinSnapshot))
                {
                    var proceedGstin = MessageBox.Show(
                        $"Customer GSTIN '{invoice.CustomerGstinSnapshot}' does not match the standard 15-character GSTIN format.\nThis may fail GSTR-1 B2B upload. Save anyway?",
                        "GSTIN Format Check",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning);
                    if (proceedGstin != MessageBoxResult.Yes) return null;
                }

                if (activeLines.Any(l => string.IsNullOrWhiteSpace(l.HsnSacSnapshot)))
                {
                    var proceedHsn = MessageBox.Show(
                        "One or more items on this GST Tax Invoice are missing an HSN/SAC code (needed for GSTR-1 Table 12).\nContinue saving?",
                        "Missing HSN/SAC Check",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question);
                    if (proceedHsn != MessageBoxResult.Yes) return null;
                }
            }

            InvoiceCalculator.CalculateInvoice(
                invoice,
                _ctx.Settings.TaxMode,
                _ctx.Settings.DiscountStage,
                _ctx.Settings.RoundGrandTotalToNearestRupee,
                _ctx.Settings.DefaultTaxRate);

            try
            {
                var wasEditing = _editingInvoiceId.HasValue;
                var saved = wasEditing
                    ? _ctx.InvoiceRepo.UpdateInvoice(invoice, _ctx.Settings)
                    : _ctx.InvoiceRepo.CreateInvoice(invoice, _ctx.Settings);
                _isSaved = true;
                _editingInvoiceId = saved.InvoiceId;
                _editingInvoiceNumber = saved.InvoiceNumber;
                InvoiceNumberText.Text = saved.InvoiceNumber;

                if (!wasEditing && _sourceQuotationId.HasValue)
                {
                    try
                    {
                        _ctx.InsuranceQuotationRepo.UpdateStatus(_sourceQuotationId.Value, InsuranceQuotationStatus.ConvertedToBill, saved.InvoiceId);
                    }
                    catch { }
                    _sourceQuotationId = null;
                }

                if (_ctx.Settings.AutoSavePdfOnInvoiceSave)
                {
                    var pdfDir = string.IsNullOrWhiteSpace(_ctx.Settings.PermanentPdfFolder)
                        ? _ctx.Paths.DefaultPdfDirectory
                        : _ctx.Settings.PermanentPdfFolder;
                    var pdfPath = Path.Combine(pdfDir, $"{saved.InvoiceNumber.Replace('/', '-')}.pdf");
                    InvoicePdfExporter.ExportToPdf(saved, _ctx.Settings, pdfPath);
                }

                _shell.SetStatus($"{(wasEditing ? "Updated" : "Saved")} Bill {saved.InvoiceNumber} ({_ctx.Settings.CurrencySymbol}{saved.GrandTotal:0.00})");
                return saved;
            }
            catch (Exception ex)
            {
                _ctx.Logger.LogError("SaveInvoice", ex);
                MessageBox.Show($"Could not save bill: {ex.Message}", "Save Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return null;
            }
        }

        private void NewInvoiceView_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.P && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                e.Handled = true;
                SaveAndPreview_Click(sender, e);
            }
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            var saved = SaveCurrentInvoice();
            if (saved != null)
            {
                _shell.NavigateHome();
                MessageBox.Show($"Bill {saved.InvoiceNumber} saved successfully.", "Saved", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void SaveAndPreview_Click(object sender, RoutedEventArgs e)
        {
            var saved = SaveCurrentInvoice();
            if (saved != null)
            {
                var preview = new PrintPreviewWindow(saved, _ctx) { Owner = _shell };
                preview.ShowDialog();
                _shell.NavigateHome();
            }
        }

        private void SaveAndNew_Click(object sender, RoutedEventArgs e)
        {
            var saved = SaveCurrentInvoice();
            if (saved != null)
            {
                _shell.NavigateNewInvoice();
                MessageBox.Show($"Bill {saved.InvoiceNumber} saved. Ready for next bill.", "Saved", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            if (!_isSaved && _lines.Count > 0)
            {
                var confirm = MessageBox.Show("Discard unsaved bill items?", "Confirm Cancel", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (confirm != MessageBoxResult.Yes) return;
            }
            _shell.NavigateHome();
        }
    }
}
