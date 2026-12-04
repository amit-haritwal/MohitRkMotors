using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using MohitRkMotors.Billing.Core.Models;
using MohitRkMotors.Billing.Core.Services;

namespace MohitRkMotors.Billing.Core.Data
{
    public class InsuranceQuotationRepository
    {
        private readonly AppPaths _paths;

        public InsuranceQuotationRepository(AppPaths paths)
        {
            _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        }

        public string PreviewNextNumber(BusinessSettings settings)
        {
            if (settings == null) settings = new BusinessSettings();
            var prefix = (settings.InsuranceQuotationPrefix ?? string.Empty).Trim().ToUpperInvariant();
            var seq = Math.Max(1, settings.NextInsuranceQuotationSequence);

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                {
                    var dbSeq = GetIntSetting(conn, tx, nameof(BusinessSettings.NextInsuranceQuotationSequence), seq);
                    var dbPrefix = GetStringSetting(conn, tx, nameof(BusinessSettings.InsuranceQuotationPrefix), prefix);
                    prefix = (dbPrefix ?? string.Empty).Trim().ToUpperInvariant();
                    seq = Math.Max(1, dbSeq);
                    while (NumberExists(conn, tx, FormatNumber(prefix, seq)))
                    {
                        seq++;
                    }
                }
            }

            return FormatNumber(prefix, seq);
        }

        public InsuranceQuotation Create(InsuranceQuotation quote, BusinessSettings settings, string actingUser = "Operator")
        {
            if (quote == null) throw new ArgumentNullException(nameof(quote));
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (quote.Items == null || quote.Items.Count == 0)
                throw new InvalidOperationException("Add at least one part or labour item before saving the quotation.");
            if (string.IsNullOrWhiteSpace(quote.CustomerName))
                throw new InvalidOperationException("Customer / Insured name (M/s.) is required.");
            if (quote.QuotationDate == default(DateTime))
                quote.QuotationDate = DateTime.Today;

            InsuranceQuotationCalculator.Calculate(quote);
            var nowUtc = DateTime.UtcNow.ToString("o");
            var normVeh = NormalizationHelper.NormalizeVehicleRegistration(quote.VehicleRegNumber);

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction(IsolationLevel.Serializable))
                {
                    var currentSeq = GetIntSetting(conn, tx, nameof(BusinessSettings.NextInsuranceQuotationSequence), settings.NextInsuranceQuotationSequence);
                    var prefix = GetStringSetting(conn, tx, nameof(BusinessSettings.InsuranceQuotationPrefix), settings.InsuranceQuotationPrefix);
                    prefix = (prefix ?? string.Empty).Trim().ToUpperInvariant();
                    currentSeq = Math.Max(1, currentSeq);

                    while (NumberExists(conn, tx, FormatNumber(prefix, currentSeq)))
                    {
                        currentSeq++;
                    }
                    var autoCandidate = FormatNumber(prefix, currentSeq);

                    string finalNumber;
                    if (string.IsNullOrWhiteSpace(quote.QuotationNumber))
                    {
                        finalNumber = autoCandidate;
                        SetSetting(conn, tx, nameof(BusinessSettings.NextInsuranceQuotationSequence), (currentSeq + 1).ToString(CultureInfo.InvariantCulture));
                        settings.NextInsuranceQuotationSequence = currentSeq + 1;
                    }
                    else
                    {
                        finalNumber = quote.QuotationNumber.Trim();
                        if (NumberExists(conn, tx, finalNumber))
                            throw new InvalidOperationException($"Quotation number '{finalNumber}' already exists.");

                        if (string.Equals(finalNumber, autoCandidate, StringComparison.OrdinalIgnoreCase))
                        {
                            SetSetting(conn, tx, nameof(BusinessSettings.NextInsuranceQuotationSequence), (currentSeq + 1).ToString(CultureInfo.InvariantCulture));
                            settings.NextInsuranceQuotationSequence = currentSeq + 1;
                        }
                    }

                    quote.QuotationNumber = finalNumber;
                    quote.NormalizedVehicle = normVeh;

                    using (var cmd = new SQLiteCommand(@"
                        INSERT INTO InsuranceQuotations (
                            QuotationNumber, QuotationDate, EstimateStage, Status,
                            CustomerId, CustomerName, Address, Mobile, Phone,
                            EngineNumber, ChassisNumber, PolicyNumber, ClaimNumber,
                            InsuranceCompany, SurveyorName, SurveyorPhone,
                            VehicleRegNumber, NormalizedVehicle, VehicleModel, Kilometers,
                            IncludeGst, PartsGstRate, LabourGstRate,
                            PartsTotal, OpenFitTotal, DentCutTotal, PaintingTotal, LabourTotal,
                            PartsGstAmount, LabourGstAmount, GrandTotal,
                            TermsAndConditions, Notes, ConvertedInvoiceId, CreatedAt, UpdatedAt
                        ) VALUES (
                            @num, @qdate, @stage, @status,
                            @custId, @custName, @addr, @mob, @ph,
                            @eng, @chas, @pol, @claim,
                            @ins, @survName, @survPh,
                            @reg, @normReg, @model, @km,
                            @incGst, @pGstRate, @lGstRate,
                            @partsTot, @openTot, @dentTot, @paintTot, @labTot,
                            @pGstAmt, @lGstAmt, @gtot,
                            @terms, @notes, @convId, @created, @updated
                        );
                        SELECT last_insert_rowid();", conn, tx))
                    {
                        BindHeaderParams(cmd, quote, nowUtc, includeCreated: true);
                        quote.QuotationId = Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
                    }

                    InsertItems(conn, tx, quote);

                    AuditRepository.Log(conn, tx, "CreateInsuranceQuotation", "InsuranceQuotation", quote.QuotationNumber,
                        $"Stage={quote.EstimateStage}, Customer={quote.CustomerName}, Reg={quote.VehicleRegNumber}, Total={quote.GrandTotal:0.00}",
                        actingUser);

                    tx.Commit();
                }
            }

            return GetById(quote.QuotationId);
        }

        public InsuranceQuotation Update(InsuranceQuotation quote, string actingUser = "Operator")
        {
            if (quote == null) throw new ArgumentNullException(nameof(quote));
            if (quote.QuotationId <= 0) throw new InvalidOperationException("Valid QuotationId is required.");
            if (quote.Items == null || quote.Items.Count == 0)
                throw new InvalidOperationException("Add at least one part or labour item before saving the quotation.");
            if (string.IsNullOrWhiteSpace(quote.CustomerName))
                throw new InvalidOperationException("Customer / Insured name (M/s.) is required.");

            InsuranceQuotationCalculator.Calculate(quote);
            var nowUtc = DateTime.UtcNow.ToString("o");
            quote.NormalizedVehicle = NormalizationHelper.NormalizeVehicleRegistration(quote.VehicleRegNumber);

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction(IsolationLevel.Serializable))
                {
                    if (!string.IsNullOrWhiteSpace(quote.QuotationNumber))
                    {
                        using (var dupCmd = new SQLiteCommand(
                            "SELECT COUNT(*) FROM InsuranceQuotations WHERE QuotationNumber = @num COLLATE NOCASE AND QuotationId <> @id;", conn, tx))
                        {
                            dupCmd.Parameters.AddWithValue("@num", quote.QuotationNumber.Trim());
                            dupCmd.Parameters.AddWithValue("@id", quote.QuotationId);
                            if (Convert.ToInt32(dupCmd.ExecuteScalar(), CultureInfo.InvariantCulture) > 0)
                                throw new InvalidOperationException($"Quotation number '{quote.QuotationNumber}' already exists.");
                        }
                        quote.QuotationNumber = quote.QuotationNumber.Trim();
                    }

                    using (var cmd = new SQLiteCommand(@"
                        UPDATE InsuranceQuotations SET
                            QuotationNumber = @num,
                            QuotationDate = @qdate,
                            EstimateStage = @stage,
                            Status = @status,
                            CustomerId = @custId,
                            CustomerName = @custName,
                            Address = @addr,
                            Mobile = @mob,
                            Phone = @ph,
                            EngineNumber = @eng,
                            ChassisNumber = @chas,
                            PolicyNumber = @pol,
                            ClaimNumber = @claim,
                            InsuranceCompany = @ins,
                            SurveyorName = @survName,
                            SurveyorPhone = @survPh,
                            VehicleRegNumber = @reg,
                            NormalizedVehicle = @normReg,
                            VehicleModel = @model,
                            Kilometers = @km,
                            IncludeGst = @incGst,
                            PartsGstRate = @pGstRate,
                            LabourGstRate = @lGstRate,
                            PartsTotal = @partsTot,
                            OpenFitTotal = @openTot,
                            DentCutTotal = @dentTot,
                            PaintingTotal = @paintTot,
                            LabourTotal = @labTot,
                            PartsGstAmount = @pGstAmt,
                            LabourGstAmount = @lGstAmt,
                            GrandTotal = @gtot,
                            TermsAndConditions = @terms,
                            Notes = @notes,
                            ConvertedInvoiceId = @convId,
                            UpdatedAt = @updated
                        WHERE QuotationId = @id;", conn, tx))
                    {
                        BindHeaderParams(cmd, quote, nowUtc, includeCreated: false);
                        cmd.Parameters.AddWithValue("@id", quote.QuotationId);
                        cmd.ExecuteNonQuery();
                    }

                    using (var delItems = new SQLiteCommand("DELETE FROM InsuranceQuotationItems WHERE QuotationId = @id;", conn, tx))
                    {
                        delItems.Parameters.AddWithValue("@id", quote.QuotationId);
                        delItems.ExecuteNonQuery();
                    }

                    InsertItems(conn, tx, quote);

                    AuditRepository.Log(conn, tx, "EditInsuranceQuotation", "InsuranceQuotation", quote.QuotationNumber,
                        $"Status={quote.Status}, Total={quote.GrandTotal:0.00}, Items={quote.Items.Count}", actingUser);

                    tx.Commit();
                }
            }

            return GetById(quote.QuotationId);
        }

        public void UpdateStatus(long quotationId, InsuranceQuotationStatus status, long? convertedInvoiceId = null, string actingUser = "Operator")
        {
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                {
                    string qNum = quotationId.ToString(CultureInfo.InvariantCulture);
                    using (var nCmd = new SQLiteCommand("SELECT QuotationNumber FROM InsuranceQuotations WHERE QuotationId = @id;", conn, tx))
                    {
                        nCmd.Parameters.AddWithValue("@id", quotationId);
                        var res = nCmd.ExecuteScalar();
                        if (res == null || res == DBNull.Value)
                            throw new InvalidOperationException("Insurance quotation not found.");
                        qNum = Convert.ToString(res, CultureInfo.InvariantCulture);
                    }

                    using (var cmd = new SQLiteCommand(@"
                        UPDATE InsuranceQuotations
                        SET Status = @status,
                            ConvertedInvoiceId = COALESCE(@convId, ConvertedInvoiceId),
                            UpdatedAt = @now
                        WHERE QuotationId = @id;", conn, tx))
                    {
                        cmd.Parameters.AddWithValue("@status", (int)status);
                        cmd.Parameters.AddWithValue("@convId", (object)convertedInvoiceId ?? DBNull.Value);
                        cmd.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o"));
                        cmd.Parameters.AddWithValue("@id", quotationId);
                        cmd.ExecuteNonQuery();
                    }

                    AuditRepository.Log(conn, tx, "UpdateQuotationStatus", "InsuranceQuotation", qNum,
                        $"Status={status}", actingUser);
                    tx.Commit();
                }
            }
        }

        public InsuranceQuotation GetById(long quotationId)
        {
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                InsuranceQuotation quote = null;
                using (var cmd = new SQLiteCommand($@"
                    SELECT {SelectColumns}
                    FROM InsuranceQuotations
                    WHERE QuotationId = @id;", conn))
                {
                    cmd.Parameters.AddWithValue("@id", quotationId);
                    using (var r = cmd.ExecuteReader())
                    {
                        if (r.Read()) quote = MapHeader(r);
                    }
                }

                if (quote == null) return null;

                using (var iCmd = new SQLiteCommand(@"
                    SELECT QuotationItemId, QuotationId, SerialNo, ItemId, Particulars, PartMaterialType,
                           Quantity, PartRate, PartsAmount, OpeningFittingAmount, DentingCuttingAmount, PaintingAmount, LineTotal
                    FROM InsuranceQuotationItems
                    WHERE QuotationId = @id
                    ORDER BY SerialNo ASC, QuotationItemId ASC;", conn))
                {
                    iCmd.Parameters.AddWithValue("@id", quotationId);
                    using (var r = iCmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            quote.Items.Add(new InsuranceQuotationItem
                            {
                                QuotationItemId = r.GetInt64(0),
                                QuotationId = r.GetInt64(1),
                                SerialNo = r.GetInt32(2),
                                ItemId = r.IsDBNull(3) ? (long?)null : r.GetInt64(3),
                                Particulars = r.GetString(4),
                                PartMaterialType = r.GetString(5),
                                Quantity = Convert.ToDecimal(r.GetDouble(6), CultureInfo.InvariantCulture),
                                PartRate = Convert.ToDecimal(r.GetDouble(7), CultureInfo.InvariantCulture),
                                PartsAmount = Convert.ToDecimal(r.GetDouble(8), CultureInfo.InvariantCulture),
                                OpeningFittingAmount = Convert.ToDecimal(r.GetDouble(9), CultureInfo.InvariantCulture),
                                DentingCuttingAmount = Convert.ToDecimal(r.GetDouble(10), CultureInfo.InvariantCulture),
                                PaintingAmount = Convert.ToDecimal(r.GetDouble(11), CultureInfo.InvariantCulture),
                                LineTotal = Convert.ToDecimal(r.GetDouble(12), CultureInfo.InvariantCulture)
                            });
                        }
                    }
                }

                return quote;
            }
        }

        public List<InsuranceQuotation> Search(string query = null, InsuranceQuotationStatus? statusFilter = null, int limit = 200)
        {
            var list = new List<InsuranceQuotation>();
            var trimmed = (query ?? string.Empty).Trim();
            var normVeh = NormalizationHelper.NormalizeVehicleRegistration(trimmed);

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var cmd = new SQLiteCommand($@"
                    SELECT {SelectColumns}
                    FROM InsuranceQuotations
                    WHERE (@hasStatus = 0 OR Status = @status)
                      AND (@empty = 1
                           OR QuotationNumber LIKE @like
                           OR CustomerName LIKE @like
                           OR Mobile LIKE @like
                           OR Phone LIKE @like
                           OR VehicleRegNumber LIKE @like
                           OR PolicyNumber LIKE @like
                           OR ClaimNumber LIKE @like
                           OR InsuranceCompany LIKE @like
                           OR (@hasVeh = 1 AND NormalizedVehicle LIKE @vehLike))
                    ORDER BY QuotationDate DESC, QuotationId DESC
                    LIMIT @lim;", conn))
                {
                    cmd.Parameters.AddWithValue("@hasStatus", statusFilter.HasValue ? 1 : 0);
                    cmd.Parameters.AddWithValue("@status", statusFilter.HasValue ? (int)statusFilter.Value : 0);
                    cmd.Parameters.AddWithValue("@empty", string.IsNullOrEmpty(trimmed) ? 1 : 0);
                    cmd.Parameters.AddWithValue("@like", $"%{trimmed}%");
                    cmd.Parameters.AddWithValue("@hasVeh", string.IsNullOrEmpty(normVeh) ? 0 : 1);
                    cmd.Parameters.AddWithValue("@vehLike", $"%{normVeh}%");
                    cmd.Parameters.AddWithValue("@lim", Math.Max(1, limit));

                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            list.Add(MapHeader(r));
                        }
                    }
                }
            }

            return list;
        }

        public void Delete(long quotationId, string actingUser = "Operator")
        {
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                {
                    string qNum = quotationId.ToString(CultureInfo.InvariantCulture);
                    using (var c = new SQLiteCommand("SELECT QuotationNumber FROM InsuranceQuotations WHERE QuotationId = @id;", conn, tx))
                    {
                        c.Parameters.AddWithValue("@id", quotationId);
                        var res = c.ExecuteScalar();
                        if (res != null && res != DBNull.Value) qNum = Convert.ToString(res, CultureInfo.InvariantCulture);
                    }

                    using (var del = new SQLiteCommand("DELETE FROM InsuranceQuotations WHERE QuotationId = @id;", conn, tx))
                    {
                        del.Parameters.AddWithValue("@id", quotationId);
                        del.ExecuteNonQuery();
                    }

                    AuditRepository.Log(conn, tx, "DeleteInsuranceQuotation", "InsuranceQuotation", qNum, "Deleted insurance quotation", actingUser);
                    tx.Commit();
                }
            }
        }

        public InsuranceQuotation CreateSupplementaryDraft(long baseQuotationId, BusinessSettings settings)
        {
            var src = GetById(baseQuotationId);
            if (src == null) throw new InvalidOperationException("Original quotation not found.");

            return new InsuranceQuotation
            {
                QuotationNumber = PreviewNextNumber(settings),
                QuotationDate = DateTime.Today,
                EstimateStage = InsuranceEstimateStage.Supplementary,
                Status = InsuranceQuotationStatus.DraftSubmitted,
                CustomerId = src.CustomerId,
                CustomerName = src.CustomerName,
                Address = src.Address,
                Mobile = src.Mobile,
                Phone = src.Phone,
                EngineNumber = src.EngineNumber,
                ChassisNumber = src.ChassisNumber,
                PolicyNumber = src.PolicyNumber,
                ClaimNumber = src.ClaimNumber,
                InsuranceCompany = src.InsuranceCompany,
                SurveyorName = src.SurveyorName,
                SurveyorPhone = src.SurveyorPhone,
                VehicleRegNumber = src.VehicleRegNumber,
                VehicleModel = src.VehicleModel,
                Kilometers = src.Kilometers,
                IncludeGst = src.IncludeGst,
                PartsGstRate = src.PartsGstRate,
                LabourGstRate = src.LabourGstRate,
                TermsAndConditions = string.IsNullOrWhiteSpace(src.TermsAndConditions)
                    ? settings?.InsuranceQuotationTerms ?? string.Empty
                    : src.TermsAndConditions,
                Notes = $"Supplementary estimate to Quotation #{src.QuotationNumber}"
            };
        }

        private const string SelectColumns = @"
            QuotationId, QuotationNumber, QuotationDate, EstimateStage, Status,
            CustomerId, CustomerName, Address, Mobile, Phone,
            EngineNumber, ChassisNumber, PolicyNumber, ClaimNumber,
            InsuranceCompany, SurveyorName, SurveyorPhone,
            VehicleRegNumber, NormalizedVehicle, VehicleModel, Kilometers,
            IncludeGst, PartsGstRate, LabourGstRate,
            PartsTotal, OpenFitTotal, DentCutTotal, PaintingTotal, LabourTotal,
            PartsGstAmount, LabourGstAmount, GrandTotal,
            TermsAndConditions, Notes, ConvertedInvoiceId, CreatedAt, UpdatedAt";

        private static InsuranceQuotation MapHeader(SQLiteDataReader r)
        {
            return new InsuranceQuotation
            {
                QuotationId = r.GetInt64(0),
                QuotationNumber = r.GetString(1),
                QuotationDate = DateTime.ParseExact(r.GetString(2), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                EstimateStage = (InsuranceEstimateStage)r.GetInt32(3),
                Status = (InsuranceQuotationStatus)r.GetInt32(4),
                CustomerId = r.IsDBNull(5) ? (long?)null : r.GetInt64(5),
                CustomerName = r.GetString(6),
                Address = r.GetString(7),
                Mobile = r.GetString(8),
                Phone = r.GetString(9),
                EngineNumber = r.GetString(10),
                ChassisNumber = r.GetString(11),
                PolicyNumber = r.GetString(12),
                ClaimNumber = r.GetString(13),
                InsuranceCompany = r.GetString(14),
                SurveyorName = r.GetString(15),
                SurveyorPhone = r.GetString(16),
                VehicleRegNumber = r.GetString(17),
                NormalizedVehicle = r.GetString(18),
                VehicleModel = r.GetString(19),
                Kilometers = r.GetString(20),
                IncludeGst = r.GetInt32(21) == 1,
                PartsGstRate = Convert.ToDecimal(r.GetDouble(22), CultureInfo.InvariantCulture),
                LabourGstRate = Convert.ToDecimal(r.GetDouble(23), CultureInfo.InvariantCulture),
                PartsTotal = Convert.ToDecimal(r.GetDouble(24), CultureInfo.InvariantCulture),
                OpenFitTotal = Convert.ToDecimal(r.GetDouble(25), CultureInfo.InvariantCulture),
                DentCutTotal = Convert.ToDecimal(r.GetDouble(26), CultureInfo.InvariantCulture),
                PaintingTotal = Convert.ToDecimal(r.GetDouble(27), CultureInfo.InvariantCulture),
                LabourTotal = Convert.ToDecimal(r.GetDouble(28), CultureInfo.InvariantCulture),
                PartsGstAmount = Convert.ToDecimal(r.GetDouble(29), CultureInfo.InvariantCulture),
                LabourGstAmount = Convert.ToDecimal(r.GetDouble(30), CultureInfo.InvariantCulture),
                GrandTotal = Convert.ToDecimal(r.GetDouble(31), CultureInfo.InvariantCulture),
                TermsAndConditions = r.GetString(32),
                Notes = r.GetString(33),
                ConvertedInvoiceId = r.IsDBNull(34) ? (long?)null : r.GetInt64(34),
                CreatedAt = DateTime.Parse(r.GetString(35), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                UpdatedAt = DateTime.Parse(r.GetString(36), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
            };
        }

        private static void BindHeaderParams(SQLiteCommand cmd, InsuranceQuotation q, string nowUtc, bool includeCreated)
        {
            cmd.Parameters.AddWithValue("@num", q.QuotationNumber);
            cmd.Parameters.AddWithValue("@qdate", q.QuotationDate.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("@stage", (int)q.EstimateStage);
            cmd.Parameters.AddWithValue("@status", (int)q.Status);
            cmd.Parameters.AddWithValue("@custId", (object)q.CustomerId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@custName", q.CustomerName?.Trim() ?? string.Empty);
            cmd.Parameters.AddWithValue("@addr", q.Address?.Trim() ?? string.Empty);
            cmd.Parameters.AddWithValue("@mob", q.Mobile?.Trim() ?? string.Empty);
            cmd.Parameters.AddWithValue("@ph", q.Phone?.Trim() ?? string.Empty);
            cmd.Parameters.AddWithValue("@eng", q.EngineNumber?.Trim().ToUpperInvariant() ?? string.Empty);
            cmd.Parameters.AddWithValue("@chas", q.ChassisNumber?.Trim().ToUpperInvariant() ?? string.Empty);
            cmd.Parameters.AddWithValue("@pol", q.PolicyNumber?.Trim() ?? string.Empty);
            cmd.Parameters.AddWithValue("@claim", q.ClaimNumber?.Trim() ?? string.Empty);
            cmd.Parameters.AddWithValue("@ins", q.InsuranceCompany?.Trim() ?? string.Empty);
            cmd.Parameters.AddWithValue("@survName", q.SurveyorName?.Trim() ?? string.Empty);
            cmd.Parameters.AddWithValue("@survPh", q.SurveyorPhone?.Trim() ?? string.Empty);
            cmd.Parameters.AddWithValue("@reg", q.VehicleRegNumber?.Trim().ToUpperInvariant() ?? string.Empty);
            cmd.Parameters.AddWithValue("@normReg", q.NormalizedVehicle ?? string.Empty);
            cmd.Parameters.AddWithValue("@model", q.VehicleModel?.Trim() ?? string.Empty);
            cmd.Parameters.AddWithValue("@km", q.Kilometers?.Trim() ?? string.Empty);
            cmd.Parameters.AddWithValue("@incGst", q.IncludeGst ? 1 : 0);
            cmd.Parameters.AddWithValue("@pGstRate", Convert.ToDouble(q.PartsGstRate, CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("@lGstRate", Convert.ToDouble(q.LabourGstRate, CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("@partsTot", Convert.ToDouble(q.PartsTotal, CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("@openTot", Convert.ToDouble(q.OpenFitTotal, CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("@dentTot", Convert.ToDouble(q.DentCutTotal, CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("@paintTot", Convert.ToDouble(q.PaintingTotal, CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("@labTot", Convert.ToDouble(q.LabourTotal, CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("@pGstAmt", Convert.ToDouble(q.PartsGstAmount, CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("@lGstAmt", Convert.ToDouble(q.LabourGstAmount, CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("@gtot", Convert.ToDouble(q.GrandTotal, CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("@terms", q.TermsAndConditions?.Trim() ?? string.Empty);
            cmd.Parameters.AddWithValue("@notes", q.Notes?.Trim() ?? string.Empty);
            cmd.Parameters.AddWithValue("@convId", (object)q.ConvertedInvoiceId ?? DBNull.Value);
            if (includeCreated) cmd.Parameters.AddWithValue("@created", nowUtc);
            cmd.Parameters.AddWithValue("@updated", nowUtc);
        }

        private static void InsertItems(SQLiteConnection conn, SQLiteTransaction tx, InsuranceQuotation q)
        {
            using (var cmd = new SQLiteCommand(@"
                INSERT INTO InsuranceQuotationItems (
                    QuotationId, SerialNo, ItemId, Particulars, PartMaterialType,
                    Quantity, PartRate, PartsAmount, OpeningFittingAmount, DentingCuttingAmount, PaintingAmount, LineTotal
                ) VALUES (
                    @qId, @sno, @itemId, @part, @mat,
                    @qty, @rate, @pAmt, @openAmt, @dentAmt, @paintAmt, @lineTot
                );", conn, tx))
            {
                var pQId = cmd.Parameters.Add("@qId", DbType.Int64);
                var pSno = cmd.Parameters.Add("@sno", DbType.Int32);
                var pItemId = cmd.Parameters.Add("@itemId", DbType.Int64);
                var pPart = cmd.Parameters.Add("@part", DbType.String);
                var pMat = cmd.Parameters.Add("@mat", DbType.String);
                var pQty = cmd.Parameters.Add("@qty", DbType.Double);
                var pRate = cmd.Parameters.Add("@rate", DbType.Double);
                var pAmt = cmd.Parameters.Add("@pAmt", DbType.Double);
                var pOpen = cmd.Parameters.Add("@openAmt", DbType.Double);
                var pDent = cmd.Parameters.Add("@dentAmt", DbType.Double);
                var pPaint = cmd.Parameters.Add("@paintAmt", DbType.Double);
                var pLine = cmd.Parameters.Add("@lineTot", DbType.Double);

                for (var i = 0; i < q.Items.Count; i++)
                {
                    var it = q.Items[i];
                    it.SerialNo = i + 1;
                    pQId.Value = q.QuotationId;
                    pSno.Value = it.SerialNo;
                    pItemId.Value = (object)it.ItemId ?? DBNull.Value;
                    pPart.Value = it.Particulars?.Trim() ?? string.Empty;
                    pMat.Value = it.PartMaterialType?.Trim() ?? string.Empty;
                    pQty.Value = Convert.ToDouble(it.Quantity, CultureInfo.InvariantCulture);
                    pRate.Value = Convert.ToDouble(it.PartRate, CultureInfo.InvariantCulture);
                    pAmt.Value = Convert.ToDouble(it.PartsAmount, CultureInfo.InvariantCulture);
                    pOpen.Value = Convert.ToDouble(it.OpeningFittingAmount, CultureInfo.InvariantCulture);
                    pDent.Value = Convert.ToDouble(it.DentingCuttingAmount, CultureInfo.InvariantCulture);
                    pPaint.Value = Convert.ToDouble(it.PaintingAmount, CultureInfo.InvariantCulture);
                    pLine.Value = Convert.ToDouble(it.LineTotal, CultureInfo.InvariantCulture);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        private static string FormatNumber(string prefix, int seq)
            => string.IsNullOrWhiteSpace(prefix) ? seq.ToString(CultureInfo.InvariantCulture) : $"{prefix}-{seq}";

        private static bool NumberExists(SQLiteConnection conn, SQLiteTransaction tx, string number)
        {
            using (var cmd = new SQLiteCommand("SELECT COUNT(*) FROM InsuranceQuotations WHERE QuotationNumber = @n COLLATE NOCASE;", conn, tx))
            {
                cmd.Parameters.AddWithValue("@n", number);
                return Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture) > 0;
            }
        }

        private static int GetIntSetting(SQLiteConnection conn, SQLiteTransaction tx, string key, int fallback)
        {
            using (var cmd = new SQLiteCommand("SELECT SettingValue FROM AppSettings WHERE SettingKey = @k;", conn, tx))
            {
                cmd.Parameters.AddWithValue("@k", key);
                var val = cmd.ExecuteScalar();
                return val != null && val != DBNull.Value && int.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), out var parsed)
                    ? parsed
                    : fallback;
            }
        }

        private static string GetStringSetting(SQLiteConnection conn, SQLiteTransaction tx, string key, string fallback)
        {
            using (var cmd = new SQLiteCommand("SELECT SettingValue FROM AppSettings WHERE SettingKey = @k;", conn, tx))
            {
                cmd.Parameters.AddWithValue("@k", key);
                var val = cmd.ExecuteScalar();
                return val != null && val != DBNull.Value ? Convert.ToString(val, CultureInfo.InvariantCulture) : fallback;
            }
        }

        private static void SetSetting(SQLiteConnection conn, SQLiteTransaction tx, string key, string value)
        {
            using (var cmd = new SQLiteCommand(@"
                INSERT INTO AppSettings (SettingKey, SettingValue) VALUES (@k, @v)
                ON CONFLICT(SettingKey) DO UPDATE SET SettingValue = excluded.SettingValue;", conn, tx))
            {
                cmd.Parameters.AddWithValue("@k", key);
                cmd.Parameters.AddWithValue("@v", value ?? string.Empty);
                cmd.ExecuteNonQuery();
            }
        }
    }
}
