using System;
using System.Data.SQLite;

namespace MohitRkMotors.Billing.Core.Data
{
    public class DatabaseMigrator
    {
        private readonly AppPaths _paths;

        public DatabaseMigrator(AppPaths paths)
        {
            _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        }

        public void InitializeAndMigrate()
        {
            _paths.EnsureDirectoriesExist();

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                ExecuteNonQuery(conn, "PRAGMA foreign_keys = ON;");
                ExecuteNonQuery(conn, "PRAGMA journal_mode = WAL;");

                ExecuteNonQuery(conn, @"
                    CREATE TABLE IF NOT EXISTS SchemaVersions (
                        Version INTEGER PRIMARY KEY,
                        AppliedAt TEXT NOT NULL,
                        Description TEXT NOT NULL
                    );");

                var currentVersion = GetCurrentVersion(conn);
                if (currentVersion < 1)
                {
                    ApplyMigrationV1(conn);
                }
                if (currentVersion < 2)
                {
                    ApplyMigrationV2(conn);
                }
                if (currentVersion < 3)
                {
                    ApplyMigrationV3(conn);
                }
                if (currentVersion < 4)
                {
                    ApplyMigrationV4(conn);
                }
                if (currentVersion < 5)
                {
                    ApplyMigrationV5(conn);
                }
                if (currentVersion < 6)
                {
                    ApplyMigrationV6(conn);
                }
                if (currentVersion < 7)
                {
                    ApplyMigrationV7(conn);
                }
                if (currentVersion < 8)
                {
                    ApplyMigrationV8(conn);
                }
                if (currentVersion < 9)
                {
                    ApplyMigrationV9(conn);
                }
            }
        }

        public bool CheckIntegrity()
        {
            try
            {
                using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand("PRAGMA integrity_check;", conn))
                    {
                        var result = Convert.ToString(cmd.ExecuteScalar());
                        return string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase);
                    }
                }
            }
            catch
            {
                return false;
            }
        }

        private static int GetCurrentVersion(SQLiteConnection conn)
        {
            using (var cmd = new SQLiteCommand("SELECT IFNULL(MAX(Version), 0) FROM SchemaVersions;", conn))
            {
                return Convert.ToInt32(cmd.ExecuteScalar());
            }
        }

        private static void ApplyMigrationV1(SQLiteConnection conn)
        {
            using (var tx = conn.BeginTransaction())
            {
                const string ddl = @"
                    CREATE TABLE IF NOT EXISTS Customers (
                        CustomerId INTEGER PRIMARY KEY AUTOINCREMENT,
                        Name TEXT NOT NULL,
                        Phone TEXT NOT NULL DEFAULT '',
                        NormalizedPhone TEXT NOT NULL DEFAULT '',
                        Address TEXT NOT NULL DEFAULT '',
                        GSTIN TEXT NULL,
                        CreatedAt TEXT NOT NULL
                    );
                    CREATE INDEX IF NOT EXISTS IX_Customers_NormalizedPhone ON Customers(NormalizedPhone);
                    CREATE INDEX IF NOT EXISTS IX_Customers_Name ON Customers(Name);

                    CREATE TABLE IF NOT EXISTS Vehicles (
                        VehicleId INTEGER PRIMARY KEY AUTOINCREMENT,
                        CustomerId INTEGER NULL REFERENCES Customers(CustomerId) ON DELETE SET NULL,
                        RegistrationNumber TEXT NOT NULL,
                        NormalizedRegistration TEXT NOT NULL,
                        MakeModel TEXT NULL
                    );
                    CREATE INDEX IF NOT EXISTS IX_Vehicles_NormalizedReg ON Vehicles(NormalizedRegistration);

                    CREATE TABLE IF NOT EXISTS Items (
                        ItemId INTEGER PRIMARY KEY AUTOINCREMENT,
                        ItemCode TEXT NOT NULL UNIQUE COLLATE NOCASE,
                        Name TEXT NOT NULL,
                        BarcodeValue TEXT NULL UNIQUE COLLATE NOCASE,
                        QRValue TEXT NULL,
                        Unit TEXT NOT NULL DEFAULT 'Pcs',
                        SellingPrice REAL NOT NULL DEFAULT 0,
                        TaxRate REAL NOT NULL DEFAULT 0,
                        StockQuantity REAL NULL,
                        IsActive INTEGER NOT NULL DEFAULT 1,
                        CreatedAt TEXT NOT NULL,
                        UpdatedAt TEXT NOT NULL
                    );
                    CREATE INDEX IF NOT EXISTS IX_Items_Name ON Items(Name);
                    CREATE INDEX IF NOT EXISTS IX_Items_QRValue ON Items(QRValue);

                    CREATE TABLE IF NOT EXISTS Invoices (
                        InvoiceId INTEGER PRIMARY KEY AUTOINCREMENT,
                        InvoiceNumber TEXT NOT NULL UNIQUE COLLATE NOCASE,
                        InvoiceDate TEXT NOT NULL,
                        CustomerId INTEGER NULL REFERENCES Customers(CustomerId) ON DELETE SET NULL,
                        CustomerNameSnapshot TEXT NOT NULL,
                        CustomerPhoneSnapshot TEXT NOT NULL DEFAULT '',
                        NormalizedPhoneSnapshot TEXT NOT NULL DEFAULT '',
                        CustomerAddressSnapshot TEXT NOT NULL DEFAULT '',
                        CustomerGstinSnapshot TEXT NOT NULL DEFAULT '',
                        VehicleNumberSnapshot TEXT NOT NULL DEFAULT '',
                        NormalizedVehicleSnapshot TEXT NOT NULL DEFAULT '',
                        Subtotal REAL NOT NULL DEFAULT 0,
                        DiscountTotal REAL NOT NULL DEFAULT 0,
                        InvoiceDiscountPercent REAL NOT NULL DEFAULT 0,
                        InvoiceDiscountAmount REAL NOT NULL DEFAULT 0,
                        TaxTotal REAL NOT NULL DEFAULT 0,
                        GrandTotal REAL NOT NULL DEFAULT 0,
                        AmountPaid REAL NOT NULL DEFAULT 0,
                        BalanceDue REAL NOT NULL DEFAULT 0,
                        PaymentMode TEXT NOT NULL DEFAULT 'Cash',
                        Notes TEXT NOT NULL DEFAULT '',
                        Status INTEGER NOT NULL DEFAULT 1,
                        CreatedAt TEXT NOT NULL,
                        UpdatedAt TEXT NOT NULL
                    );
                    CREATE INDEX IF NOT EXISTS IX_Invoices_Date ON Invoices(InvoiceDate DESC);
                    CREATE INDEX IF NOT EXISTS IX_Invoices_Phone ON Invoices(NormalizedPhoneSnapshot);
                    CREATE INDEX IF NOT EXISTS IX_Invoices_Vehicle ON Invoices(NormalizedVehicleSnapshot);
                    CREATE INDEX IF NOT EXISTS IX_Invoices_CustomerName ON Invoices(CustomerNameSnapshot);

                    CREATE TABLE IF NOT EXISTS InvoiceItems (
                        InvoiceItemId INTEGER PRIMARY KEY AUTOINCREMENT,
                        InvoiceId INTEGER NOT NULL REFERENCES Invoices(InvoiceId) ON DELETE CASCADE,
                        ItemId INTEGER NULL REFERENCES Items(ItemId) ON DELETE SET NULL,
                        ItemCodeSnapshot TEXT NOT NULL DEFAULT '',
                        DescriptionSnapshot TEXT NOT NULL,
                        Quantity REAL NOT NULL,
                        Unit TEXT NOT NULL DEFAULT 'Pcs',
                        UnitPrice REAL NOT NULL,
                        DiscountPercent REAL NOT NULL DEFAULT 0,
                        DiscountAmount REAL NOT NULL DEFAULT 0,
                        TaxRate REAL NOT NULL DEFAULT 0,
                        TaxAmount REAL NOT NULL DEFAULT 0,
                        LineTotal REAL NOT NULL
                    );
                    CREATE INDEX IF NOT EXISTS IX_InvoiceItems_InvoiceId ON InvoiceItems(InvoiceId);

                    CREATE TABLE IF NOT EXISTS Payments (
                        PaymentId INTEGER PRIMARY KEY AUTOINCREMENT,
                        InvoiceId INTEGER NOT NULL REFERENCES Invoices(InvoiceId) ON DELETE CASCADE,
                        PaymentDate TEXT NOT NULL,
                        Amount REAL NOT NULL,
                        PaymentMode TEXT NOT NULL DEFAULT 'Cash',
                        Reference TEXT NOT NULL DEFAULT ''
                    );

                    CREATE TABLE IF NOT EXISTS AppSettings (
                        SettingKey TEXT PRIMARY KEY,
                        SettingValue TEXT NOT NULL
                    );

                    CREATE TABLE IF NOT EXISTS AuditEvents (
                        EventId INTEGER PRIMARY KEY AUTOINCREMENT,
                        Timestamp TEXT NOT NULL,
                        User TEXT NOT NULL,
                        Action TEXT NOT NULL,
                        EntityType TEXT NOT NULL,
                        EntityId TEXT NOT NULL,
                        Details TEXT NOT NULL
                    );
                    CREATE INDEX IF NOT EXISTS IX_AuditEvents_Timestamp ON AuditEvents(Timestamp DESC);
                ";

                using (var cmd = new SQLiteCommand(ddl, conn, tx))
                {
                    cmd.ExecuteNonQuery();
                }

                using (var verCmd = new SQLiteCommand(
                    "INSERT INTO SchemaVersions (Version, AppliedAt, Description) VALUES (1, @ts, 'Initial billing schema v1');",
                    conn, tx))
                {
                    verCmd.Parameters.AddWithValue("@ts", DateTime.UtcNow.ToString("o"));
                    verCmd.ExecuteNonQuery();
                }

                tx.Commit();
            }
        }

        private static void ApplyMigrationV2(SQLiteConnection conn)
        {
            using (var tx = conn.BeginTransaction())
            {
                AddColumnIfMissing(conn, tx, "Invoices", "VehicleNameSnapshot", "TEXT NOT NULL DEFAULT ''");
                AddColumnIfMissing(conn, tx, "Invoices", "KilometersSnapshot", "TEXT NOT NULL DEFAULT ''");
                AddColumnIfMissing(conn, tx, "Invoices", "PaidServiceAmount", "REAL NOT NULL DEFAULT 0");
                AddColumnIfMissing(conn, tx, "Invoices", "BillType", "INTEGER NOT NULL DEFAULT 0");

                using (var verCmd = new SQLiteCommand(
                    "INSERT INTO SchemaVersions (Version, AppliedAt, Description) VALUES (2, @ts, 'Add VehicleNameSnapshot, KilometersSnapshot, PaidServiceAmount');",
                    conn, tx))
                {
                    verCmd.Parameters.AddWithValue("@ts", DateTime.UtcNow.ToString("o"));
                    verCmd.ExecuteNonQuery();
                }

                tx.Commit();
            }
        }

        private static void ApplyMigrationV3(SQLiteConnection conn)
        {
            using (var tx = conn.BeginTransaction())
            {
                AddColumnIfMissing(conn, tx, "Items", "LowStockThreshold", "REAL NULL");
                AddColumnIfMissing(conn, tx, "Invoices", "CancellationReason", "TEXT NOT NULL DEFAULT ''");

                const string ddl = @"
                    CREATE TABLE IF NOT EXISTS CreditNotes (
                        CreditNoteId INTEGER PRIMARY KEY AUTOINCREMENT,
                        CreditNoteNumber TEXT NOT NULL UNIQUE COLLATE NOCASE,
                        OriginalInvoiceId INTEGER NOT NULL REFERENCES Invoices(InvoiceId) ON DELETE CASCADE,
                        OriginalInvoiceNumber TEXT NOT NULL,
                        IssueDate TEXT NOT NULL,
                        Amount REAL NOT NULL,
                        Reason TEXT NOT NULL DEFAULT '',
                        IssuedBy TEXT NOT NULL DEFAULT 'Operator'
                    );

                    CREATE TABLE IF NOT EXISTS Users (
                        UserId INTEGER PRIMARY KEY AUTOINCREMENT,
                        Username TEXT NOT NULL UNIQUE COLLATE NOCASE,
                        DisplayName TEXT NOT NULL,
                        Role INTEGER NOT NULL DEFAULT 0,
                        PinHash TEXT NOT NULL DEFAULT '',
                        CanEditPrices INTEGER NOT NULL DEFAULT 1,
                        CanGiveDiscounts INTEGER NOT NULL DEFAULT 1,
                        CanCancelInvoices INTEGER NOT NULL DEFAULT 0,
                        CanManageSettings INTEGER NOT NULL DEFAULT 0,
                        CanRestoreBackup INTEGER NOT NULL DEFAULT 0,
                        IsActive INTEGER NOT NULL DEFAULT 1,
                        CreatedAt TEXT NOT NULL
                    );
                ";

                using (var cmd = new SQLiteCommand(ddl, conn, tx))
                {
                    cmd.ExecuteNonQuery();
                }

                using (var verCmd = new SQLiteCommand(
                    "INSERT INTO SchemaVersions (Version, AppliedAt, Description) VALUES (3, @ts, 'Phase 2: LowStockThreshold, CreditNotes, Users');",
                    conn, tx))
                {
                    verCmd.Parameters.AddWithValue("@ts", DateTime.UtcNow.ToString("o"));
                    verCmd.ExecuteNonQuery();
                }

                tx.Commit();
            }
        }

        private static void ApplyMigrationV4(SQLiteConnection conn)
        {
            using (var tx = conn.BeginTransaction())
            {
                AddColumnIfMissing(conn, tx, "Customers", "IsGstCustomer", "INTEGER NOT NULL DEFAULT 0");
                AddColumnIfMissing(conn, tx, "Items", "HsnSacCode", "TEXT NOT NULL DEFAULT ''");
                AddColumnIfMissing(conn, tx, "Invoices", "PlaceOfSupply", "TEXT NOT NULL DEFAULT '08-Rajasthan'");
                AddColumnIfMissing(conn, tx, "Invoices", "IsInterState", "INTEGER NOT NULL DEFAULT 0");
                AddColumnIfMissing(conn, tx, "InvoiceItems", "HsnSacSnapshot", "TEXT NOT NULL DEFAULT ''");

                // Mark any existing customer with a non-empty GSTIN as GST-registered
                using (var updCmd = new SQLiteCommand(
                    "UPDATE Customers SET IsGstCustomer = 1 WHERE IFNULL(TRIM(GSTIN), '') <> '';", conn, tx))
                {
                    updCmd.ExecuteNonQuery();
                }

                using (var verCmd = new SQLiteCommand(
                    "INSERT INTO SchemaVersions (Version, AppliedAt, Description) VALUES (4, @ts, 'Kachha vs GST separation: IsGstCustomer, HsnSacCode, PlaceOfSupply, IsInterState');",
                    conn, tx))
                {
                    verCmd.Parameters.AddWithValue("@ts", DateTime.UtcNow.ToString("o"));
                    verCmd.ExecuteNonQuery();
                }

                tx.Commit();
            }
        }

        private static void ApplyMigrationV5(SQLiteConnection conn)
        {
            using (var tx = conn.BeginTransaction())
            {
                const string ddl = @"
                    CREATE TABLE IF NOT EXISTS Employees (
                        EmployeeId INTEGER PRIMARY KEY AUTOINCREMENT,
                        Name TEXT NOT NULL,
                        Phone TEXT NOT NULL DEFAULT '',
                        Role TEXT NOT NULL DEFAULT 'Mechanic',
                        SalaryType INTEGER NOT NULL DEFAULT 0,
                        BaseSalary REAL NOT NULL DEFAULT 0,
                        JoiningDate TEXT NOT NULL,
                        Notes TEXT NOT NULL DEFAULT '',
                        IsActive INTEGER NOT NULL DEFAULT 1,
                        CreatedAt TEXT NOT NULL,
                        UpdatedAt TEXT NOT NULL
                    );
                    CREATE INDEX IF NOT EXISTS IX_Employees_Name ON Employees(Name);

                    CREATE TABLE IF NOT EXISTS SalaryAdvances (
                        AdvanceId INTEGER PRIMARY KEY AUTOINCREMENT,
                        EmployeeId INTEGER NOT NULL REFERENCES Employees(EmployeeId) ON DELETE CASCADE,
                        AdvanceDate TEXT NOT NULL,
                        Amount REAL NOT NULL,
                        PaymentMode TEXT NOT NULL DEFAULT 'Cash',
                        Notes TEXT NOT NULL DEFAULT '',
                        IsSettled INTEGER NOT NULL DEFAULT 0,
                        SettledPayrollId INTEGER NULL,
                        CreatedAt TEXT NOT NULL
                    );
                    CREATE INDEX IF NOT EXISTS IX_SalaryAdvances_Emp ON SalaryAdvances(EmployeeId, IsSettled);

                    CREATE TABLE IF NOT EXISTS SalaryPayments (
                        SalaryPaymentId INTEGER PRIMARY KEY AUTOINCREMENT,
                        EmployeeId INTEGER NOT NULL REFERENCES Employees(EmployeeId) ON DELETE CASCADE,
                        SalaryMonth TEXT NOT NULL,
                        PayDate TEXT NOT NULL,
                        BaseAmount REAL NOT NULL DEFAULT 0,
                        DaysWorked REAL NOT NULL DEFAULT 30,
                        AdvanceDeducted REAL NOT NULL DEFAULT 0,
                        BonusOrOther REAL NOT NULL DEFAULT 0,
                        NetPayable REAL NOT NULL DEFAULT 0,
                        AmountPaid REAL NOT NULL DEFAULT 0,
                        BalanceDue REAL NOT NULL DEFAULT 0,
                        PaymentMode TEXT NOT NULL DEFAULT 'Cash',
                        Notes TEXT NOT NULL DEFAULT '',
                        CreatedAt TEXT NOT NULL
                    );
                    CREATE INDEX IF NOT EXISTS IX_SalaryPayments_Month ON SalaryPayments(SalaryMonth DESC, EmployeeId);
                ";

                using (var cmd = new SQLiteCommand(ddl, conn, tx))
                {
                    cmd.ExecuteNonQuery();
                }

                using (var verCmd = new SQLiteCommand(
                    "INSERT INTO SchemaVersions (Version, AppliedAt, Description) VALUES (5, @ts, 'Basic Salary Management: Employees, SalaryAdvances, SalaryPayments');",
                    conn, tx))
                {
                    verCmd.Parameters.AddWithValue("@ts", DateTime.UtcNow.ToString("o"));
                    verCmd.ExecuteNonQuery();
                }

                tx.Commit();
            }
        }

        private static void ApplyMigrationV6(SQLiteConnection conn)
        {
            using (var tx = conn.BeginTransaction())
            {
                AddColumnIfMissing(conn, tx, "Invoices", "ShowPaymentOnBill", "INTEGER");

                using (var verCmd = new SQLiteCommand(
                    "INSERT INTO SchemaVersions (Version, AppliedAt, Description) VALUES (6, @ts, 'Per-invoice ShowPaymentOnBill option');",
                    conn, tx))
                {
                    verCmd.Parameters.AddWithValue("@ts", DateTime.UtcNow.ToString("o"));
                    verCmd.ExecuteNonQuery();
                }

                tx.Commit();
            }
        }

        private static void ApplyMigrationV7(SQLiteConnection conn)
        {
            using (var tx = conn.BeginTransaction())
            {
                AddColumnIfMissing(conn, tx, "Invoices", "PaidServiceTaxRate", "REAL NOT NULL DEFAULT 0");
                AddColumnIfMissing(conn, tx, "Invoices", "PaidServiceTaxAmount", "REAL NOT NULL DEFAULT 0");
                AddColumnIfMissing(conn, tx, "Invoices", "RoundOffAmount", "REAL NOT NULL DEFAULT 0");
                AddColumnIfMissing(conn, tx, "Invoices", "IsReverseCharge", "INTEGER NOT NULL DEFAULT 0");
                AddColumnIfMissing(conn, tx, "Invoices", "JobCardNumber", "TEXT NOT NULL DEFAULT ''");
                AddColumnIfMissing(conn, tx, "Invoices", "ChassisOrEngineNumber", "TEXT NOT NULL DEFAULT ''");
                AddColumnIfMissing(conn, tx, "Invoices", "NextServiceDue", "TEXT NOT NULL DEFAULT ''");
                AddColumnIfMissing(conn, tx, "Invoices", "InsuranceOrShipToDetails", "TEXT NOT NULL DEFAULT ''");

                using (var verCmd = new SQLiteCommand(
                    "INSERT INTO SchemaVersions (Version, AppliedAt, Description) VALUES (7, @ts, 'GST PaidService tax, RoundOff, ReverseCharge, Garage & Insurance fields');",
                    conn, tx))
                {
                    verCmd.Parameters.AddWithValue("@ts", DateTime.UtcNow.ToString("o"));
                    verCmd.ExecuteNonQuery();
                }

                tx.Commit();
            }
        }

        private static void ApplyMigrationV8(SQLiteConnection conn)
        {
            using (var tx = conn.BeginTransaction())
            {
                const string ddl = @"
                    CREATE TABLE IF NOT EXISTS InsuranceQuotations (
                        QuotationId INTEGER PRIMARY KEY AUTOINCREMENT,
                        QuotationNumber TEXT NOT NULL UNIQUE COLLATE NOCASE,
                        QuotationDate TEXT NOT NULL,
                        EstimateStage INTEGER NOT NULL DEFAULT 0,
                        Status INTEGER NOT NULL DEFAULT 0,
                        CustomerId INTEGER NULL REFERENCES Customers(CustomerId) ON DELETE SET NULL,
                        CustomerName TEXT NOT NULL,
                        Address TEXT NOT NULL DEFAULT '',
                        Mobile TEXT NOT NULL DEFAULT '',
                        Phone TEXT NOT NULL DEFAULT '',
                        EngineNumber TEXT NOT NULL DEFAULT '',
                        ChassisNumber TEXT NOT NULL DEFAULT '',
                        PolicyNumber TEXT NOT NULL DEFAULT '',
                        ClaimNumber TEXT NOT NULL DEFAULT '',
                        InsuranceCompany TEXT NOT NULL DEFAULT '',
                        SurveyorName TEXT NOT NULL DEFAULT '',
                        SurveyorPhone TEXT NOT NULL DEFAULT '',
                        VehicleRegNumber TEXT NOT NULL DEFAULT '',
                        NormalizedVehicle TEXT NOT NULL DEFAULT '',
                        VehicleModel TEXT NOT NULL DEFAULT '',
                        Kilometers TEXT NOT NULL DEFAULT '',
                        IncludeGst INTEGER NOT NULL DEFAULT 0,
                        PartsGstRate REAL NOT NULL DEFAULT 18,
                        LabourGstRate REAL NOT NULL DEFAULT 18,
                        PartsTotal REAL NOT NULL DEFAULT 0,
                        OpenFitTotal REAL NOT NULL DEFAULT 0,
                        DentCutTotal REAL NOT NULL DEFAULT 0,
                        PaintingTotal REAL NOT NULL DEFAULT 0,
                        LabourTotal REAL NOT NULL DEFAULT 0,
                        PartsGstAmount REAL NOT NULL DEFAULT 0,
                        LabourGstAmount REAL NOT NULL DEFAULT 0,
                        GrandTotal REAL NOT NULL DEFAULT 0,
                        TermsAndConditions TEXT NOT NULL DEFAULT '',
                        Notes TEXT NOT NULL DEFAULT '',
                        ConvertedInvoiceId INTEGER NULL,
                        CreatedAt TEXT NOT NULL,
                        UpdatedAt TEXT NOT NULL
                    );
                    CREATE INDEX IF NOT EXISTS IX_InsuranceQuotations_Date ON InsuranceQuotations(QuotationDate DESC, QuotationId DESC);
                    CREATE INDEX IF NOT EXISTS IX_InsuranceQuotations_Vehicle ON InsuranceQuotations(NormalizedVehicle);
                    CREATE INDEX IF NOT EXISTS IX_InsuranceQuotations_Policy ON InsuranceQuotations(PolicyNumber);

                    CREATE TABLE IF NOT EXISTS InsuranceQuotationItems (
                        QuotationItemId INTEGER PRIMARY KEY AUTOINCREMENT,
                        QuotationId INTEGER NOT NULL REFERENCES InsuranceQuotations(QuotationId) ON DELETE CASCADE,
                        SerialNo INTEGER NOT NULL,
                        ItemId INTEGER NULL REFERENCES Items(ItemId) ON DELETE SET NULL,
                        Particulars TEXT NOT NULL,
                        PartMaterialType TEXT NOT NULL DEFAULT '',
                        Quantity REAL NOT NULL DEFAULT 1,
                        PartRate REAL NOT NULL DEFAULT 0,
                        PartsAmount REAL NOT NULL DEFAULT 0,
                        OpeningFittingAmount REAL NOT NULL DEFAULT 0,
                        DentingCuttingAmount REAL NOT NULL DEFAULT 0,
                        PaintingAmount REAL NOT NULL DEFAULT 0,
                        LineTotal REAL NOT NULL DEFAULT 0
                    );
                    CREATE INDEX IF NOT EXISTS IX_InsuranceQuotationItems_QId ON InsuranceQuotationItems(QuotationId, SerialNo);
                ";

                using (var cmd = new SQLiteCommand(ddl, conn, tx))
                {
                    cmd.ExecuteNonQuery();
                }

                using (var verCmd = new SQLiteCommand(
                    "INSERT INTO SchemaVersions (Version, AppliedAt, Description) VALUES (8, @ts, 'Separate Insurance Quotations & Multi-Column Labour Estimates');",
                    conn, tx))
                {
                    verCmd.Parameters.AddWithValue("@ts", DateTime.UtcNow.ToString("o"));
                    verCmd.ExecuteNonQuery();
                }

                tx.Commit();
            }
        }

        private static void ApplyMigrationV9(SQLiteConnection conn)
        {
            using (var tx = conn.BeginTransaction())
            {
                const string ddl = @"
                    CREATE TABLE IF NOT EXISTS InvoiceVersions (
                        VersionId INTEGER PRIMARY KEY AUTOINCREMENT,
                        InvoiceId INTEGER NOT NULL REFERENCES Invoices(InvoiceId) ON DELETE RESTRICT,
                        VersionNumber INTEGER NOT NULL,
                        ReplacedAt TEXT NOT NULL,
                        ReplacedBy TEXT NOT NULL DEFAULT '',
                        SnapshotXml TEXT NOT NULL,
                        UNIQUE (InvoiceId, VersionNumber)
                    );
                ";

                using (var cmd = new SQLiteCommand(ddl, conn, tx))
                {
                    cmd.ExecuteNonQuery();
                }

                using (var verCmd = new SQLiteCommand(
                    "INSERT INTO SchemaVersions (Version, AppliedAt, Description) VALUES (9, @ts, 'Keep every earlier version of an edited bill');",
                    conn, tx))
                {
                    verCmd.Parameters.AddWithValue("@ts", DateTime.UtcNow.ToString("o"));
                    verCmd.ExecuteNonQuery();
                }

                tx.Commit();
            }
        }

        private static void AddColumnIfMissing(SQLiteConnection conn, SQLiteTransaction tx, string table, string column, string definition)
        {
            using (var checkCmd = new SQLiteCommand($"PRAGMA table_info({table});", conn, tx))
            using (var reader = checkCmd.ExecuteReader())
            {
                while (reader.Read())
                {
                    if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
                        return;
                }
            }

            using (var alterCmd = new SQLiteCommand($"ALTER TABLE {table} ADD COLUMN {column} {definition};", conn, tx))
            {
                alterCmd.ExecuteNonQuery();
            }
        }

        private static void ExecuteNonQuery(SQLiteConnection conn, string sql)
        {
            using (var cmd = new SQLiteCommand(sql, conn))
            {
                cmd.ExecuteNonQuery();
            }
        }
    }
}
