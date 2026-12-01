using System.Collections.Generic;

namespace MohitRkMotors.Billing.Core.Models
{
    public enum DuplicateImportBehavior
    {
        SkipDuplicates = 0,
        UpdateExisting = 1
    }

    public class ImportItemRow
    {
        public int RowNumber { get; set; }
        public string ItemCode { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string BarcodeValue { get; set; }
        public string QRValue { get; set; }
        public string Unit { get; set; } = "Pcs";
        public string HsnSacCode { get; set; } = string.Empty;
        public decimal SellingPrice { get; set; }
        public decimal TaxRate { get; set; }
        public decimal? StockQuantity { get; set; }
        public bool IsValid { get; set; }
        public bool IsDuplicateInFile { get; set; }
        public bool ExistsInDatabase { get; set; }
        public string ValidationMessage { get; set; } = string.Empty;
    }

    public class ImportPreviewResult
    {
        public List<ImportItemRow> Rows { get; set; } = new List<ImportItemRow>();
        public int TotalRows { get; set; }
        public int ValidRows { get; set; }
        public int InvalidRows { get; set; }
        public int DuplicateRows { get; set; }
        public int ExistingMatches { get; set; }
    }

    public class ImportExecutionSummary
    {
        public int CreatedCount { get; set; }
        public int UpdatedCount { get; set; }
        public int SkippedCount { get; set; }
        public int FailedCount { get; set; }
        public List<string> Messages { get; set; } = new List<string>();
    }
}
