using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using MiniExcelLibs;
using MohitRkMotors.Billing.Core.Data;
using MohitRkMotors.Billing.Core.Models;

namespace MohitRkMotors.Billing.Core.Services
{
    public class CatalogueImportService
    {
        private readonly AppPaths _paths;
        private readonly ItemRepository _itemRepo;

        public CatalogueImportService(AppPaths paths, ItemRepository itemRepo)
        {
            _paths = paths ?? throw new ArgumentNullException(nameof(paths));
            _itemRepo = itemRepo ?? throw new ArgumentNullException(nameof(itemRepo));
        }

        public void ExportCsvTemplate(string filePath)
        {
            var sb = new StringBuilder();
            sb.AppendLine("ItemCode,Name,HsnSacCode,BarcodeValue,QRValue,Unit,SellingPrice,TaxRate,StockQuantity");
            sb.AppendLine("SP-1001,Engine Oil 10W30 1L,2710,8901234567890,,Can,450.00,18,25");
            sb.AppendLine("SP-1002,Air Filter Element,8421,8901234567891,QR-AF-1002,Pcs,220.00,18,15");
            sb.AppendLine("SVC-1001,General Service & Inspection,998714,,,Job,1200.00,18,");
            File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(true));
        }

        public void ExportExcelTemplate(string filePath)
        {
            var sampleRows = new[]
            {
                new
                {
                    ItemCode = "SP-1001",
                    Name = "Engine Oil 10W30 1L",
                    HsnSacCode = "2710",
                    BarcodeValue = "8901234567890",
                    QRValue = "",
                    Unit = "Can",
                    SellingPrice = 450.00m,
                    TaxRate = 18m,
                    StockQuantity = (decimal?)25m
                },
                new
                {
                    ItemCode = "SP-1002",
                    Name = "Air Filter Element",
                    HsnSacCode = "8421",
                    BarcodeValue = "8901234567891",
                    QRValue = "QR-AF-1002",
                    Unit = "Pcs",
                    SellingPrice = 220.00m,
                    TaxRate = 18m,
                    StockQuantity = (decimal?)15m
                },
                new
                {
                    ItemCode = "SVC-1001",
                    Name = "General Service & Inspection",
                    HsnSacCode = "998714",
                    BarcodeValue = "",
                    QRValue = "",
                    Unit = "Job",
                    SellingPrice = 1200.00m,
                    TaxRate = 18m,
                    StockQuantity = (decimal?)null
                }
            };

            MiniExcel.SaveAs(filePath, sampleRows, overwriteFile: true);
        }

        public ImportPreviewResult PreviewImport(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                throw new FileNotFoundException("Import file not found.", filePath);

            var ext = Path.GetExtension(filePath)?.ToLowerInvariant();
            List<Dictionary<string, string>> rawRows;
            if (ext == ".csv")
            {
                rawRows = ReadCsvRows(filePath);
            }
            else if (ext == ".xlsx" || ext == ".xls")
            {
                rawRows = ReadExcelRows(filePath);
            }
            else
            {
                throw new NotSupportedException("Unsupported file format. Please choose a .csv or .xlsx file.");
            }

            var existingItems = _itemRepo.GetAll(includeInactive: true);
            var existingCodes = new HashSet<string>(existingItems.Select(i => i.ItemCode), StringComparer.OrdinalIgnoreCase);
            var existingBarcodes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in existingItems)
            {
                if (!string.IsNullOrWhiteSpace(item.BarcodeValue) && !existingBarcodes.ContainsKey(item.BarcodeValue))
                    existingBarcodes[item.BarcodeValue] = item.ItemCode;
            }

            var seenCodesInFile = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenBarcodesInFile = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var preview = new ImportPreviewResult();
            var rowNum = 1;

            foreach (var raw in rawRows)
            {
                rowNum++;
                var row = new ImportItemRow
                {
                    RowNumber = rowNum,
                    ItemCode = GetCell(raw, "ItemCode", "SKU", "Code"),
                    Name = GetCell(raw, "Name", "ItemName", "Description"),
                    BarcodeValue = NullIfEmpty(GetCell(raw, "BarcodeValue", "Barcode")),
                    QRValue = NullIfEmpty(GetCell(raw, "QRValue", "QR")),
                    Unit = string.IsNullOrWhiteSpace(GetCell(raw, "Unit")) ? "Pcs" : GetCell(raw, "Unit"),
                    HsnSacCode = GetCell(raw, "HsnSacCode", "HSN/SAC", "HSN", "SAC") ?? string.Empty
                };

                var errors = new List<string>();
                if (string.IsNullOrWhiteSpace(row.ItemCode))
                    errors.Add("Missing ItemCode");
                if (string.IsNullOrWhiteSpace(row.Name))
                    errors.Add("Missing Name");

                var priceStr = GetCell(raw, "SellingPrice", "Price", "Rate");
                if (!decimal.TryParse(priceStr, NumberStyles.Any, CultureInfo.InvariantCulture, out var price) || price < 0m)
                {
                    errors.Add("Invalid SellingPrice");
                }
                else
                {
                    row.SellingPrice = InvoiceCalculator.RoundCurrency(price);
                }

                var taxStr = GetCell(raw, "TaxRate", "Tax", "GST");
                if (string.IsNullOrWhiteSpace(taxStr))
                {
                    row.TaxRate = 0m;
                }
                else if (!decimal.TryParse(taxStr, NumberStyles.Any, CultureInfo.InvariantCulture, out var tax) || tax < 0m || tax > 100m)
                {
                    errors.Add("Invalid TaxRate");
                }
                else
                {
                    row.TaxRate = tax;
                }

                var stockStr = GetCell(raw, "StockQuantity", "Stock", "Qty");
                if (!string.IsNullOrWhiteSpace(stockStr))
                {
                    if (decimal.TryParse(stockStr, NumberStyles.Any, CultureInfo.InvariantCulture, out var stock))
                        row.StockQuantity = stock;
                    else
                        errors.Add("Invalid StockQuantity");
                }

                if (!string.IsNullOrWhiteSpace(row.ItemCode))
                {
                    if (!seenCodesInFile.Add(row.ItemCode))
                    {
                        row.IsDuplicateInFile = true;
                        errors.Add("Duplicate ItemCode in file");
                    }
                    if (existingCodes.Contains(row.ItemCode))
                    {
                        row.ExistsInDatabase = true;
                    }
                }

                if (!string.IsNullOrWhiteSpace(row.BarcodeValue))
                {
                    if (!seenBarcodesInFile.Add(row.BarcodeValue))
                    {
                        row.IsDuplicateInFile = true;
                        errors.Add("Duplicate Barcode in file");
                    }
                    if (existingBarcodes.TryGetValue(row.BarcodeValue, out var ownerCode) &&
                        !string.Equals(ownerCode, row.ItemCode, StringComparison.OrdinalIgnoreCase))
                    {
                        errors.Add($"Barcode already used by '{ownerCode}'");
                    }
                }

                row.IsValid = errors.Count == 0;
                row.ValidationMessage = row.IsValid
                    ? (row.ExistsInDatabase ? "Existing item match" : "Ready to import")
                    : string.Join("; ", errors);

                preview.Rows.Add(row);
            }

            preview.TotalRows = preview.Rows.Count;
            preview.ValidRows = preview.Rows.Count(r => r.IsValid);
            preview.InvalidRows = preview.Rows.Count(r => !r.IsValid);
            preview.DuplicateRows = preview.Rows.Count(r => r.IsDuplicateInFile);
            preview.ExistingMatches = preview.Rows.Count(r => r.IsValid && r.ExistsInDatabase);

            return preview;
        }

        public ImportExecutionSummary ExecuteImport(ImportPreviewResult preview, DuplicateImportBehavior duplicateBehavior)
        {
            if (preview == null) throw new ArgumentNullException(nameof(preview));

            var summary = new ImportExecutionSummary();
            var now = DateTime.UtcNow.ToString("o");

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                {
                    foreach (var row in preview.Rows)
                    {
                        if (!row.IsValid)
                        {
                            summary.FailedCount++;
                            continue;
                        }

                        if (row.ExistsInDatabase)
                        {
                            if (duplicateBehavior == DuplicateImportBehavior.SkipDuplicates)
                            {
                                summary.SkippedCount++;
                                continue;
                            }

                            using (var cmd = new SQLiteCommand(@"
                                UPDATE Items
                                SET Name = @name,
                                    BarcodeValue = @barcode,
                                    QRValue = @qr,
                                    Unit = @unit,
                                    HsnSacCode = @hsn,
                                    SellingPrice = @price,
                                    TaxRate = @tax,
                                    StockQuantity = @stock,
                                    IsActive = 1,
                                    UpdatedAt = @now
                                WHERE ItemCode = @code COLLATE NOCASE;", conn, tx))
                            {
                                BindImportParams(cmd, row, now);
                                cmd.ExecuteNonQuery();
                            }
                            summary.UpdatedCount++;
                        }
                        else
                        {
                            using (var cmd = new SQLiteCommand(@"
                                INSERT INTO Items (ItemCode, Name, BarcodeValue, QRValue, Unit, HsnSacCode, SellingPrice, TaxRate, StockQuantity, IsActive, CreatedAt, UpdatedAt)
                                VALUES (@code, @name, @barcode, @qr, @unit, @hsn, @price, @tax, @stock, 1, @now, @now);", conn, tx))
                            {
                                BindImportParams(cmd, row, now);
                                cmd.ExecuteNonQuery();
                            }
                            summary.CreatedCount++;
                        }
                    }

                    AuditRepository.Log(conn, tx, "ImportItems", "Item", "BulkImport",
                        $"Created={summary.CreatedCount}, Updated={summary.UpdatedCount}, Skipped={summary.SkippedCount}, Failed={summary.FailedCount}");
                    tx.Commit();
                }
            }

            return summary;
        }

        private static void BindImportParams(SQLiteCommand cmd, ImportItemRow row, string now)
        {
            cmd.Parameters.AddWithValue("@code", row.ItemCode.Trim());
            cmd.Parameters.AddWithValue("@name", row.Name.Trim());
            cmd.Parameters.AddWithValue("@barcode", (object)row.BarcodeValue ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@qr", (object)row.QRValue ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@unit", string.IsNullOrWhiteSpace(row.Unit) ? "Pcs" : row.Unit.Trim());
            cmd.Parameters.AddWithValue("@hsn", (row.HsnSacCode ?? string.Empty).Trim());
            cmd.Parameters.AddWithValue("@price", Convert.ToDouble(row.SellingPrice, CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("@tax", Convert.ToDouble(row.TaxRate, CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("@stock", row.StockQuantity.HasValue ? (object)Convert.ToDouble(row.StockQuantity.Value, CultureInfo.InvariantCulture) : DBNull.Value);
            cmd.Parameters.AddWithValue("@now", now);
        }

        private static List<Dictionary<string, string>> ReadExcelRows(string filePath)
        {
            var rows = new List<Dictionary<string, string>>();
            foreach (var obj in (System.Collections.IEnumerable)MiniExcel.Query(filePath, useHeaderRow: true))
            {
                if (!(obj is IDictionary<string, object> item)) continue;
                var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var hasAnyValue = false;
                foreach (var kv in item)
                {
                    var key = (kv.Key ?? string.Empty).Trim();
                    var val = kv.Value == null ? string.Empty : Convert.ToString(kv.Value, CultureInfo.InvariantCulture).Trim();
                    if (!string.IsNullOrEmpty(val)) hasAnyValue = true;
                    if (!string.IsNullOrEmpty(key)) dict[key] = val;
                }
                if (hasAnyValue) rows.Add(dict);
            }
            return rows;
        }

        private static List<Dictionary<string, string>> ReadCsvRows(string filePath)
        {
            var lines = File.ReadAllLines(filePath);
            var rows = new List<Dictionary<string, string>>();
            if (lines.Length == 0) return rows;

            var headers = ParseCsvLine(lines[0]).Select(h => h.Trim()).ToList();
            for (var i = 1; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;
                var cells = ParseCsvLine(lines[i]);
                var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var hasAnyValue = false;
                for (var c = 0; c < headers.Count && c < cells.Count; c++)
                {
                    var val = (cells[c] ?? string.Empty).Trim();
                    if (!string.IsNullOrEmpty(val)) hasAnyValue = true;
                    if (!string.IsNullOrEmpty(headers[c]))
                        dict[headers[c]] = val;
                }
                if (hasAnyValue) rows.Add(dict);
            }
            return rows;
        }

        private static List<string> ParseCsvLine(string line)
        {
            var result = new List<string>();
            var sb = new StringBuilder();
            var inQuotes = false;

            for (var i = 0; i < line.Length; i++)
            {
                var ch = line[i];
                if (ch == '"')
                {
                    if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                    {
                        sb.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = !inQuotes;
                    }
                }
                else if (ch == ',' && !inQuotes)
                {
                    result.Add(sb.ToString());
                    sb.Clear();
                }
                else
                {
                    sb.Append(ch);
                }
            }
            result.Add(sb.ToString());
            return result;
        }

        private static string GetCell(IDictionary<string, string> row, params string[] keys)
        {
            foreach (var k in keys)
            {
                if (row.TryGetValue(k, out var val))
                    return (val ?? string.Empty).Trim();
            }
            return string.Empty;
        }

        private static string NullIfEmpty(string value)
            => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
