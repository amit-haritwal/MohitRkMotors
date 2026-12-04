using MohitRkMotors.Billing.Core.Data;
using MohitRkMotors.Billing.Core.Models;
using MohitRkMotors.Billing.Core.Services;

namespace MohitRkMotors.Billing.App.Services
{
    public class AppContextService
    {
        public AppPaths Paths { get; }
        public DatabaseMigrator Migrator { get; }
        public SettingsRepository SettingsRepo { get; }
        public ItemRepository ItemRepo { get; }
        public CustomerRepository CustomerRepo { get; }
        public InvoiceRepository InvoiceRepo { get; }
        public InsuranceQuotationRepository InsuranceQuotationRepo { get; }
        public PaymentRepository PaymentRepo { get; }
        public SalaryRepository SalaryRepo { get; }
        public AuditRepository AuditRepo { get; }
        public CatalogueImportService ImportService { get; }
        public BackupService BackupService { get; }
        public ReportService ReportService { get; }
        public ErrorLogger Logger { get; }
        public BusinessSettings Settings { get; set; }

        public AppContextService()
        {
            Paths = new AppPaths();
            Migrator = new DatabaseMigrator(Paths);
            Migrator.InitializeAndMigrate();

            SettingsRepo = new SettingsRepository(Paths);
            ItemRepo = new ItemRepository(Paths);
            CustomerRepo = new CustomerRepository(Paths);
            InvoiceRepo = new InvoiceRepository(Paths);
            InsuranceQuotationRepo = new InsuranceQuotationRepository(Paths);
            PaymentRepo = new PaymentRepository(Paths);
            SalaryRepo = new SalaryRepository(Paths);
            AuditRepo = new AuditRepository(Paths);
            ImportService = new CatalogueImportService(Paths, ItemRepo);
            BackupService = new BackupService(Paths, SettingsRepo, AuditRepo);
            ReportService = new ReportService(Paths);
            Logger = new ErrorLogger(Paths);
            Settings = SettingsRepo.Load();

            try
            {
                BackupService.RunAutoBackupIfDue(Settings);
                Settings = SettingsRepo.Load();
            }
            catch (System.Exception ex)
            {
                Logger.LogError("AutoBackup", ex);
            }
        }

        public void ReloadSettings()
        {
            Settings = SettingsRepo.Load();
        }
    }
}
