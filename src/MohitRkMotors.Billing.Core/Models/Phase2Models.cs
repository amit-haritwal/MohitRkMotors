using System;
using System.Collections.Generic;

namespace MohitRkMotors.Billing.Core.Models
{
    public enum UserRole
    {
        Operator = 0,
        Owner = 1
    }

    public enum PaymentStatusFilter
    {
        All = 0,
        Paid = 1,
        Partial = 2,
        Unpaid = 3,
        Pending = 4
    }

    public enum BillTypeFilter
    {
        All = 0,
        EstimateOnly = 1,
        GstInvoiceOnly = 2
    }

    public enum CustomerTypeFilter
    {
        All = 0,
        NonGstOnly = 1,
        GstOnly = 2
    }

    public class CustomerVehicleProfile
    {
        public long? CustomerId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string VehicleNumber { get; set; } = string.Empty;
        public string VehicleName { get; set; } = string.Empty;
        public string Address { get; set; } = string.Empty;
        public string GSTIN { get; set; } = string.Empty;
        public string DisplayLabel { get; set; } = string.Empty;

        public override string ToString() => DisplayLabel;
    }

    public class PaymentRecord
    {
        public long PaymentId { get; set; }
        public long InvoiceId { get; set; }
        public DateTime PaymentDate { get; set; }
        public decimal Amount { get; set; }
        public string PaymentMode { get; set; } = "Cash";
        public string Reference { get; set; } = string.Empty;

        public string DisplayDate => PaymentDate.ToLocalTime().ToString("dd-MM-yy hh:mm tt");
    }

    public class CreditNote
    {
        public long CreditNoteId { get; set; }
        public string CreditNoteNumber { get; set; } = string.Empty;
        public long OriginalInvoiceId { get; set; }
        public string OriginalInvoiceNumber { get; set; } = string.Empty;
        public DateTime IssueDate { get; set; }
        public decimal Amount { get; set; }
        public string Reason { get; set; } = string.Empty;
        public string IssuedBy { get; set; } = "Operator";
    }

    public class AppUser
    {
        public long UserId { get; set; }
        public string Username { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public UserRole Role { get; set; } = UserRole.Operator;
        public string PinHash { get; set; } = string.Empty;
        public bool CanEditPrices { get; set; } = true;
        public bool CanGiveDiscounts { get; set; } = true;
        public bool CanCancelInvoices { get; set; } = false;
        public bool CanManageSettings { get; set; } = false;
        public bool CanRestoreBackup { get; set; } = false;
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; }

        public static AppUser DefaultOwner() => new AppUser
        {
            Username = "owner",
            DisplayName = "Owner",
            Role = UserRole.Owner,
            CanEditPrices = true,
            CanGiveDiscounts = true,
            CanCancelInvoices = true,
            CanManageSettings = true,
            CanRestoreBackup = true,
            IsActive = true
        };
    }

    public class CustomerLedgerSummary
    {
        public long CustomerId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public int InvoiceCount { get; set; }
        public decimal TotalBilled { get; set; }
        public decimal TotalPaid { get; set; }
        public decimal OutstandingBalance { get; set; }
        public List<Invoice> Invoices { get; set; } = new List<Invoice>();
    }

    public class TaxReportRow
    {
        public decimal TaxRate { get; set; }
        public decimal TaxableAmount { get; set; }
        public decimal CgstAmount { get; set; }
        public decimal SgstAmount { get; set; }
        public decimal TotalTax { get; set; }
        public decimal GrossTotal { get; set; }
    }

    public class ItemSalesRow
    {
        public string ItemCode { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public decimal QuantitySold { get; set; }
        public decimal TotalRevenue { get; set; }
    }

    public class SalesReportData
    {
        public DateTime FromDate { get; set; }
        public DateTime ToDate { get; set; }
        public int TotalBills { get; set; }
        public int EstimateCount { get; set; }
        public int TaxInvoiceCount { get; set; }
        public int CancelledCount { get; set; }
        public decimal EstimateTotal { get; set; }
        public decimal TaxInvoiceTotal { get; set; }
        public decimal PaidServiceTotal { get; set; }
        public decimal TaxTotal { get; set; }
        public decimal GrandTotal { get; set; }
        public decimal TotalCollected { get; set; }
        public decimal TotalOutstanding { get; set; }
        public List<TaxReportRow> TaxBreakdown { get; set; } = new List<TaxReportRow>();
        public List<HsnSummaryRow> HsnBreakdown { get; set; } = new List<HsnSummaryRow>();
        public List<ItemSalesRow> ItemBreakdown { get; set; } = new List<ItemSalesRow>();
        public List<Invoice> Invoices { get; set; } = new List<Invoice>();
    }

    public class HsnSummaryRow
    {
        public string SupplyScope { get; set; } = "B2C"; // B2B or B2C (Table 12 bifurcation)
        public string HsnSacCode { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Uqc { get; set; } = "PCS-PIECES";
        public decimal TaxRate { get; set; }
        public decimal TotalQuantity { get; set; }
        public decimal TotalValue { get; set; }
        public decimal TaxableValue { get; set; }
        public decimal IgstAmount { get; set; }
        public decimal CgstAmount { get; set; }
        public decimal SgstAmount { get; set; }
    }

    public class CaB2bRow
    {
        public string RecipientGstin { get; set; } = string.Empty;
        public string ReceiverName { get; set; } = string.Empty;
        public string InvoiceNumber { get; set; } = string.Empty;
        public DateTime InvoiceDate { get; set; }
        public decimal InvoiceValue { get; set; }
        public string PlaceOfSupply { get; set; } = string.Empty;
        public string ReverseCharge { get; set; } = "N";
        public string InvoiceType { get; set; } = "Regular B2B";
        public decimal TaxRate { get; set; }
        public decimal TaxableValue { get; set; }
        public decimal IgstAmount { get; set; }
        public decimal CgstAmount { get; set; }
        public decimal SgstAmount { get; set; }
    }

    public class CaB2cOtherRow
    {
        public string Type { get; set; } = "OE";
        public string PlaceOfSupply { get; set; } = string.Empty;
        public decimal TaxRate { get; set; }
        public decimal TaxableValue { get; set; }
        public decimal IgstAmount { get; set; }
        public decimal CgstAmount { get; set; }
        public decimal SgstAmount { get; set; }
        public decimal GrossValue { get; set; }
    }

    public class CaCreditNoteRow
    {
        public string CreditNoteNumber { get; set; } = string.Empty;
        public DateTime IssueDate { get; set; }
        public string OriginalInvoiceNumber { get; set; } = string.Empty;
        public string RecipientGstin { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public string PlaceOfSupply { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Reason { get; set; } = string.Empty;
    }

    public class CaGstReportData
    {
        public DateTime FromDate { get; set; }
        public DateTime ToDate { get; set; }
        public int ActiveGstInvoiceCount { get; set; }
        public int CancelledGstInvoiceCount { get; set; }
        public string FirstInvoiceNumber { get; set; } = "-";
        public string LastInvoiceNumber { get; set; } = "-";
        public decimal TotalTaxableValue { get; set; }
        public decimal TotalIgst { get; set; }
        public decimal TotalCgst { get; set; }
        public decimal TotalSgst { get; set; }
        public decimal TotalTax { get; set; }
        public decimal TotalInvoiceValue { get; set; }
        public List<Invoice> GstInvoices { get; set; } = new List<Invoice>();
        public List<CaB2bRow> B2bRows { get; set; } = new List<CaB2bRow>();
        public List<Invoice> B2cLargeInvoices { get; set; } = new List<Invoice>();
        public List<CaB2cOtherRow> B2cOtherRows { get; set; } = new List<CaB2cOtherRow>();
        public List<HsnSummaryRow> HsnSummaryRows { get; set; } = new List<HsnSummaryRow>();
        public List<TaxReportRow> Gstr3bRateRows { get; set; } = new List<TaxReportRow>();
        public List<CaCreditNoteRow> CreditNotes { get; set; } = new List<CaCreditNoteRow>();
    }
}
