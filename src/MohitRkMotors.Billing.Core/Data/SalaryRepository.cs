using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using MohitRkMotors.Billing.Core.Models;

namespace MohitRkMotors.Billing.Core.Data
{
    public class SalaryRepository
    {
        private readonly AppPaths _paths;

        public SalaryRepository(AppPaths paths)
        {
            _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        }

        public List<Employee> GetEmployees(bool includeInactive = false, string search = null)
        {
            var list = new List<Employee>();
            var trimmed = (search ?? string.Empty).Trim();

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var cmd = new SQLiteCommand(@"
                    SELECT EmployeeId, Name, Phone, Role, SalaryType, BaseSalary, JoiningDate, Notes, IsActive, CreatedAt, UpdatedAt
                    FROM Employees
                    WHERE (@inc = 1 OR IsActive = 1)
                      AND (@q = '' OR Name LIKE @like OR Phone LIKE @like OR Role LIKE @like)
                    ORDER BY IsActive DESC, Name ASC;", conn))
                {
                    cmd.Parameters.AddWithValue("@inc", includeInactive ? 1 : 0);
                    cmd.Parameters.AddWithValue("@q", trimmed);
                    cmd.Parameters.AddWithValue("@like", $"%{trimmed}%");

                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            list.Add(MapEmployee(r));
                        }
                    }
                }
            }
            return list;
        }

        public long SaveEmployee(Employee emp, string actingUser = "Operator")
        {
            if (emp == null) throw new ArgumentNullException(nameof(emp));
            if (string.IsNullOrWhiteSpace(emp.Name))
                throw new ArgumentException("Employee name is required.");
            if (emp.BaseSalary < 0m)
                throw new ArgumentException("Base salary cannot be negative.");

            var nowUtc = DateTime.UtcNow.ToString("o");
            var joinStr = (emp.JoiningDate == default(DateTime) ? DateTime.Today : emp.JoiningDate).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                {
                    if (emp.EmployeeId == 0)
                    {
                        using (var cmd = new SQLiteCommand(@"
                            INSERT INTO Employees (Name, Phone, Role, SalaryType, BaseSalary, JoiningDate, Notes, IsActive, CreatedAt, UpdatedAt)
                            VALUES (@name, @phone, @role, @stype, @sal, @join, @notes, @active, @now, @now);
                            SELECT last_insert_rowid();", conn, tx))
                        {
                            cmd.Parameters.AddWithValue("@name", emp.Name.Trim());
                            cmd.Parameters.AddWithValue("@phone", (emp.Phone ?? string.Empty).Trim());
                            cmd.Parameters.AddWithValue("@role", string.IsNullOrWhiteSpace(emp.Role) ? "Mechanic" : emp.Role.Trim());
                            cmd.Parameters.AddWithValue("@stype", (int)emp.SalaryType);
                            cmd.Parameters.AddWithValue("@sal", Convert.ToDouble(emp.BaseSalary, CultureInfo.InvariantCulture));
                            cmd.Parameters.AddWithValue("@join", joinStr);
                            cmd.Parameters.AddWithValue("@notes", (emp.Notes ?? string.Empty).Trim());
                            cmd.Parameters.AddWithValue("@active", emp.IsActive ? 1 : 0);
                            cmd.Parameters.AddWithValue("@now", nowUtc);
                            emp.EmployeeId = Convert.ToInt64(cmd.ExecuteScalar());
                        }
                        AuditRepository.Log(conn, tx, "CreateEmployee", "Employee", emp.EmployeeId.ToString(),
                            $"Name={emp.Name.Trim()}, Role={emp.Role}, BaseSalary={emp.BaseSalary:0.00}", actingUser);
                    }
                    else
                    {
                        using (var cmd = new SQLiteCommand(@"
                            UPDATE Employees
                            SET Name = @name, Phone = @phone, Role = @role, SalaryType = @stype,
                                BaseSalary = @sal, JoiningDate = @join, Notes = @notes, IsActive = @active, UpdatedAt = @now
                            WHERE EmployeeId = @id;", conn, tx))
                        {
                            cmd.Parameters.AddWithValue("@id", emp.EmployeeId);
                            cmd.Parameters.AddWithValue("@name", emp.Name.Trim());
                            cmd.Parameters.AddWithValue("@phone", (emp.Phone ?? string.Empty).Trim());
                            cmd.Parameters.AddWithValue("@role", string.IsNullOrWhiteSpace(emp.Role) ? "Mechanic" : emp.Role.Trim());
                            cmd.Parameters.AddWithValue("@stype", (int)emp.SalaryType);
                            cmd.Parameters.AddWithValue("@sal", Convert.ToDouble(emp.BaseSalary, CultureInfo.InvariantCulture));
                            cmd.Parameters.AddWithValue("@join", joinStr);
                            cmd.Parameters.AddWithValue("@notes", (emp.Notes ?? string.Empty).Trim());
                            cmd.Parameters.AddWithValue("@active", emp.IsActive ? 1 : 0);
                            cmd.Parameters.AddWithValue("@now", nowUtc);
                            cmd.ExecuteNonQuery();
                        }
                        AuditRepository.Log(conn, tx, "UpdateEmployee", "Employee", emp.EmployeeId.ToString(),
                            $"Name={emp.Name.Trim()}, Role={emp.Role}, BaseSalary={emp.BaseSalary:0.00}", actingUser);
                    }

                    tx.Commit();
                }
            }
            return emp.EmployeeId;
        }

        public void SetEmployeeActive(long employeeId, bool isActive, string actingUser = "Operator")
        {
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                {
                    using (var cmd = new SQLiteCommand("UPDATE Employees SET IsActive = @act, UpdatedAt = @now WHERE EmployeeId = @id;", conn, tx))
                    {
                        cmd.Parameters.AddWithValue("@act", isActive ? 1 : 0);
                        cmd.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o"));
                        cmd.Parameters.AddWithValue("@id", employeeId);
                        cmd.ExecuteNonQuery();
                    }
                    AuditRepository.Log(conn, tx, isActive ? "ActivateEmployee" : "DeactivateEmployee", "Employee", employeeId.ToString(), $"IsActive={isActive}", actingUser);
                    tx.Commit();
                }
            }
        }

        public long RecordAdvance(long employeeId, DateTime date, decimal amount, string paymentMode, string notes, string actingUser = "Operator")
        {
            if (employeeId <= 0) throw new ArgumentException("Select an employee.");
            if (amount <= 0m) throw new ArgumentException("Advance amount must be greater than zero.");

            var nowUtc = DateTime.UtcNow.ToString("o");
            var dateStr = (date == default(DateTime) ? DateTime.Today : date).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                {
                    long id;
                    using (var cmd = new SQLiteCommand(@"
                        INSERT INTO SalaryAdvances (EmployeeId, AdvanceDate, Amount, PaymentMode, Notes, IsSettled, CreatedAt)
                        VALUES (@emp, @dt, @amt, @mode, @notes, 0, @now);
                        SELECT last_insert_rowid();", conn, tx))
                    {
                        cmd.Parameters.AddWithValue("@emp", employeeId);
                        cmd.Parameters.AddWithValue("@dt", dateStr);
                        cmd.Parameters.AddWithValue("@amt", Convert.ToDouble(amount, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@mode", string.IsNullOrWhiteSpace(paymentMode) ? "Cash" : paymentMode.Trim());
                        cmd.Parameters.AddWithValue("@notes", (notes ?? string.Empty).Trim());
                        cmd.Parameters.AddWithValue("@now", nowUtc);
                        id = Convert.ToInt64(cmd.ExecuteScalar());
                    }

                    AuditRepository.Log(conn, tx, "SalaryAdvance", "Employee", employeeId.ToString(),
                        $"Amount={amount:0.00}, Mode={paymentMode}", actingUser);
                    tx.Commit();
                    return id;
                }
            }
        }

        public List<SalaryAdvance> GetAdvances(long? employeeId = null, bool unsettledOnly = false)
        {
            var list = new List<SalaryAdvance>();
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var cmd = new SQLiteCommand(@"
                    SELECT a.AdvanceId, a.EmployeeId, e.Name, a.AdvanceDate, a.Amount, a.PaymentMode, a.Notes, a.IsSettled, a.SettledPayrollId, a.CreatedAt
                    FROM SalaryAdvances a
                    INNER JOIN Employees e ON e.EmployeeId = a.EmployeeId
                    WHERE (@emp IS NULL OR a.EmployeeId = @emp)
                      AND (@unsettled = 0 OR a.IsSettled = 0)
                    ORDER BY a.AdvanceDate DESC, a.AdvanceId DESC;", conn))
                {
                    cmd.Parameters.AddWithValue("@emp", employeeId.HasValue ? (object)employeeId.Value : DBNull.Value);
                    cmd.Parameters.AddWithValue("@unsettled", unsettledOnly ? 1 : 0);
                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            list.Add(new SalaryAdvance
                            {
                                AdvanceId = r.GetInt64(0),
                                EmployeeId = r.GetInt64(1),
                                EmployeeName = r.GetString(2),
                                AdvanceDate = DateTime.ParseExact(r.GetString(3), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                                Amount = Convert.ToDecimal(r.GetDouble(4), CultureInfo.InvariantCulture),
                                PaymentMode = r.GetString(5),
                                Notes = r.GetString(6),
                                IsSettled = r.GetInt32(7) == 1,
                                SettledPayrollId = r.IsDBNull(8) ? (long?)null : r.GetInt64(8),
                                CreatedAt = DateTime.Parse(r.GetString(9), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
                            });
                        }
                    }
                }
            }
            return list;
        }

        public void DeleteAdvance(long advanceId, string actingUser = "Operator")
        {
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                {
                    using (var cmd = new SQLiteCommand("DELETE FROM SalaryAdvances WHERE AdvanceId = @id;", conn, tx))
                    {
                        cmd.Parameters.AddWithValue("@id", advanceId);
                        cmd.ExecuteNonQuery();
                    }
                    AuditRepository.Log(conn, tx, "DeleteSalaryAdvance", "SalaryAdvance", advanceId.ToString(), "Deleted salary advance", actingUser);
                    tx.Commit();
                }
            }
        }

        public EmployeeSalarySummary GetEmployeeSalarySummary(long employeeId, string salaryMonth)
        {
            Employee emp = null;
            decimal pendingAdv = 0m;
            decimal paidThisMonth = 0m;
            decimal settledAdvThisMonth = 0m;
            decimal bonusThisMonth = 0m;

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var cmd = new SQLiteCommand(
                    "SELECT EmployeeId, Name, Phone, Role, SalaryType, BaseSalary, JoiningDate, Notes, IsActive, CreatedAt, UpdatedAt FROM Employees WHERE EmployeeId = @id;", conn))
                {
                    cmd.Parameters.AddWithValue("@id", employeeId);
                    using (var r = cmd.ExecuteReader())
                    {
                        if (r.Read()) emp = MapEmployee(r);
                    }
                }

                if (emp == null) throw new InvalidOperationException("Employee not found.");

                using (var cmd = new SQLiteCommand(
                    "SELECT IFNULL(SUM(Amount), 0) FROM SalaryAdvances WHERE EmployeeId = @id AND IsSettled = 0;", conn))
                {
                    cmd.Parameters.AddWithValue("@id", employeeId);
                    pendingAdv = Convert.ToDecimal(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
                }

                using (var cmd = new SQLiteCommand(
                    "SELECT IFNULL(SUM(AmountPaid), 0), IFNULL(SUM(AdvanceDeducted), 0), IFNULL(SUM(BonusOrOther), 0) FROM SalaryPayments WHERE EmployeeId = @id AND SalaryMonth = @m;", conn))
                {
                    cmd.Parameters.AddWithValue("@id", employeeId);
                    cmd.Parameters.AddWithValue("@m", salaryMonth ?? DateTime.Today.ToString("yyyy-MM"));
                    using (var r = cmd.ExecuteReader())
                    {
                        if (r.Read())
                        {
                            paidThisMonth = Convert.ToDecimal(r.GetDouble(0), CultureInfo.InvariantCulture);
                            settledAdvThisMonth = Convert.ToDecimal(r.GetDouble(1), CultureInfo.InvariantCulture);
                            bonusThisMonth = Convert.ToDecimal(r.GetDouble(2), CultureInfo.InvariantCulture);
                        }
                    }
                }
            }

            var suggestedBase = emp.SalaryType == SalaryType.Daily ? emp.BaseSalary * 26m : emp.BaseSalary;
            var suggestedNet = Math.Max(0m, suggestedBase - pendingAdv - paidThisMonth - settledAdvThisMonth + bonusThisMonth);
            return new EmployeeSalarySummary
            {
                Employee = emp,
                SalaryMonth = salaryMonth,
                PendingAdvanceTotal = pendingAdv,
                AlreadyPaidThisMonth = paidThisMonth,
                SuggestedBasePay = suggestedBase,
                SuggestedNetPayable = suggestedNet
            };
        }

        public SalaryPayment PaySalary(SalaryPayment payment, bool settleUnsettledAdvances = true, string actingUser = "Operator")
        {
            if (payment == null) throw new ArgumentNullException(nameof(payment));
            if (payment.EmployeeId <= 0) throw new ArgumentException("Please select an employee.");
            if (string.IsNullOrWhiteSpace(payment.SalaryMonth))
                payment.SalaryMonth = DateTime.Today.ToString("yyyy-MM");

            payment.NetPayable = Math.Max(0m, Math.Round(payment.BaseAmount - payment.AdvanceDeducted + payment.BonusOrOther, 2, MidpointRounding.AwayFromZero));
            payment.AmountPaid = Math.Max(0m, Math.Round(payment.AmountPaid, 2, MidpointRounding.AwayFromZero));
            payment.BalanceDue = Math.Max(0m, Math.Round(payment.NetPayable - payment.AmountPaid, 2, MidpointRounding.AwayFromZero));

            var nowUtc = DateTime.UtcNow.ToString("o");
            var payDateStr = (payment.PayDate == default(DateTime) ? DateTime.Today : payment.PayDate).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction(IsolationLevel.Serializable))
                {
                    using (var cmd = new SQLiteCommand(@"
                        INSERT INTO SalaryPayments (
                            EmployeeId, SalaryMonth, PayDate, BaseAmount, DaysWorked,
                            AdvanceDeducted, BonusOrOther, NetPayable, AmountPaid, BalanceDue,
                            PaymentMode, Notes, CreatedAt
                        ) VALUES (
                            @emp, @month, @pdate, @base, @days,
                            @adv, @bonus, @net, @paid, @bal,
                            @mode, @notes, @now
                        );
                        SELECT last_insert_rowid();", conn, tx))
                    {
                        cmd.Parameters.AddWithValue("@emp", payment.EmployeeId);
                        cmd.Parameters.AddWithValue("@month", payment.SalaryMonth.Trim());
                        cmd.Parameters.AddWithValue("@pdate", payDateStr);
                        cmd.Parameters.AddWithValue("@base", Convert.ToDouble(payment.BaseAmount, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@days", Convert.ToDouble(payment.DaysWorked, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@adv", Convert.ToDouble(payment.AdvanceDeducted, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@bonus", Convert.ToDouble(payment.BonusOrOther, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@net", Convert.ToDouble(payment.NetPayable, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@paid", Convert.ToDouble(payment.AmountPaid, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@bal", Convert.ToDouble(payment.BalanceDue, CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@mode", string.IsNullOrWhiteSpace(payment.PaymentMode) ? "Cash" : payment.PaymentMode.Trim());
                        cmd.Parameters.AddWithValue("@notes", (payment.Notes ?? string.Empty).Trim());
                        cmd.Parameters.AddWithValue("@now", nowUtc);
                        payment.SalaryPaymentId = Convert.ToInt64(cmd.ExecuteScalar());
                    }

                    if (settleUnsettledAdvances && payment.AdvanceDeducted > 0m)
                    {
                        using (var advCmd = new SQLiteCommand(@"
                            UPDATE SalaryAdvances
                            SET IsSettled = 1, SettledPayrollId = @pid
                            WHERE EmployeeId = @emp AND IsSettled = 0;", conn, tx))
                        {
                            advCmd.Parameters.AddWithValue("@pid", payment.SalaryPaymentId);
                            advCmd.Parameters.AddWithValue("@emp", payment.EmployeeId);
                            advCmd.ExecuteNonQuery();
                        }
                    }

                    AuditRepository.Log(conn, tx, "PaySalary", "SalaryPayment", payment.SalaryPaymentId.ToString(),
                        $"EmpId={payment.EmployeeId}, Month={payment.SalaryMonth}, Paid={payment.AmountPaid:0.00}", actingUser);
                    tx.Commit();
                }
            }

            return payment;
        }

        public List<SalaryPayment> GetSalaryPayments(string monthFilter = null, long? employeeId = null)
        {
            var list = new List<SalaryPayment>();
            var m = (monthFilter ?? string.Empty).Trim();
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var cmd = new SQLiteCommand(@"
                    SELECT p.SalaryPaymentId, p.EmployeeId, e.Name, e.Role, p.SalaryMonth, p.PayDate,
                           p.BaseAmount, p.DaysWorked, p.AdvanceDeducted, p.BonusOrOther,
                           p.NetPayable, p.AmountPaid, p.BalanceDue, p.PaymentMode, p.Notes, p.CreatedAt
                    FROM SalaryPayments p
                    INNER JOIN Employees e ON e.EmployeeId = p.EmployeeId
                    WHERE (@m = '' OR p.SalaryMonth = @m)
                      AND (@emp IS NULL OR p.EmployeeId = @emp)
                    ORDER BY p.PayDate DESC, p.SalaryPaymentId DESC;", conn))
                {
                    cmd.Parameters.AddWithValue("@m", m);
                    cmd.Parameters.AddWithValue("@emp", employeeId.HasValue ? (object)employeeId.Value : DBNull.Value);
                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            list.Add(new SalaryPayment
                            {
                                SalaryPaymentId = r.GetInt64(0),
                                EmployeeId = r.GetInt64(1),
                                EmployeeName = r.GetString(2),
                                EmployeeRole = r.GetString(3),
                                SalaryMonth = r.GetString(4),
                                PayDate = DateTime.ParseExact(r.GetString(5), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                                BaseAmount = Convert.ToDecimal(r.GetDouble(6), CultureInfo.InvariantCulture),
                                DaysWorked = Convert.ToDecimal(r.GetDouble(7), CultureInfo.InvariantCulture),
                                AdvanceDeducted = Convert.ToDecimal(r.GetDouble(8), CultureInfo.InvariantCulture),
                                BonusOrOther = Convert.ToDecimal(r.GetDouble(9), CultureInfo.InvariantCulture),
                                NetPayable = Convert.ToDecimal(r.GetDouble(10), CultureInfo.InvariantCulture),
                                AmountPaid = Convert.ToDecimal(r.GetDouble(11), CultureInfo.InvariantCulture),
                                BalanceDue = Convert.ToDecimal(r.GetDouble(12), CultureInfo.InvariantCulture),
                                PaymentMode = r.GetString(13),
                                Notes = r.GetString(14),
                                CreatedAt = DateTime.Parse(r.GetString(15), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
                            });
                        }
                    }
                }
            }
            return list;
        }

        public void DeleteSalaryPayment(long salaryPaymentId, string actingUser = "Operator")
        {
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                {
                    using (var unsettle = new SQLiteCommand(
                        "UPDATE SalaryAdvances SET IsSettled = 0, SettledPayrollId = NULL WHERE SettledPayrollId = @pid;", conn, tx))
                    {
                        unsettle.Parameters.AddWithValue("@pid", salaryPaymentId);
                        unsettle.ExecuteNonQuery();
                    }

                    using (var cmd = new SQLiteCommand("DELETE FROM SalaryPayments WHERE SalaryPaymentId = @pid;", conn, tx))
                    {
                        cmd.Parameters.AddWithValue("@pid", salaryPaymentId);
                        cmd.ExecuteNonQuery();
                    }

                    AuditRepository.Log(conn, tx, "DeleteSalaryPayment", "SalaryPayment", salaryPaymentId.ToString(),
                        "Deleted salary payment & restored linked advances", actingUser);
                    tx.Commit();
                }
            }
        }

        private static Employee MapEmployee(SQLiteDataReader r)
        {
            return new Employee
            {
                EmployeeId = r.GetInt64(0),
                Name = r.GetString(1),
                Phone = r.GetString(2),
                Role = r.GetString(3),
                SalaryType = (SalaryType)r.GetInt32(4),
                BaseSalary = Convert.ToDecimal(r.GetDouble(5), CultureInfo.InvariantCulture),
                JoiningDate = DateTime.ParseExact(r.GetString(6), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                Notes = r.GetString(7),
                IsActive = r.GetInt32(8) == 1,
                CreatedAt = DateTime.Parse(r.GetString(9), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                UpdatedAt = DateTime.Parse(r.GetString(10), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
            };
        }
    }
}
