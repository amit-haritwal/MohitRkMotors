using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Microsoft.Win32;
using MohitRkMotors.Billing.App.Infrastructure;
using MohitRkMotors.Billing.App.Printing;
using MohitRkMotors.Billing.App.Services;
using MohitRkMotors.Billing.Core.Models;
using MohitRkMotors.Billing.Core.Services;

namespace MohitRkMotors.Billing.App.Views
{
    public class EditableQuotationLine : ObservableObject
    {
        private int _serialNo;
        private string _particulars = string.Empty;
        private string _partMaterialType = string.Empty;
        private decimal _quantity = 1m;
        private decimal _partRate;
        private decimal _partsAmount;
        private decimal _openingFittingAmount;
        private decimal _dentingCuttingAmount;
        private decimal _paintingAmount;
        private decimal _lineTotal;
        private bool _isSyncing;

        public long? ItemId { get; set; }

        public int SerialNo
        {
            get => _serialNo;
            set => SetProperty(ref _serialNo, value);
        }

        public string Particulars
        {
            get => _particulars;
            set => SetProperty(ref _particulars, value);
        }

        public string PartMaterialType
        {
            get => _partMaterialType;
            set => SetProperty(ref _partMaterialType, value ?? string.Empty);
        }

        public decimal Quantity
        {
            get => _quantity;
            set
            {
                if (SetProperty(ref _quantity, Math.Max(0m, value)))
                {
                    if (!_isSyncing)
                    {
                        _isSyncing = true;
                        PartsAmount = InvoiceCalculator.RoundCurrency(_quantity * _partRate);
                        _isSyncing = false;
                    }
                    RecomputeLineTotal();
                }
            }
        }

        public decimal PartRate
        {
            get => _partRate;
            set
            {
                if (SetProperty(ref _partRate, Math.Max(0m, value)))
                {
                    if (!_isSyncing)
                    {
                        _isSyncing = true;
                        PartsAmount = InvoiceCalculator.RoundCurrency(_quantity * _partRate);
                        _isSyncing = false;
                    }
                    RecomputeLineTotal();
                }
            }
        }

        public decimal PartsAmount
        {
            get => _partsAmount;
            set
            {
                var rounded = InvoiceCalculator.RoundCurrency(Math.Max(0m, value));
                if (SetProperty(ref _partsAmount, rounded))
                {
                    if (!_isSyncing)
                    {
                        _isSyncing = true;
                        PartRate = _quantity > 0m ? InvoiceCalculator.RoundCurrency(_partsAmount / _quantity) : _partsAmount;
                        _isSyncing = false;
                    }
                    RecomputeLineTotal();
                }
            }
        }

        public decimal OpeningFittingAmount
        {
            get => _openingFittingAmount;
            set
            {
                if (SetProperty(ref _openingFittingAmount, InvoiceCalculator.RoundCurrency(Math.Max(0m, value))))
                    RecomputeLineTotal();
            }
        }

        public decimal DentingCuttingAmount
        {
            get => _dentingCuttingAmount;
            set
            {
                if (SetProperty(ref _dentingCuttingAmount, InvoiceCalculator.RoundCurrency(Math.Max(0m, value))))
                    RecomputeLineTotal();
            }
        }

        public decimal PaintingAmount
        {
            get => _paintingAmount;
            set
            {
                if (SetProperty(ref _paintingAmount, InvoiceCalculator.RoundCurrency(Math.Max(0m, value))))
                    RecomputeLineTotal();
            }
        }

        public decimal LineTotal
        {
            get => _lineTotal;
            set => SetProperty(ref _lineTotal, value);
        }

        public void SetInitialPartPrice(decimal qty, decimal rate, decimal partsAmt)
        {
            _isSyncing = true;
            _quantity = Math.Max(0m, qty);
            _partRate = Math.Max(0m, rate);
            _partsAmount = InvoiceCalculator.RoundCurrency(Math.Max(0m, partsAmt));
            _isSyncing = false;
            RecomputeLineTotal();
        }

        private void RecomputeLineTotal()
        {
            LineTotal = InvoiceCalculator.RoundCurrency(_partsAmount + _openingFittingAmount + _dentingCuttingAmount + _paintingAmount);
        }
    }

    public partial class InsuranceQuotationEditorView : UserControl
    {
        private static readonly string[] DefaultInsurerCompanies =
        {
            "HDFC Ergo General Insurance",
            "ICICI Lombard General Insurance",
            "Bajaj Allianz General Insurance",
            "Tata AIG General Insurance",
            "The New India Assurance Co. Ltd.",
            "United India Insurance Co. Ltd.",
            "National Insurance Co. Ltd.",
            "The Oriental Insurance Co. Ltd.",
            "Go Digit General Insurance",
            "Reliance General Insurance",
            "SBI General Insurance",
            "Cholamandalam MS General Insurance",
            "IFFCO Tokio General Insurance",
            "Future Generali India Insurance",
            "Royal Sundaram General Insurance",
            "Magma HDI General Insurance"
        };

        private readonly AppContextService _ctx;
        private readonly MainWindow _shell;
        private readonly ObservableCollection<EditableQuotationLine> _lines = new ObservableCollection<EditableQuotationLine>();
        private readonly bool _isUiReady;
        private bool _isRecalculating;
        private bool _isAddingFromPicker;
        private bool _isFillingProfile;
        private long? _editingQuotationId;
        private long? _selectedCustomerId;
        private long? _convertedInvoiceId;

        public InsuranceQuotationEditorView(AppContextService ctx, MainWindow shell, InsuranceQuotation initialOrEdit = null)
        {
            _ctx = ctx ?? throw new ArgumentNullException(nameof(ctx));
            _shell = shell ?? throw new ArgumentNullException(nameof(shell));

            InitializeComponent();

            MaterialTypeCol.ItemsSource = new[] { "", "Metal", "Plastic", "Glass", "Rubber", "Fibre", "Labour" };
            InsuranceCompanyCombo.ItemsSource = DefaultInsurerCompanies;
            QuoteLinesGrid.ItemsSource = _lines;

            _ctx.ReloadSettings();
            ItemPickerCombo.ItemsSource = _ctx.ItemRepo.GetAll(includeInactive: false);

            _isUiReady = true;

            if (initialOrEdit != null)
            {
                LoadQuotationIntoForm(initialOrEdit);
            }
            else
            {
                InitBlankForm();
            }

            RecalculateTotals();
            Loaded += (s, e) => CustomerNameBox.Focus();
        }

        private void InitBlankForm()
        {
            StageCombo.SelectedIndex = 0;
            StatusCombo.SelectedIndex = 0;
            QuotationNumberBox.Text = _ctx.InsuranceQuotationRepo.PreviewNextNumber(_ctx.Settings);
            QuotationDatePicker.SelectedDate = DateTime.Today;
            TermsBox.Text = _ctx.Settings.InsuranceQuotationTerms;
            PartsGstBox.Text = _ctx.Settings.DefaultTaxRate > 0m
                ? _ctx.Settings.DefaultTaxRate.ToString("0.##", CultureInfo.InvariantCulture)
                : "18";
            LabourGstBox.Text = "18";
            IncludeGstCheck.IsChecked = false;
            AddLineInternal(new EditableQuotationLine { Quantity = 1m });
        }

        private void LoadQuotationIntoForm(InsuranceQuotation q)
        {
            _isRecalculating = true;
            try
            {
                _editingQuotationId = q.QuotationId > 0 ? q.QuotationId : (long?)null;
                _selectedCustomerId = q.CustomerId;
                _convertedInvoiceId = q.ConvertedInvoiceId;

                EditorTitleText.Text = _editingQuotationId.HasValue
                    ? $"Edit Insurance Quotation #{q.QuotationNumber}"
                    : (q.EstimateStage == InsuranceEstimateStage.Supplementary ? "New Supplementary Insurance Quotation" : "New Insurance Quotation");

                SaveBtn.Content = _editingQuotationId.HasValue ? "Update Quotation" : "Save Quotation";

                StageCombo.SelectedIndex = q.EstimateStage == InsuranceEstimateStage.Supplementary ? 1 : 0;
                SelectStatusCombo(q.Status);
                QuotationNumberBox.Text = string.IsNullOrWhiteSpace(q.QuotationNumber)
                    ? _ctx.InsuranceQuotationRepo.PreviewNextNumber(_ctx.Settings)
                    : q.QuotationNumber;
                QuotationDatePicker.SelectedDate = q.QuotationDate == default(DateTime) ? DateTime.Today : q.QuotationDate.Date;

                CustomerNameBox.Text = q.CustomerName ?? string.Empty;
                AddressBox.Text = q.Address ?? string.Empty;
                MobileBox.Text = q.Mobile ?? string.Empty;
                PhoneBox.Text = q.Phone ?? string.Empty;
                EngineNumberBox.Text = q.EngineNumber ?? string.Empty;
                ChassisNumberBox.Text = q.ChassisNumber ?? string.Empty;
                PolicyNumberBox.Text = q.PolicyNumber ?? string.Empty;
                ClaimNumberBox.Text = q.ClaimNumber ?? string.Empty;
                InsuranceCompanyCombo.Text = q.InsuranceCompany ?? string.Empty;
                SurveyorNameBox.Text = q.SurveyorName ?? string.Empty;
                SurveyorPhoneBox.Text = q.SurveyorPhone ?? string.Empty;
                RegNumberBox.Text = q.VehicleRegNumber ?? string.Empty;
                ModelBox.Text = q.VehicleModel ?? string.Empty;
                KilometersBox.Text = q.Kilometers ?? string.Empty;
                NotesBox.Text = q.Notes ?? string.Empty;
                TermsBox.Text = string.IsNullOrWhiteSpace(q.TermsAndConditions)
                    ? _ctx.Settings.InsuranceQuotationTerms
                    : q.TermsAndConditions;

                IncludeGstCheck.IsChecked = q.IncludeGst;
                PartsGstBox.Text = q.PartsGstRate.ToString("0.##", CultureInfo.InvariantCulture);
                LabourGstBox.Text = q.LabourGstRate.ToString("0.##", CultureInfo.InvariantCulture);
                GstRatesPanel.Visibility = q.IncludeGst ? Visibility.Visible : Visibility.Collapsed;

                _lines.Clear();
                if (q.Items != null && q.Items.Count > 0)
                {
                    foreach (var it in q.Items)
                    {
                        var line = new EditableQuotationLine
                        {
                            ItemId = it.ItemId,
                            Particulars = it.Particulars ?? string.Empty,
                            PartMaterialType = it.PartMaterialType ?? string.Empty,
                            OpeningFittingAmount = it.OpeningFittingAmount,
                            DentingCuttingAmount = it.DentingCuttingAmount,
                            PaintingAmount = it.PaintingAmount
                        };
                        var qty = it.Quantity > 0m ? it.Quantity : 1m;
                        var rate = it.PartRate > 0m ? it.PartRate : (it.PartsAmount > 0m ? InvoiceCalculator.RoundCurrency(it.PartsAmount / qty) : 0m);
                        line.SetInitialPartPrice(qty, rate, it.PartsAmount);
                        AddLineInternal(line);
                    }
                }
                else
                {
                    AddLineInternal(new EditableQuotationLine { Quantity = 1m });
                }
            }
            finally
            {
                _isRecalculating = false;
            }
        }

        private void SelectStatusCombo(InsuranceQuotationStatus status)
        {
            var tag = status.ToString();
            foreach (ComboBoxItem item in StatusCombo.Items)
            {
                if (string.Equals(item.Tag?.ToString(), tag, StringComparison.Ordinal))
                {
                    StatusCombo.SelectedItem = item;
                    return;
                }
            }
            StatusCombo.SelectedIndex = 0;
        }

        private InsuranceQuotationStatus GetSelectedStatus()
        {
            var tag = (StatusCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            return Enum.TryParse<InsuranceQuotationStatus>(tag, out var s) ? s : InsuranceQuotationStatus.DraftSubmitted;
        }

        private InsuranceEstimateStage GetSelectedStage()
            => StageCombo.SelectedIndex == 1 ? InsuranceEstimateStage.Supplementary : InsuranceEstimateStage.Initial;

        private void AddLineInternal(EditableQuotationLine line)
        {
            line.PropertyChanged += Line_PropertyChanged;
            _lines.Add(line);
            RenumberLines();
        }

        private void Line_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (!_isUiReady || _isRecalculating) return;
            if (e.PropertyName == nameof(EditableQuotationLine.SerialNo)) return;
            RecalculateTotals();
        }

        private void RenumberLines()
        {
            for (var i = 0; i < _lines.Count; i++)
                _lines[i].SerialNo = i + 1;
        }

        private static bool IsBlankLine(EditableQuotationLine l)
            => string.IsNullOrWhiteSpace(l.Particulars) &&
               l.PartsAmount <= 0m &&
               l.OpeningFittingAmount <= 0m &&
               l.DentingCuttingAmount <= 0m &&
               l.PaintingAmount <= 0m;

        private InsuranceQuotation BuildQuotationModel()
        {
            decimal.TryParse(PartsGstBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var pGst);
            decimal.TryParse(LabourGstBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var lGst);

            var q = new InsuranceQuotation
            {
                QuotationId = _editingQuotationId ?? 0L,
                QuotationNumber = QuotationNumberBox.Text?.Trim() ?? string.Empty,
                QuotationDate = QuotationDatePicker.SelectedDate ?? DateTime.Today,
                EstimateStage = GetSelectedStage(),
                Status = GetSelectedStatus(),
                CustomerId = _selectedCustomerId,
                CustomerName = CustomerNameBox.Text?.Trim() ?? string.Empty,
                Address = AddressBox.Text?.Trim() ?? string.Empty,
                Mobile = MobileBox.Text?.Trim() ?? string.Empty,
                Phone = PhoneBox.Text?.Trim() ?? string.Empty,
                EngineNumber = EngineNumberBox.Text?.Trim().ToUpperInvariant() ?? string.Empty,
                ChassisNumber = ChassisNumberBox.Text?.Trim().ToUpperInvariant() ?? string.Empty,
                PolicyNumber = PolicyNumberBox.Text?.Trim() ?? string.Empty,
                ClaimNumber = ClaimNumberBox.Text?.Trim() ?? string.Empty,
                InsuranceCompany = InsuranceCompanyCombo.Text?.Trim() ?? string.Empty,
                SurveyorName = SurveyorNameBox.Text?.Trim() ?? string.Empty,
                SurveyorPhone = SurveyorPhoneBox.Text?.Trim() ?? string.Empty,
                VehicleRegNumber = RegNumberBox.Text?.Trim().ToUpperInvariant() ?? string.Empty,
                VehicleModel = ModelBox.Text?.Trim() ?? string.Empty,
                Kilometers = KilometersBox.Text?.Trim() ?? string.Empty,
                IncludeGst = IncludeGstCheck.IsChecked == true,
                PartsGstRate = Math.Max(0m, pGst),
                LabourGstRate = Math.Max(0m, lGst),
                TermsAndConditions = TermsBox.Text?.Trim() ?? _ctx.Settings.InsuranceQuotationTerms,
                Notes = NotesBox.Text?.Trim() ?? string.Empty,
                ConvertedInvoiceId = _convertedInvoiceId
            };

            foreach (var l in _lines)
            {
                if (IsBlankLine(l)) continue;
                q.Items.Add(new InsuranceQuotationItem
                {
                    ItemId = l.ItemId,
                    Particulars = string.IsNullOrWhiteSpace(l.Particulars) ? "Misc. Repair / Labour" : l.Particulars.Trim(),
                    PartMaterialType = l.PartMaterialType ?? string.Empty,
                    Quantity = l.Quantity,
                    PartRate = l.PartRate,
                    PartsAmount = l.PartsAmount,
                    OpeningFittingAmount = l.OpeningFittingAmount,
                    DentingCuttingAmount = l.DentingCuttingAmount,
                    PaintingAmount = l.PaintingAmount
                });
            }

            InsuranceQuotationCalculator.Calculate(q);
            return q;
        }

        private void RecalculateTotals()
        {
            if (!_isUiReady || _isRecalculating) return;
            _isRecalculating = true;
            try
            {
                var q = BuildQuotationModel();
                var cur = _ctx.Settings.CurrencySymbol;
                PartsTotalText.Text = $"{cur}{q.PartsTotal:N2}";
                LabourBreakdownText.Text = $"Labour (Ope {cur}{q.OpenFitTotal:0.##} + Dent {cur}{q.DentCutTotal:0.##} + Paint {cur}{q.PaintingTotal:0.##}):";
                LabourTotalText.Text = $"{cur}{q.LabourTotal:N2}";
                if (q.IncludeGst)
                {
                    GstAmountsText.Text = $"GST: {cur}{(q.PartsGstAmount + q.LabourGstAmount):N2}";
                }
                else
                {
                    GstAmountsText.Text = string.Empty;
                }
                GrandTotalText.Text = $"{cur}{q.GrandTotal:N2}";
            }
            finally
            {
                _isRecalculating = false;
            }
        }

        // --- Profile Autocomplete (Name, Mobile, Reg No) ---

        private void ProfileField_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isUiReady || _isFillingProfile) return;
            var tb = sender as TextBox;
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
                ApplySelectedProfile(profile);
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
                CloseAllPopups();
                e.Handled = true;
            }
        }

        private void ApplySelectedProfile(CustomerVehicleProfile profile)
        {
            _isFillingProfile = true;
            try
            {
                _selectedCustomerId = profile.CustomerId;
                CustomerNameBox.Text = profile.Name ?? string.Empty;
                MobileBox.Text = profile.Phone ?? string.Empty;
                RegNumberBox.Text = profile.VehicleNumber ?? string.Empty;
                ModelBox.Text = profile.VehicleName ?? string.Empty;
                AddressBox.Text = profile.Address ?? string.Empty;
                CloseAllPopups();
                FeedbackText.Text = $"Loaded customer/vehicle '{profile.Name}'.";
            }
            finally
            {
                _isFillingProfile = false;
            }
        }

        private void CloseAllPopups()
        {
            if (NameSuggestPopup != null) NameSuggestPopup.IsOpen = false;
            if (PhoneSuggestPopup != null) PhoneSuggestPopup.IsOpen = false;
            if (VehicleSuggestPopup != null) VehicleSuggestPopup.IsOpen = false;
        }

        private void GetPopupAndFieldType(TextBox tb, out Popup popup, out ListBox list, out string fieldType)
        {
            if (tb == CustomerNameBox)
            {
                popup = NameSuggestPopup; list = NameSuggestList; fieldType = "Name";
            }
            else if (tb == MobileBox)
            {
                popup = PhoneSuggestPopup; list = PhoneSuggestList; fieldType = "Phone";
            }
            else if (tb == RegNumberBox)
            {
                popup = VehicleSuggestPopup; list = VehicleSuggestList; fieldType = "Vehicle";
            }
            else
            {
                popup = null; list = null; fieldType = "Name";
            }
        }

        // --- Item Catalogue Picker ---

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

            var byCode = _ctx.ItemRepo.ResolveByScanCode(typed) ?? _ctx.ItemRepo.GetAll(false, typed).FirstOrDefault();
            if (byCode != null)
            {
                AddCatalogItem(byCode);
                ItemPickerCombo.Text = string.Empty;
            }
            else
            {
                AddCustomTextRow(typed);
                ItemPickerCombo.Text = string.Empty;
            }
        }

        private void AddCatalogItem(Item item)
        {
            // Remove lone untouched blank row if this is the first item added
            if (_lines.Count == 1 && IsBlankLine(_lines[0]))
                _lines.Clear();

            var line = new EditableQuotationLine
            {
                ItemId = item.ItemId,
                Particulars = item.Name
            };
            line.SetInitialPartPrice(1m, item.DefaultUnitPrice, item.DefaultUnitPrice);
            AddLineInternal(line);
            FeedbackText.Text = $"Added '{item.Name}'. Enter Ope./Fitt, Dent/Cutt., or Painting amounts if applicable.";
            RecalculateTotals();
        }

        private void AddCustomTextRow(string text)
        {
            if (_lines.Count == 1 && IsBlankLine(_lines[0]))
                _lines.Clear();

            AddLineInternal(new EditableQuotationLine { Particulars = text, Quantity = 1m });
            RecalculateTotals();
        }

        private void AddBlankRow_Click(object sender, RoutedEventArgs e)
        {
            var newLine = new EditableQuotationLine { Quantity = 1m };
            AddLineInternal(newLine);
            QuoteLinesGrid.SelectedItem = newLine;
            QuoteLinesGrid.ScrollIntoView(newLine);
        }

        private void RemoveRow_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is EditableQuotationLine row)
            {
                row.PropertyChanged -= Line_PropertyChanged;
                _lines.Remove(row);
                RenumberLines();
                RecalculateTotals();
            }
        }

        private void QuoteLinesGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(RecalculateTotals));
        }

        private void GstOption_Changed(object sender, RoutedEventArgs e)
        {
            if (!_isUiReady) return;
            GstRatesPanel.Visibility = IncludeGstCheck.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            RecalculateTotals();
        }

        private void GstRate_TextChanged(object sender, TextChangedEventArgs e) => RecalculateTotals();

        private InsuranceQuotation SaveCurrentQuotation()
        {
            QuoteLinesGrid.CommitEdit(DataGridEditingUnit.Cell, true);
            QuoteLinesGrid.CommitEdit(DataGridEditingUnit.Row, true);
            RecalculateTotals();

            if (string.IsNullOrWhiteSpace(CustomerNameBox.Text))
            {
                MessageBox.Show("Please enter Customer / Insured Name (M/s.).", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                CustomerNameBox.Focus();
                return null;
            }

            var model = BuildQuotationModel();
            if (model.Items.Count == 0)
            {
                MessageBox.Show("Add at least one part or labour row before saving.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return null;
            }

            try
            {
                var wasEditing = _editingQuotationId.HasValue;
                var saved = wasEditing
                    ? _ctx.InsuranceQuotationRepo.Update(model)
                    : _ctx.InsuranceQuotationRepo.Create(model, _ctx.Settings);

                _editingQuotationId = saved.QuotationId;
                QuotationNumberBox.Text = saved.QuotationNumber;
                EditorTitleText.Text = $"Edit Insurance Quotation #{saved.QuotationNumber}";
                SaveBtn.Content = "Update Quotation";
                FeedbackText.Text = $"Saved Quotation #{saved.QuotationNumber} ({_ctx.Settings.CurrencySymbol}{saved.GrandTotal:N2}).";
                _shell.SetStatus($"Saved Insurance Quotation #{saved.QuotationNumber}");
                return saved;
            }
            catch (Exception ex)
            {
                _ctx.Logger.LogError("SaveInsuranceQuotation", ex);
                MessageBox.Show($"Could not save quotation: {ex.Message}", "Save Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return null;
            }
        }

        private void Save_Click(object sender, RoutedEventArgs e) => SaveCurrentQuotation();

        private void SaveAndPreview_Click(object sender, RoutedEventArgs e)
        {
            var saved = SaveCurrentQuotation();
            if (saved == null) return;
            var preview = new InsuranceQuotationPreviewWindow(saved, _ctx) { Owner = _shell };
            preview.ShowDialog();
        }

        private void SaveAndExportPdf_Click(object sender, RoutedEventArgs e)
        {
            var saved = SaveCurrentQuotation();
            if (saved == null) return;

            var dlg = new SaveFileDialog
            {
                Filter = "PDF Document (*.pdf)|*.pdf",
                FileName = $"Quotation-{saved.QuotationNumber.Replace('/', '-')}.pdf",
                InitialDirectory = Directory.Exists(_ctx.Settings.PermanentPdfFolder)
                    ? _ctx.Settings.PermanentPdfFolder
                    : _ctx.Paths.DefaultPdfDirectory
            };
            if (dlg.ShowDialog() != true) return;

            try
            {
                InsuranceQuotationPdfExporter.ExportToPdf(saved, _ctx.Settings, dlg.FileName);
                _ctx.AuditRepo.Log("ExportInsuranceQuotationPdf", "InsuranceQuotation", saved.QuotationNumber, $"Exported PDF to {dlg.FileName}");
                MessageBox.Show($"Quotation PDF saved to:\n{dlg.FileName}", "Export Complete", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                _ctx.Logger.LogError("SaveAndExportQuotationPdf", ex);
                MessageBox.Show($"PDF export failed: {ex.Message}", "Export Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ConvertToBill_Click(object sender, RoutedEventArgs e)
        {
            var saved = SaveCurrentQuotation();
            if (saved == null) return;
            var draft = InsuranceQuotationCalculator.ConvertToInvoiceDraft(saved, _ctx.Settings);
            _shell.NavigateConvertQuotationToBill(draft, saved.QuotationId);
        }

        private void Cancel_Click(object sender, RoutedEventArgs e) => _shell.NavigateInsuranceQuotations();

        private void Editor_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.P && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                e.Handled = true;
                SaveAndPreview_Click(sender, e);
            }
            else if (e.Key == Key.S && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                e.Handled = true;
                SaveCurrentQuotation();
            }
        }
    }
}
