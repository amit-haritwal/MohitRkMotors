using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using MohitRkMotors.Billing.Core.Models;
using MohitRkMotors.Billing.Core.Services;

namespace MohitRkMotors.Billing.Core.Data
{
    public class CustomerRepository
    {
        private readonly AppPaths _paths;

        public CustomerRepository(AppPaths paths)
        {
            _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        }

        public List<Customer> Search(string query = null)
        {
            var list = new List<Customer>();
            var trimmed = (query ?? string.Empty).Trim();
            var normPhone = NormalizationHelper.NormalizePhone(trimmed);

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var cmd = new SQLiteCommand(@"
                    SELECT CustomerId, Name, Phone, NormalizedPhone, Address, GSTIN, CreatedAt
                    FROM Customers
                    WHERE (@empty = 1 OR Name LIKE @like OR Phone LIKE @like OR (@hasNorm = 1 AND NormalizedPhone LIKE @normLike))
                    ORDER BY Name ASC
                    LIMIT 200;", conn))
                {
                    cmd.Parameters.AddWithValue("@empty", string.IsNullOrEmpty(trimmed) ? 1 : 0);
                    cmd.Parameters.AddWithValue("@like", $"%{trimmed}%");
                    cmd.Parameters.AddWithValue("@hasNorm", string.IsNullOrEmpty(normPhone) ? 0 : 1);
                    cmd.Parameters.AddWithValue("@normLike", $"%{normPhone}%");

                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            list.Add(new Customer
                            {
                                CustomerId = r.GetInt64(0),
                                Name = r.GetString(1),
                                Phone = r.GetString(2),
                                NormalizedPhone = r.GetString(3),
                                Address = r.GetString(4),
                                GSTIN = r.IsDBNull(5) ? null : r.GetString(5),
                                CreatedAt = DateTime.Parse(r.GetString(6), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
                            });
                        }
                    }
                }
            }
            return list;
        }

        public List<Vehicle> GetVehiclesForCustomer(long customerId)
        {
            var list = new List<Vehicle>();
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var cmd = new SQLiteCommand(@"
                    SELECT VehicleId, CustomerId, RegistrationNumber, NormalizedRegistration, MakeModel
                    FROM Vehicles
                    WHERE CustomerId = @cid
                    ORDER BY RegistrationNumber ASC;", conn))
                {
                    cmd.Parameters.AddWithValue("@cid", customerId);
                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            list.Add(new Vehicle
                            {
                                VehicleId = r.GetInt64(0),
                                CustomerId = r.IsDBNull(1) ? (long?)null : r.GetInt64(1),
                                RegistrationNumber = r.GetString(2),
                                NormalizedRegistration = r.GetString(3),
                                MakeModel = r.IsDBNull(4) ? null : r.GetString(4)
                            });
                        }
                    }
                }
            }
            return list;
        }

        public long Save(Customer customer)
        {
            if (customer == null) throw new ArgumentNullException(nameof(customer));
            if (string.IsNullOrWhiteSpace(customer.Name)) throw new ArgumentException("Customer name is required.");

            var normPhone = NormalizationHelper.NormalizePhone(customer.Phone);
            var now = DateTime.UtcNow.ToString("o");

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                if (customer.CustomerId == 0)
                {
                    using (var cmd = new SQLiteCommand(@"
                        INSERT INTO Customers (Name, Phone, NormalizedPhone, Address, GSTIN, CreatedAt)
                        VALUES (@name, @phone, @nphone, @addr, @gstin, @now);
                        SELECT last_insert_rowid();", conn))
                    {
                        cmd.Parameters.AddWithValue("@name", customer.Name.Trim());
                        cmd.Parameters.AddWithValue("@phone", (customer.Phone ?? string.Empty).Trim());
                        cmd.Parameters.AddWithValue("@nphone", normPhone);
                        cmd.Parameters.AddWithValue("@addr", (customer.Address ?? string.Empty).Trim());
                        cmd.Parameters.AddWithValue("@gstin", string.IsNullOrWhiteSpace(customer.GSTIN) ? (object)DBNull.Value : customer.GSTIN.Trim().ToUpperInvariant());
                        cmd.Parameters.AddWithValue("@now", now);
                        customer.CustomerId = Convert.ToInt64(cmd.ExecuteScalar());
                    }
                }
                else
                {
                    using (var cmd = new SQLiteCommand(@"
                        UPDATE Customers
                        SET Name = @name, Phone = @phone, NormalizedPhone = @nphone, Address = @addr, GSTIN = @gstin
                        WHERE CustomerId = @id;", conn))
                    {
                        cmd.Parameters.AddWithValue("@id", customer.CustomerId);
                        cmd.Parameters.AddWithValue("@name", customer.Name.Trim());
                        cmd.Parameters.AddWithValue("@phone", (customer.Phone ?? string.Empty).Trim());
                        cmd.Parameters.AddWithValue("@nphone", normPhone);
                        cmd.Parameters.AddWithValue("@addr", (customer.Address ?? string.Empty).Trim());
                        cmd.Parameters.AddWithValue("@gstin", string.IsNullOrWhiteSpace(customer.GSTIN) ? (object)DBNull.Value : customer.GSTIN.Trim().ToUpperInvariant());
                        cmd.ExecuteNonQuery();
                    }
                }
            }
            return customer.CustomerId;
        }
    }
}
