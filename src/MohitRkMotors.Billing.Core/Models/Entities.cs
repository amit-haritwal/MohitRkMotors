using System;
using System.Collections.Generic;

namespace MohitRkMotors.Billing.Core.Models
{
    public enum InvoiceStatus
    {
        Draft = 0,
        Final = 1,
        Cancelled = 2
    }

    public enum BillType
    {
        Estimate = 0,
        TaxInvoice = 1
    }

    public enum TaxMode
    {
        Exclusive = 0,
        Inclusive = 1
    }

    public enum DiscountStage
    {
        BeforeTax = 0,
        AfterTax = 1
    }

    public enum PaperSizeOption
    {
        A4 = 0,
        A5 = 1,
        Thermal80mm = 2,
        Thermal58mm = 3,
        A3 = 4,
        Letter = 5,
        Legal = 6,
        HalfLetter = 7,
        B4 = 8,
        B5 = 9,
        A4Landscape = 10,
        A5Landscape = 11,
        Executive = 12
    }

    public enum PageOrientationOption
    {
        Portrait = 0,
        Landscape = 1
    }

    public enum InvoiceSearchType
    {
        Universal = 0,
        InvoiceNumber = 1,
        VehicleNumber = 2,
        PhoneNumber = 3,
        CustomerName = 4
    }

    public class Customer
    {
        public long CustomerId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string NormalizedPhone { get; set; } = string.Empty;
        public string Address { get; set; } = string.Empty;
        public string GSTIN { get; set; }
        public bool IsGstCustomer { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public class Vehicle
    {
        public long VehicleId { get; set; }
        public long? CustomerId { get; set; }
        public string RegistrationNumber { get; set; } = string.Empty;
        public string NormalizedRegistration { get; set; } = string.Empty;
        public string MakeModel { get; set; }
    }

    public class Item
    {
        public long ItemId { get; set; }
        public string ItemCode { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string BarcodeValue { get; set; }
        public string QRValue { get; set; }
        public string Unit { get; set; } = "Pcs";
        public string HsnSacCode { get; set; } = string.Empty;
        public decimal SellingPrice { get; set; }
        public decimal TaxRate { get; set; }
        public decimal? StockQuantity { get; set; }
        public decimal? LowStockThreshold { get; set; }
        public bool IsLowStock => StockQuantity.HasValue && LowStockThreshold.HasValue && StockQuantity.Value <= LowStockThreshold.Value;
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
    }

    public class Invoice
    {
        public long InvoiceId { get; set; }
        public string InvoiceNumber { get; set; } = string.Empty;
        public DateTime InvoiceDate { get; set; }
        public long? CustomerId { get; set; }
        public string CustomerNameSnapshot { get; set; } = string.Empty;
        public string CustomerPhoneSnapshot { get; set; } = string.Empty;
        public string NormalizedPhoneSnapshot { get; set; } = string.Empty;
        public string CustomerAddressSnapshot { get; set; } = string.Empty;
        public string CustomerGstinSnapshot { get; set; } = string.Empty;
        public string VehicleNumberSnapshot { get; set; } = string.Empty;
        public string NormalizedVehicleSnapshot { get; set; } = string.Empty;
        public string VehicleNameSnapshot { get; set; } = string.Empty;
        public string KilometersSnapshot { get; set; } = string.Empty;
        public decimal Subtotal { get; set; }
        public decimal DiscountTotal { get; set; }
        public decimal InvoiceDiscountPercent { get; set; }
        public decimal InvoiceDiscountAmount { get; set; }
        public decimal PaidServiceAmount { get; set; }
        public decimal PaidServiceTaxRate { get; set; }
        public decimal PaidServiceTaxAmount { get; set; }
        public decimal RoundOffAmount { get; set; }
        public decimal TaxTotal { get; set; }
        public decimal GrandTotal { get; set; }
        public decimal AmountPaid { get; set; }
        public decimal BalanceDue { get; set; }
        public string PaymentMode { get; set; } = "Cash";
        public bool? ShowPaymentOnBill { get; set; }
        public bool IsReverseCharge { get; set; }
        public string JobCardNumber { get; set; } = string.Empty;
        public string ChassisOrEngineNumber { get; set; } = string.Empty;
        public string NextServiceDue { get; set; } = string.Empty;
        public string InsuranceOrShipToDetails { get; set; } = string.Empty;
        public string Notes { get; set; } = string.Empty;
        public string PlaceOfSupply { get; set; } = "08-Rajasthan";
        public bool IsInterState { get; set; } = false;
        public BillType BillType { get; set; } = BillType.Estimate;
        public InvoiceStatus Status { get; set; } = InvoiceStatus.Final;
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public List<InvoiceItem> Items { get; set; } = new List<InvoiceItem>();
        public List<PaymentRecord> Payments { get; set; } = new List<PaymentRecord>();

        public string BillVariantLabel => BillType == BillType.TaxInvoice ? "GST Invoice" : "Kachha Bill";

        public string PaymentStatusLabel
        {
            get
            {
                if (Status == InvoiceStatus.Cancelled) return "Cancelled";
                if (BalanceDue <= 0.009m) return "Paid";
                if (AmountPaid > 0.009m) return "Partial";
                return "Unpaid";
            }
        }
    }

    /// <summary>A bill exactly as it was before an edit replaced it.</summary>
    public class InvoiceVersion
    {
        public long VersionId { get; set; }
        public long InvoiceId { get; set; }
        public int VersionNumber { get; set; }
        public DateTime ReplacedAt { get; set; }
        public string ReplacedBy { get; set; } = string.Empty;
        public Invoice Snapshot { get; set; }

        public string DisplayReplacedAt => ReplacedAt.ToLocalTime().ToString("dd-MM-yyyy hh:mm tt");
    }

    public class InvoiceItem
    {
        public long InvoiceItemId { get; set; }
        public long InvoiceId { get; set; }
        public long? ItemId { get; set; }
        public string ItemCodeSnapshot { get; set; } = string.Empty;
        public string DescriptionSnapshot { get; set; } = string.Empty;
        public string HsnSacSnapshot { get; set; } = string.Empty;
        public decimal Quantity { get; set; }
        public string Unit { get; set; } = "Pcs";
        public decimal UnitPrice { get; set; }
        public decimal DiscountPercent { get; set; }
        public decimal DiscountAmount { get; set; }
        public decimal TaxRate { get; set; }
        public decimal TaxAmount { get; set; }
        public decimal LineTotal { get; set; }
    }

    public class AuditEvent
    {
        public long EventId { get; set; }
        public DateTime Timestamp { get; set; }
        public string User { get; set; } = "Operator";
        public string Action { get; set; } = string.Empty;
        public string EntityType { get; set; } = string.Empty;
        public string EntityId { get; set; } = string.Empty;
        public string Details { get; set; } = string.Empty;
    }

    public class BusinessSettings
    {
        public string BusinessName { get; set; } = "R. K. Motors";
        public string BusinessTagline { get; set; } = "Car, Jeep & All Kinds of Four Wheeler Denting, Painting & Service etc.";
        public string InvocationText { get; set; } = "|| Shri Ganeshay Namah ||";
        public string DocumentTitle { get; set; } = "Estimate";
        public BillType DefaultBillType { get; set; } = BillType.Estimate;
        public string DefaultPaymentStatus { get; set; } = "Unpaid";
        public string DefaultPaymentMode { get; set; } = "Cash";
        public string LeftContactName { get; set; } = "Prahlad Saini";
        public string LeftContactPhone { get; set; } = "9983335443";
        public string RightContactName { get; set; } = "Navratan Saini";
        public string RightContactPhone { get; set; } = "9672985443";
        public string Address { get; set; } = "Jaisinghpura Mod, Ajmer Road, Bhankrota, Jaipur";
        public string Phone { get; set; } = "9983335443, 9672985443";
        public string Email { get; set; } = string.Empty;
        public string GSTIN { get; set; } = string.Empty;
        public string BusinessStateCodeAndName { get; set; } = "08-Rajasthan";
        public string DefaultServiceSacCode { get; set; } = "9987";
        public string LogoPath { get; set; } = string.Empty;
        public string BankName { get; set; } = string.Empty;
        public string BankAccountNumber { get; set; } = string.Empty;
        public string BankIfsc { get; set; } = string.Empty;
        public string UpiId { get; set; } = string.Empty;
        public string InvoicePrefix { get; set; } = string.Empty;
        public int NextInvoiceSequence { get; set; } = 11562;
        public bool ResetSequenceByFinancialYear { get; set; } = false;
        public int LastFinancialYearStart { get; set; }
        public string GstInvoicePrefix { get; set; } = "RKM";
        public int NextGstInvoiceSequence { get; set; } = 1;
        public bool ResetGstSequenceByFinancialYear { get; set; } = true;
        public int LastGstFinancialYearStart { get; set; }
        public bool EnableStockTracking { get; set; } = false;
        public bool EnableMultiUserLogin { get; set; } = false;
        public bool AutoDailyBackupEnabled { get; set; } = false;
        public int AutoBackupRetentionCount { get; set; } = 14;
        public string CurrencySymbol { get; set; } = "₹";
        public string DateFormat { get; set; } = "dd-MM-yyyy";
        public TaxMode TaxMode { get; set; } = TaxMode.Exclusive;
        public DiscountStage DiscountStage { get; set; } = DiscountStage.BeforeTax;
        public decimal DefaultTaxRate { get; set; } = 18m;
        public bool RoundGrandTotalToNearestRupee { get; set; } = false;
        public PaperSizeOption PaperSize { get; set; } = PaperSizeOption.A5;
        public PageOrientationOption PaperOrientation { get; set; } = PageOrientationOption.Portrait;
        public string DefaultPrinter { get; set; } = string.Empty;
        public string BackupFolder { get; set; } = string.Empty;
        public string PermanentPdfFolder { get; set; } = string.Empty;
        public bool AutoSavePdfOnInvoiceSave { get; set; } = false;
        public bool EnablePaymentTracking { get; set; } = false;
        public string TermsAndConditions { get; set; } =
            "Our responsibility ceases the moment goods leave our premises or handed over the carriers.\n" +
            "All disputes subject to Jaipur Jurisdiction.\n" +
            "Goods once sold will not be taken back.\n" +
            "E. & O. E.";
        public bool RequireOperatorPin { get; set; } = false;
        public string OperatorPinHash { get; set; } = string.Empty;
        public string AdminPasswordHash { get; set; } = string.Empty;
        public bool DeviceLockEnabled { get; set; } = true;
        public string LicensedDeviceHash { get; set; } = string.Empty;
        public string LastBackupTimestamp { get; set; } = string.Empty;
        public string LastBackupStatus { get; set; } = "Never backed up";

        // Separate Insurance Quotation Settings (isolated from Sales/GST bills)
        public string InsuranceQuotationPrefix { get; set; } = string.Empty;
        public int NextInsuranceQuotationSequence { get; set; } = 1114;
        public string InsuranceQuotationTerms { get; set; } =
            "1. The above said estimate is based on our inspection and does not cover any additional parts/labour which may be required after the work has been opened.\n" +
            "2. All spare parts/labour charges which are not included in the above estimate shall be charged extra.\n" +
            "3. Subject to Jaipur Jurisdiction only.\n" +
            "4. Delivery at our workshop against payments.\n" +
            "5. The above prices are not guaranteed and are for immediate acceptance only. Vehicles left at our workshop are parked, repaired and driven at owner's risk.";
    }

    public class DashboardSummary
    {
        public int TodayInvoiceCount { get; set; }
        public decimal TodayBilledTotal { get; set; }
        public int PendingInvoiceCount { get; set; }
        public decimal PendingTotalAmount { get; set; }
        public int TotalInvoiceCount { get; set; }
        public string LatestInvoiceNumber { get; set; } = "-";
        public int ActiveItemCount { get; set; }
        public int LowStockItemCount { get; set; }
        public bool DatabaseHealthy { get; set; }
        public string LastBackupTimestamp { get; set; } = string.Empty;
        public string LastBackupStatus { get; set; } = "Never backed up";
    }
}
