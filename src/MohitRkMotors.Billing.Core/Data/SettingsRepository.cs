using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using MohitRkMotors.Billing.Core.Models;

namespace MohitRkMotors.Billing.Core.Data
{
    public class SettingsRepository
    {
        private readonly AppPaths _paths;

        public SettingsRepository(AppPaths paths)
        {
            _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        }

        public BusinessSettings Load()
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var cmd = new SQLiteCommand("SELECT SettingKey, SettingValue FROM AppSettings;", conn))
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        dict[reader.GetString(0)] = reader.GetString(1);
                    }
                }
            }

            var settings = new BusinessSettings
            {
                BackupFolder = _paths.DefaultBackupDirectory,
                PermanentPdfFolder = _paths.DefaultPdfDirectory,
                LastFinancialYearStart = GetFinancialYearStartYear(DateTime.Now)
            };

            if (dict.Count == 0)
            {
                Save(settings);
                return settings;
            }

            settings.BusinessName = GetString(dict, nameof(settings.BusinessName), settings.BusinessName);
            settings.BusinessTagline = GetString(dict, nameof(settings.BusinessTagline), settings.BusinessTagline);
            settings.InvocationText = GetString(dict, nameof(settings.InvocationText), settings.InvocationText);
            settings.DocumentTitle = GetString(dict, nameof(settings.DocumentTitle), settings.DocumentTitle);
            settings.DefaultBillType = (BillType)GetInt(dict, nameof(settings.DefaultBillType), (int)settings.DefaultBillType);
            settings.DefaultPaymentStatus = GetString(dict, nameof(settings.DefaultPaymentStatus), settings.DefaultPaymentStatus);
            settings.DefaultPaymentMode = GetString(dict, nameof(settings.DefaultPaymentMode), settings.DefaultPaymentMode);
            settings.LeftContactName = GetString(dict, nameof(settings.LeftContactName), settings.LeftContactName);
            settings.LeftContactPhone = GetString(dict, nameof(settings.LeftContactPhone), settings.LeftContactPhone);
            settings.RightContactName = GetString(dict, nameof(settings.RightContactName), settings.RightContactName);
            settings.RightContactPhone = GetString(dict, nameof(settings.RightContactPhone), settings.RightContactPhone);
            settings.Address = GetString(dict, nameof(settings.Address), settings.Address);
            settings.Phone = GetString(dict, nameof(settings.Phone), settings.Phone);
            settings.Email = GetString(dict, nameof(settings.Email), settings.Email);
            settings.GSTIN = GetString(dict, nameof(settings.GSTIN), settings.GSTIN);
            settings.BusinessStateCodeAndName = GetString(dict, nameof(settings.BusinessStateCodeAndName), settings.BusinessStateCodeAndName);
            settings.DefaultServiceSacCode = GetString(dict, nameof(settings.DefaultServiceSacCode), settings.DefaultServiceSacCode);
            settings.LogoPath = GetString(dict, nameof(settings.LogoPath), settings.LogoPath);
            settings.BankName = GetString(dict, nameof(settings.BankName), settings.BankName);
            settings.BankAccountNumber = GetString(dict, nameof(settings.BankAccountNumber), settings.BankAccountNumber);
            settings.BankIfsc = GetString(dict, nameof(settings.BankIfsc), settings.BankIfsc);
            settings.UpiId = GetString(dict, nameof(settings.UpiId), settings.UpiId);
            settings.InvoicePrefix = GetString(dict, nameof(settings.InvoicePrefix), settings.InvoicePrefix);
            settings.NextInvoiceSequence = GetInt(dict, nameof(settings.NextInvoiceSequence), settings.NextInvoiceSequence);
            settings.ResetSequenceByFinancialYear = GetBool(dict, nameof(settings.ResetSequenceByFinancialYear), settings.ResetSequenceByFinancialYear);
            settings.LastFinancialYearStart = GetInt(dict, nameof(settings.LastFinancialYearStart), settings.LastFinancialYearStart);
            settings.GstInvoicePrefix = GetString(dict, nameof(settings.GstInvoicePrefix), settings.GstInvoicePrefix);
            settings.NextGstInvoiceSequence = GetInt(dict, nameof(settings.NextGstInvoiceSequence), settings.NextGstInvoiceSequence);
            settings.ResetGstSequenceByFinancialYear = GetBool(dict, nameof(settings.ResetGstSequenceByFinancialYear), settings.ResetGstSequenceByFinancialYear);
            settings.LastGstFinancialYearStart = GetInt(dict, nameof(settings.LastGstFinancialYearStart), settings.LastGstFinancialYearStart);
            settings.EnableStockTracking = GetBool(dict, nameof(settings.EnableStockTracking), settings.EnableStockTracking);
            settings.EnableMultiUserLogin = GetBool(dict, nameof(settings.EnableMultiUserLogin), settings.EnableMultiUserLogin);
            settings.AutoDailyBackupEnabled = GetBool(dict, nameof(settings.AutoDailyBackupEnabled), settings.AutoDailyBackupEnabled);
            settings.AutoBackupRetentionCount = GetInt(dict, nameof(settings.AutoBackupRetentionCount), settings.AutoBackupRetentionCount);
            settings.CurrencySymbol = GetString(dict, nameof(settings.CurrencySymbol), settings.CurrencySymbol);
            settings.DateFormat = GetString(dict, nameof(settings.DateFormat), settings.DateFormat);
            settings.TaxMode = (TaxMode)GetInt(dict, nameof(settings.TaxMode), (int)settings.TaxMode);
            settings.DiscountStage = (DiscountStage)GetInt(dict, nameof(settings.DiscountStage), (int)settings.DiscountStage);
            settings.DefaultTaxRate = GetDecimal(dict, nameof(settings.DefaultTaxRate), settings.DefaultTaxRate);
            settings.RoundGrandTotalToNearestRupee = GetBool(dict, nameof(settings.RoundGrandTotalToNearestRupee), settings.RoundGrandTotalToNearestRupee);
            settings.PaperSize = (PaperSizeOption)GetInt(dict, nameof(settings.PaperSize), (int)settings.PaperSize);
            settings.PaperOrientation = (PageOrientationOption)GetInt(dict, nameof(settings.PaperOrientation), (int)settings.PaperOrientation);
            if (settings.PaperSize == PaperSizeOption.A4Landscape)
            {
                settings.PaperSize = PaperSizeOption.A4;
                settings.PaperOrientation = PageOrientationOption.Landscape;
            }
            else if (settings.PaperSize == PaperSizeOption.A5Landscape)
            {
                settings.PaperSize = PaperSizeOption.A5;
                settings.PaperOrientation = PageOrientationOption.Landscape;
            }
            settings.DefaultPrinter = GetString(dict, nameof(settings.DefaultPrinter), settings.DefaultPrinter);
            settings.BackupFolder = GetString(dict, nameof(settings.BackupFolder), _paths.DefaultBackupDirectory);
            settings.PermanentPdfFolder = GetString(dict, nameof(settings.PermanentPdfFolder), _paths.DefaultPdfDirectory);
            settings.AutoSavePdfOnInvoiceSave = GetBool(dict, nameof(settings.AutoSavePdfOnInvoiceSave), settings.AutoSavePdfOnInvoiceSave);
            settings.EnablePaymentTracking = GetBool(dict, nameof(settings.EnablePaymentTracking), settings.EnablePaymentTracking);
            settings.TermsAndConditions = GetString(dict, nameof(settings.TermsAndConditions), settings.TermsAndConditions);
            settings.RequireOperatorPin = GetBool(dict, nameof(settings.RequireOperatorPin), settings.RequireOperatorPin);
            settings.OperatorPinHash = GetString(dict, nameof(settings.OperatorPinHash), settings.OperatorPinHash);
            settings.AdminPasswordHash = GetString(dict, nameof(settings.AdminPasswordHash), settings.AdminPasswordHash);
            settings.DeviceLockEnabled = GetBool(dict, nameof(settings.DeviceLockEnabled), settings.DeviceLockEnabled);
            settings.LicensedDeviceHash = GetString(dict, nameof(settings.LicensedDeviceHash), settings.LicensedDeviceHash);
            settings.LastBackupTimestamp = GetString(dict, nameof(settings.LastBackupTimestamp), settings.LastBackupTimestamp);
            settings.LastBackupStatus = GetString(dict, nameof(settings.LastBackupStatus), settings.LastBackupStatus);
            settings.InsuranceQuotationPrefix = GetString(dict, nameof(settings.InsuranceQuotationPrefix), settings.InsuranceQuotationPrefix);
            settings.NextInsuranceQuotationSequence = GetInt(dict, nameof(settings.NextInsuranceQuotationSequence), settings.NextInsuranceQuotationSequence);
            settings.InsuranceQuotationTerms = GetString(dict, nameof(settings.InsuranceQuotationTerms), settings.InsuranceQuotationTerms);

            return settings;
        }

        public void Save(BusinessSettings settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));

            var pairs = new Dictionary<string, string>
            {
                [nameof(settings.BusinessName)] = settings.BusinessName ?? string.Empty,
                [nameof(settings.BusinessTagline)] = settings.BusinessTagline ?? string.Empty,
                [nameof(settings.InvocationText)] = settings.InvocationText ?? string.Empty,
                [nameof(settings.DocumentTitle)] = settings.DocumentTitle ?? "Estimate",
                [nameof(settings.DefaultBillType)] = ((int)settings.DefaultBillType).ToString(CultureInfo.InvariantCulture),
                [nameof(settings.DefaultPaymentStatus)] = string.IsNullOrWhiteSpace(settings.DefaultPaymentStatus) ? "Unpaid" : settings.DefaultPaymentStatus,
                [nameof(settings.DefaultPaymentMode)] = string.IsNullOrWhiteSpace(settings.DefaultPaymentMode) ? "Cash" : settings.DefaultPaymentMode,
                [nameof(settings.LeftContactName)] = settings.LeftContactName ?? string.Empty,
                [nameof(settings.LeftContactPhone)] = settings.LeftContactPhone ?? string.Empty,
                [nameof(settings.RightContactName)] = settings.RightContactName ?? string.Empty,
                [nameof(settings.RightContactPhone)] = settings.RightContactPhone ?? string.Empty,
                [nameof(settings.Address)] = settings.Address ?? string.Empty,
                [nameof(settings.Phone)] = settings.Phone ?? string.Empty,
                [nameof(settings.Email)] = settings.Email ?? string.Empty,
                [nameof(settings.GSTIN)] = settings.GSTIN ?? string.Empty,
                [nameof(settings.BusinessStateCodeAndName)] = string.IsNullOrWhiteSpace(settings.BusinessStateCodeAndName) ? "08-Rajasthan" : settings.BusinessStateCodeAndName.Trim(),
                [nameof(settings.DefaultServiceSacCode)] = string.IsNullOrWhiteSpace(settings.DefaultServiceSacCode) ? "9987" : settings.DefaultServiceSacCode.Trim(),
                [nameof(settings.LogoPath)] = settings.LogoPath ?? string.Empty,
                [nameof(settings.BankName)] = settings.BankName ?? string.Empty,
                [nameof(settings.BankAccountNumber)] = settings.BankAccountNumber ?? string.Empty,
                [nameof(settings.BankIfsc)] = settings.BankIfsc ?? string.Empty,
                [nameof(settings.UpiId)] = settings.UpiId ?? string.Empty,
                [nameof(settings.InvoicePrefix)] = settings.InvoicePrefix == null ? string.Empty : settings.InvoicePrefix.Trim(),
                [nameof(settings.NextInvoiceSequence)] = Math.Max(1, settings.NextInvoiceSequence).ToString(CultureInfo.InvariantCulture),
                [nameof(settings.ResetSequenceByFinancialYear)] = settings.ResetSequenceByFinancialYear.ToString(),
                [nameof(settings.LastFinancialYearStart)] = settings.LastFinancialYearStart.ToString(CultureInfo.InvariantCulture),
                [nameof(settings.GstInvoicePrefix)] = string.IsNullOrWhiteSpace(settings.GstInvoicePrefix) ? "RKM" : settings.GstInvoicePrefix.Trim().ToUpperInvariant(),
                [nameof(settings.NextGstInvoiceSequence)] = Math.Max(1, settings.NextGstInvoiceSequence).ToString(CultureInfo.InvariantCulture),
                [nameof(settings.ResetGstSequenceByFinancialYear)] = settings.ResetGstSequenceByFinancialYear.ToString(),
                [nameof(settings.LastGstFinancialYearStart)] = settings.LastGstFinancialYearStart.ToString(CultureInfo.InvariantCulture),
                [nameof(settings.EnableStockTracking)] = settings.EnableStockTracking.ToString(),
                [nameof(settings.EnableMultiUserLogin)] = settings.EnableMultiUserLogin.ToString(),
                [nameof(settings.AutoDailyBackupEnabled)] = settings.AutoDailyBackupEnabled.ToString(),
                [nameof(settings.AutoBackupRetentionCount)] = Math.Max(1, settings.AutoBackupRetentionCount).ToString(CultureInfo.InvariantCulture),
                [nameof(settings.CurrencySymbol)] = string.IsNullOrEmpty(settings.CurrencySymbol) ? "₹" : settings.CurrencySymbol,
                [nameof(settings.DateFormat)] = string.IsNullOrWhiteSpace(settings.DateFormat) ? "dd-MM-yyyy" : settings.DateFormat,
                [nameof(settings.TaxMode)] = ((int)settings.TaxMode).ToString(CultureInfo.InvariantCulture),
                [nameof(settings.DiscountStage)] = ((int)settings.DiscountStage).ToString(CultureInfo.InvariantCulture),
                [nameof(settings.DefaultTaxRate)] = settings.DefaultTaxRate.ToString(CultureInfo.InvariantCulture),
                [nameof(settings.RoundGrandTotalToNearestRupee)] = settings.RoundGrandTotalToNearestRupee.ToString(),
                [nameof(settings.PaperSize)] = ((int)settings.PaperSize).ToString(CultureInfo.InvariantCulture),
                [nameof(settings.PaperOrientation)] = ((int)settings.PaperOrientation).ToString(CultureInfo.InvariantCulture),
                [nameof(settings.DefaultPrinter)] = settings.DefaultPrinter ?? string.Empty,
                [nameof(settings.BackupFolder)] = string.IsNullOrWhiteSpace(settings.BackupFolder) ? _paths.DefaultBackupDirectory : settings.BackupFolder,
                [nameof(settings.PermanentPdfFolder)] = string.IsNullOrWhiteSpace(settings.PermanentPdfFolder) ? _paths.DefaultPdfDirectory : settings.PermanentPdfFolder,
                [nameof(settings.AutoSavePdfOnInvoiceSave)] = settings.AutoSavePdfOnInvoiceSave.ToString(),
                [nameof(settings.EnablePaymentTracking)] = settings.EnablePaymentTracking.ToString(),
                [nameof(settings.TermsAndConditions)] = settings.TermsAndConditions ?? string.Empty,
                [nameof(settings.RequireOperatorPin)] = settings.RequireOperatorPin.ToString(),
                [nameof(settings.OperatorPinHash)] = settings.OperatorPinHash ?? string.Empty,
                [nameof(settings.AdminPasswordHash)] = settings.AdminPasswordHash ?? string.Empty,
                [nameof(settings.DeviceLockEnabled)] = settings.DeviceLockEnabled.ToString(),
                [nameof(settings.LicensedDeviceHash)] = settings.LicensedDeviceHash ?? string.Empty,
                [nameof(settings.LastBackupTimestamp)] = settings.LastBackupTimestamp ?? string.Empty,
                [nameof(settings.LastBackupStatus)] = settings.LastBackupStatus ?? "Never backed up",
                [nameof(settings.InsuranceQuotationPrefix)] = settings.InsuranceQuotationPrefix == null ? string.Empty : settings.InsuranceQuotationPrefix.Trim().ToUpperInvariant(),
                [nameof(settings.NextInsuranceQuotationSequence)] = Math.Max(1, settings.NextInsuranceQuotationSequence).ToString(CultureInfo.InvariantCulture),
                [nameof(settings.InsuranceQuotationTerms)] = settings.InsuranceQuotationTerms ?? string.Empty
            };

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                using (var cmd = new SQLiteCommand(@"
                    INSERT INTO AppSettings (SettingKey, SettingValue)
                    VALUES (@k, @v)
                    ON CONFLICT(SettingKey) DO UPDATE SET SettingValue = excluded.SettingValue;", conn, tx))
                {
                    var keyParam = cmd.Parameters.Add("@k", System.Data.DbType.String);
                    var valParam = cmd.Parameters.Add("@v", System.Data.DbType.String);
                    foreach (var kv in pairs)
                    {
                        keyParam.Value = kv.Key;
                        valParam.Value = kv.Value;
                        cmd.ExecuteNonQuery();
                    }
                    tx.Commit();
                }
            }
        }

        public void UpdateSetting(string key, string value)
        {
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var cmd = new SQLiteCommand(@"
                    INSERT INTO AppSettings (SettingKey, SettingValue)
                    VALUES (@k, @v)
                    ON CONFLICT(SettingKey) DO UPDATE SET SettingValue = excluded.SettingValue;", conn))
                {
                    cmd.Parameters.AddWithValue("@k", key);
                    cmd.Parameters.AddWithValue("@v", value ?? string.Empty);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        public static int GetFinancialYearStartYear(DateTime date)
        {
            return date.Month >= 4 ? date.Year : date.Year - 1;
        }

        private static string GetString(IDictionary<string, string> dict, string key, string fallback)
            => dict.TryGetValue(key, out var val) ? val : fallback;

        private static int GetInt(IDictionary<string, string> dict, string key, int fallback)
            => dict.TryGetValue(key, out var val) && int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : fallback;

        private static bool GetBool(IDictionary<string, string> dict, string key, bool fallback)
            => dict.TryGetValue(key, out var val) && bool.TryParse(val, out var parsed) ? parsed : fallback;

        private static decimal GetDecimal(IDictionary<string, string> dict, string key, decimal fallback)
            => dict.TryGetValue(key, out var val) && decimal.TryParse(val, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed) ? parsed : fallback;
    }
}
