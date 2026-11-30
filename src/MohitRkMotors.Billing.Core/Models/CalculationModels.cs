using System;
using System.Collections.Generic;

namespace MohitRkMotors.Billing.Core.Models
{
    public class LineCalculationInput
    {
        public decimal Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal DiscountPercent { get; set; }
        public decimal TaxRate { get; set; }
    }

    public class LineCalculationResult
    {
        public decimal GrossAmount { get; set; }
        public decimal DiscountAmount { get; set; }
        public decimal TaxableAmount { get; set; }
        public decimal TaxAmount { get; set; }
        public decimal LineTotal { get; set; }
    }

    public class TaxBreakdownItem
    {
        public decimal TaxRate { get; set; }
        public decimal TaxableAmount { get; set; }
        public decimal TaxAmount { get; set; }
        public decimal CgstAmount => Math.Round(TaxAmount / 2m, 2, MidpointRounding.AwayFromZero);
        public decimal SgstAmount => TaxAmount - CgstAmount;
    }

    public class InvoiceCalculationSummary
    {
        public decimal Subtotal { get; set; }
        public decimal LineDiscountTotal { get; set; }
        public decimal InvoiceDiscountAmount { get; set; }
        public decimal DiscountTotal { get; set; }
        public decimal TaxableTotal { get; set; }
        public decimal TaxTotal { get; set; }
        public decimal RoundingAdjustment { get; set; }
        public decimal GrandTotal { get; set; }
        public List<TaxBreakdownItem> TaxBreakdown { get; set; } = new List<TaxBreakdownItem>();
    }
}
