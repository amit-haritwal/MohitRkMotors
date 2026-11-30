using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using MohitRkMotors.Billing.Core.Models;

namespace MohitRkMotors.Billing.Core.Data
{
    public class ItemRepository
    {
        private readonly AppPaths _paths;

        public ItemRepository(AppPaths paths)
        {
            _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        }

        public List<Item> GetAll(bool includeInactive = false, string search = null)
        {
            var list = new List<Item>();
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                var sql = @"
                    SELECT ItemId, ItemCode, Name, BarcodeValue, QRValue, Unit, HsnSacCode, SellingPrice, TaxRate, StockQuantity, LowStockThreshold, IsActive, CreatedAt, UpdatedAt
                    FROM Items
                    WHERE (@includeInactive = 1 OR IsActive = 1)
                      AND (@hasSearch = 0 OR Name LIKE @like OR ItemCode LIKE @like OR IFNULL(BarcodeValue,'') LIKE @like OR IFNULL(QRValue,'') LIKE @like)
                    ORDER BY IsActive DESC, Name ASC;";

                using (var cmd = new SQLiteCommand(sql, conn))
                {
                    var trimmed = (search ?? string.Empty).Trim();
                    cmd.Parameters.AddWithValue("@includeInactive", includeInactive ? 1 : 0);
                    cmd.Parameters.AddWithValue("@hasSearch", string.IsNullOrEmpty(trimmed) ? 0 : 1);
                    cmd.Parameters.AddWithValue("@like", $"%{trimmed}%");

                    using (var reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            list.Add(MapItem(reader));
                        }
                    }
                }
            }
            return list;
        }

        public Item GetById(long itemId)
        {
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var cmd = new SQLiteCommand(@"
                    SELECT ItemId, ItemCode, Name, BarcodeValue, QRValue, Unit, HsnSacCode, SellingPrice, TaxRate, StockQuantity, LowStockThreshold, IsActive, CreatedAt, UpdatedAt
                    FROM Items WHERE ItemId = @id;", conn))
                {
                    cmd.Parameters.AddWithValue("@id", itemId);
                    using (var reader = cmd.ExecuteReader())
                    {
                        return reader.Read() ? MapItem(reader) : null;
                    }
                }
            }
        }

        public Item GetByItemCode(string itemCode)
        {
            if (string.IsNullOrWhiteSpace(itemCode)) return null;
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var cmd = new SQLiteCommand(@"
                    SELECT ItemId, ItemCode, Name, BarcodeValue, QRValue, Unit, HsnSacCode, SellingPrice, TaxRate, StockQuantity, LowStockThreshold, IsActive, CreatedAt, UpdatedAt
                    FROM Items WHERE ItemCode = @code COLLATE NOCASE LIMIT 1;", conn))
                {
                    cmd.Parameters.AddWithValue("@code", itemCode.Trim());
                    using (var reader = cmd.ExecuteReader())
                    {
                        return reader.Read() ? MapItem(reader) : null;
                    }
                }
            }
        }

        public Item ResolveByScanCode(string scannedCode)
        {
            if (string.IsNullOrWhiteSpace(scannedCode)) return null;
            var code = scannedCode.Trim();

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var cmd = new SQLiteCommand(@"
                    SELECT ItemId, ItemCode, Name, BarcodeValue, QRValue, Unit, HsnSacCode, SellingPrice, TaxRate, StockQuantity, LowStockThreshold, IsActive, CreatedAt, UpdatedAt
                    FROM Items
                    WHERE IsActive = 1
                      AND (BarcodeValue = @code COLLATE NOCASE OR QRValue = @code COLLATE NOCASE OR ItemCode = @code COLLATE NOCASE)
                    ORDER BY CASE
                        WHEN BarcodeValue = @code COLLATE NOCASE THEN 0
                        WHEN QRValue = @code COLLATE NOCASE THEN 1
                        ELSE 2
                    END
                    LIMIT 1;", conn))
                {
                    cmd.Parameters.AddWithValue("@code", code);
                    using (var reader = cmd.ExecuteReader())
                    {
                        return reader.Read() ? MapItem(reader) : null;
                    }
                }
            }
        }

        public long Save(Item item)
        {
            if (item == null) throw new ArgumentNullException(nameof(item));
            if (string.IsNullOrWhiteSpace(item.ItemCode)) throw new ArgumentException("Item code is required.");
            if (string.IsNullOrWhiteSpace(item.Name)) throw new ArgumentException("Item name is required.");

            var now = DateTime.UtcNow.ToString("o");
            var cleanCode = item.ItemCode.Trim();
            var cleanBarcode = string.IsNullOrWhiteSpace(item.BarcodeValue) ? null : item.BarcodeValue.Trim();
            var cleanQr = string.IsNullOrWhiteSpace(item.QRValue) ? null : item.QRValue.Trim();
            var cleanUnit = string.IsNullOrWhiteSpace(item.Unit) ? "Pcs" : item.Unit.Trim();

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                EnsureNoDuplicates(conn, item.ItemId, cleanCode, cleanBarcode);

                if (item.ItemId == 0)
                {
                    using (var cmd = new SQLiteCommand(@"
                        INSERT INTO Items (ItemCode, Name, BarcodeValue, QRValue, Unit, HsnSacCode, SellingPrice, TaxRate, StockQuantity, LowStockThreshold, IsActive, CreatedAt, UpdatedAt)
                        VALUES (@code, @name, @barcode, @qr, @unit, @hsn, @price, @tax, @stock, @lowStock, @active, @now, @now);
                        SELECT last_insert_rowid();", conn))
                    {
                        BindParams(cmd, cleanCode, item.Name.Trim(), cleanBarcode, cleanQr, cleanUnit, item.HsnSacCode, item.SellingPrice, item.TaxRate, item.StockQuantity, item.LowStockThreshold, item.IsActive, now);
                        item.ItemId = Convert.ToInt64(cmd.ExecuteScalar());
                    }
                }
                else
                {
                    using (var cmd = new SQLiteCommand(@"
                        UPDATE Items
                        SET ItemCode = @code,
                            Name = @name,
                            BarcodeValue = @barcode,
                            QRValue = @qr,
                            Unit = @unit,
                            HsnSacCode = @hsn,
                            SellingPrice = @price,
                            TaxRate = @tax,
                            StockQuantity = @stock,
                            LowStockThreshold = @lowStock,
                            IsActive = @active,
                            UpdatedAt = @now
                        WHERE ItemId = @id;", conn))
                    {
                        cmd.Parameters.AddWithValue("@id", item.ItemId);
                        BindParams(cmd, cleanCode, item.Name.Trim(), cleanBarcode, cleanQr, cleanUnit, item.HsnSacCode, item.SellingPrice, item.TaxRate, item.StockQuantity, item.LowStockThreshold, item.IsActive, now);
                        cmd.ExecuteNonQuery();
                    }
                }
            }
            return item.ItemId;
        }

        public void SetActive(long itemId, bool isActive)
        {
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var cmd = new SQLiteCommand("UPDATE Items SET IsActive = @active, UpdatedAt = @now WHERE ItemId = @id;", conn))
                {
                    cmd.Parameters.AddWithValue("@active", isActive ? 1 : 0);
                    cmd.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o"));
                    cmd.Parameters.AddWithValue("@id", itemId);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        private static void EnsureNoDuplicates(SQLiteConnection conn, long excludeItemId, string itemCode, string barcode)
        {
            using (var cmd = new SQLiteCommand("SELECT COUNT(1) FROM Items WHERE ItemCode = @code COLLATE NOCASE AND ItemId <> @id;", conn))
            {
                cmd.Parameters.AddWithValue("@code", itemCode);
                cmd.Parameters.AddWithValue("@id", excludeItemId);
                if (Convert.ToInt64(cmd.ExecuteScalar()) > 0)
                    throw new InvalidOperationException($"Item code '{itemCode}' already exists.");
            }

            if (!string.IsNullOrEmpty(barcode))
            {
                using (var cmd = new SQLiteCommand("SELECT COUNT(1) FROM Items WHERE BarcodeValue = @barcode COLLATE NOCASE AND ItemId <> @id;", conn))
                {
                    cmd.Parameters.AddWithValue("@barcode", barcode);
                    cmd.Parameters.AddWithValue("@id", excludeItemId);
                    if (Convert.ToInt64(cmd.ExecuteScalar()) > 0)
                        throw new InvalidOperationException($"Barcode '{barcode}' is already assigned to another item.");
                }
            }
        }

        private static void BindParams(SQLiteCommand cmd, string code, string name, string barcode, string qr, string unit, string hsnSac, decimal price, decimal taxRate, decimal? stock, decimal? lowStock, bool isActive, string now)
        {
            cmd.Parameters.AddWithValue("@code", code);
            cmd.Parameters.AddWithValue("@name", name);
            cmd.Parameters.AddWithValue("@barcode", (object)barcode ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@qr", (object)qr ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@unit", unit);
            cmd.Parameters.AddWithValue("@hsn", (hsnSac ?? string.Empty).Trim());
            cmd.Parameters.AddWithValue("@price", Convert.ToDouble(price, CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("@tax", Convert.ToDouble(taxRate, CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("@stock", stock.HasValue ? (object)Convert.ToDouble(stock.Value, CultureInfo.InvariantCulture) : DBNull.Value);
            cmd.Parameters.AddWithValue("@lowStock", lowStock.HasValue ? (object)Convert.ToDouble(lowStock.Value, CultureInfo.InvariantCulture) : DBNull.Value);
            cmd.Parameters.AddWithValue("@active", isActive ? 1 : 0);
            cmd.Parameters.AddWithValue("@now", now);
        }

        private static Item MapItem(SQLiteDataReader r)
        {
            return new Item
            {
                ItemId = r.GetInt64(0),
                ItemCode = r.GetString(1),
                Name = r.GetString(2),
                BarcodeValue = r.IsDBNull(3) ? null : r.GetString(3),
                QRValue = r.IsDBNull(4) ? null : r.GetString(4),
                Unit = r.GetString(5),
                HsnSacCode = r.GetString(6),
                SellingPrice = Convert.ToDecimal(r.GetDouble(7), CultureInfo.InvariantCulture),
                TaxRate = Convert.ToDecimal(r.GetDouble(8), CultureInfo.InvariantCulture),
                StockQuantity = r.IsDBNull(9) ? (decimal?)null : Convert.ToDecimal(r.GetDouble(9), CultureInfo.InvariantCulture),
                LowStockThreshold = r.IsDBNull(10) ? (decimal?)null : Convert.ToDecimal(r.GetDouble(10), CultureInfo.InvariantCulture),
                IsActive = r.GetInt32(11) == 1,
                CreatedAt = DateTime.Parse(r.GetString(12), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                UpdatedAt = DateTime.Parse(r.GetString(13), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
            };
        }
    }
}
