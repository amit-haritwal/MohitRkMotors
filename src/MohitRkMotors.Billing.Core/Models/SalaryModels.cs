using System;

namespace MohitRkMotors.Billing.Core.Models
{
    public enum SalaryType
    {
        Monthly = 0,
        Daily = 1
    }

    public class Employee
    {
        public long EmployeeId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string Role { get; set; } = "Mechanic";
        public SalaryType SalaryType { get; set; } = SalaryType.Monthly;
        public decimal BaseSalary { get; set; }
        public DateTime JoiningDate { get; set; } = DateTime.Today;
        public string Notes { get; set; } = string.Empty;
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }

        public string SalaryTypeLabel => SalaryType == SalaryType.Daily ? "Daily Wage" : "Monthly";
        public string DisplayLabel => $"{Name} ({Role})";
    }

    public class SalaryAdvance
    {
        public long AdvanceId { get; set; }
        public long EmployeeId { get; set; }
        public string EmployeeName { get; set; } = string.Empty;
        public DateTime AdvanceDate { get; set; } = DateTime.Today;
        public decimal Amount { get; set; }
        public string PaymentMode { get; set; } = "Cash";
        public string Notes { get; set; } = string.Empty;
        public bool IsSettled { get; set; }
        public long? SettledPayrollId { get; set; }
        public DateTime CreatedAt { get; set; }

        public string StatusLabel => IsSettled ? "Settled" : "Pending";
    }

    public class SalaryPayment
    {
        public long SalaryPaymentId { get; set; }
        public long EmployeeId { get; set; }
        public string EmployeeName { get; set; } = string.Empty;
        public string EmployeeRole { get; set; } = string.Empty;
        public string SalaryMonth { get; set; } = DateTime.Today.ToString("yyyy-MM");
        public DateTime PayDate { get; set; } = DateTime.Today;
        public decimal BaseAmount { get; set; }
        public decimal DaysWorked { get; set; } = 30m;
        public decimal AdvanceDeducted { get; set; }
        public decimal BonusOrOther { get; set; }
        public decimal NetPayable { get; set; }
        public decimal AmountPaid { get; set; }
        public decimal BalanceDue { get; set; }
        public string PaymentMode { get; set; } = "Cash";
        public string Notes { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }

        public string PayStatusLabel => BalanceDue <= 0.009m ? "Paid" : (AmountPaid > 0.009m ? "Partial" : "Unpaid");
    }

    public class EmployeeSalarySummary
    {
        public Employee Employee { get; set; }
        public string SalaryMonth { get; set; } = string.Empty;
        public decimal PendingAdvanceTotal { get; set; }
        public decimal AlreadyPaidThisMonth { get; set; }
        public decimal SuggestedBasePay { get; set; }
        public decimal SuggestedNetPayable { get; set; }
    }
}
