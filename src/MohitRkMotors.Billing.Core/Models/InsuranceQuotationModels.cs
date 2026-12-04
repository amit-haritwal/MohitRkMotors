using System;
using System.Collections.Generic;

namespace MohitRkMotors.Billing.Core.Models
{
    public enum InsuranceQuotationStatus
    {
        DraftSubmitted = 0,
        Approved = 1,
        ConvertedToBill = 2,
        Rejected = 3,
        Archived = 4
    }

    public enum InsuranceEstimateStage
    {
        Initial = 0,
        Supplementary = 1
    }

    public class InsuranceQuotation
    {
        public long QuotationId { get; set; }
        public string QuotationNumber { get; set; } = string.Empty;
        public DateTime QuotationDate { get; set; } = DateTime.Today;
        public InsuranceEstimateStage EstimateStage { get; set; } = InsuranceEstimateStage.Initial;
        public InsuranceQuotationStatus Status { get; set; } = InsuranceQuotationStatus.DraftSubmitted;

        // Insured / Vehicle Left Box (matches R. K. Motors pad)
        public long? CustomerId { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public string Address { get; set; } = string.Empty;
        public string Mobile { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string EngineNumber { get; set; } = string.Empty;
        public string ChassisNumber { get; set; } = string.Empty;

        // Insurance / Policy Right Box (matches R. K. Motors pad)
        public string PolicyNumber { get; set; } = string.Empty;
        public string ClaimNumber { get; set; } = string.Empty;
        public string InsuranceCompany { get; set; } = string.Empty;
        public string SurveyorName { get; set; } = string.Empty;
        public string SurveyorPhone { get; set; } = string.Empty;
        public string VehicleRegNumber { get; set; } = string.Empty;
        public string NormalizedVehicle { get; set; } = string.Empty;
        public string VehicleModel { get; set; } = string.Empty;
        public string Kilometers { get; set; } = string.Empty;

        // Optional GST breakdown (off by default to match physical Non-GST pad G.Total)
        public bool IncludeGst { get; set; } = false;
        public decimal PartsGstRate { get; set; } = 18m;
        public decimal LabourGstRate { get; set; } = 18m;

        // Computed Totals
        public decimal PartsTotal { get; set; }
        public decimal OpenFitTotal { get; set; }
        public decimal DentCutTotal { get; set; }
        public decimal PaintingTotal { get; set; }
        public decimal LabourTotal { get; set; }
        public decimal PartsGstAmount { get; set; }
        public decimal LabourGstAmount { get; set; }
        public decimal GrandTotal { get; set; }

        public string TermsAndConditions { get; set; } = string.Empty;
        public string Notes { get; set; } = string.Empty;
        public long? ConvertedInvoiceId { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }

        public List<InsuranceQuotationItem> Items { get; set; } = new List<InsuranceQuotationItem>();

        public string StageLabel => EstimateStage == InsuranceEstimateStage.Supplementary ? "Supplementary" : "Initial";

        public string StatusLabel
        {
            get
            {
                switch (Status)
                {
                    case InsuranceQuotationStatus.Approved: return "Approved";
                    case InsuranceQuotationStatus.ConvertedToBill: return "Billed";
                    case InsuranceQuotationStatus.Rejected: return "Rejected";
                    case InsuranceQuotationStatus.Archived: return "Archived";
                    default: return "Submitted";
                }
            }
        }
    }

    public class InsuranceQuotationItem
    {
        public long QuotationItemId { get; set; }
        public long QuotationId { get; set; }
        public int SerialNo { get; set; }
        public long? ItemId { get; set; }
        public string Particulars { get; set; } = string.Empty;
        public string PartMaterialType { get; set; } = string.Empty;
        public decimal Quantity { get; set; } = 1m;
        public decimal PartRate { get; set; }
        public decimal PartsAmount { get; set; }
        public decimal OpeningFittingAmount { get; set; }
        public decimal DentingCuttingAmount { get; set; }
        public decimal PaintingAmount { get; set; }
        public decimal LineTotal { get; set; }
    }
}
