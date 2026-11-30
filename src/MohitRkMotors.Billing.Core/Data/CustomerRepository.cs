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

        public List<Customer> Search(string query = null, CustomerTypeFilter typeFilter = CustomerTypeFilter.All)
        {
            var list = new List<Customer>();
            var trimmed = (query ?? string.Empty).Trim();
            var normPhone = NormalizationHelper.NormalizePhone(trimmed);

            string typeClause;
            switch (typeFilter)
            {
                case CustomerTypeFilter.NonGstOnly:
                    typeClause = "AND IsGstCustomer = 0";
                    break;
                case CustomerTypeFilter.GstOnly:
                    typeClause = "AND IsGstCustomer = 1";
                    break;
                default:
                    typeClause = string.Empty;
                    break;
            }

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var cmd = new SQLiteCommand($@"
                    SELECT CustomerId, Name, Phone, NormalizedPhone, Address, GSTIN, IsGstCustomer, CreatedAt
                    FROM Customers
                    WHERE (@empty = 1 OR Name LIKE @like OR Phone LIKE @like OR (@hasNorm = 1 AND NormalizedPhone LIKE @normLike))
                      {typeClause}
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
                                IsGstCustomer = r.GetInt32(6) == 1,
                                CreatedAt = DateTime.Parse(r.GetString(7), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
                            });
                        }
                    }
                }
            }
            return list;
        }

        /// <summary>
        /// Looks up past customer + vehicle profiles from saved bills and customer records
        /// for instant autocomplete in New Invoice (Name, Phone, or Vehicle Number).
        /// </summary>
        public List<CustomerVehicleProfile> LookupProfiles(string query, string fieldType, int limit = 10)
        {
            var list = new List<CustomerVehicleProfile>();
            var trimmed = (query ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(trimmed)) return list;

            var normPhone = NormalizationHelper.NormalizePhone(trimmed);
            var normVeh = NormalizationHelper.NormalizeVehicleRegistration(trimmed);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenNamePhone = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string invWhere;
            string custWhere;
            switch (fieldType)
            {
                case "Phone":
                    invWhere = "((@hasPhone = 1 AND NormalizedPhoneSnapshot LIKE @phoneLike) OR CustomerPhoneSnapshot LIKE @like)";
                    custWhere = "((@hasPhone = 1 AND NormalizedPhone LIKE @phoneLike) OR Phone LIKE @like)";
                    break;
                case "Vehicle":
                    invWhere = "((@hasVeh = 1 AND NormalizedVehicleSnapshot LIKE @vehLike) OR VehicleNumberSnapshot LIKE @like)";
                    custWhere = "1 = 0";
                    break;
                default: // Name
                    invWhere = "CustomerNameSnapshot LIKE @like";
                    custWhere = "Name LIKE @like";
                    break;
            }

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();

                // 1. Most recent bills first (preserves latest phone/vehicle/name combinations)
                using (var cmd = new SQLiteCommand($@"
                    SELECT CustomerId, CustomerNameSnapshot, CustomerPhoneSnapshot,
                           VehicleNumberSnapshot, VehicleNameSnapshot,
                           CustomerAddressSnapshot, CustomerGstinSnapshot
                    FROM Invoices
                    WHERE {invWhere}
                    ORDER BY InvoiceId DESC
                    LIMIT 60;", conn))
                {
                    cmd.Parameters.AddWithValue("@like", $"%{trimmed}%");
                    cmd.Parameters.AddWithValue("@hasPhone", string.IsNullOrEmpty(normPhone) ? 0 : 1);
                    cmd.Parameters.AddWithValue("@phoneLike", $"%{normPhone}%");
                    cmd.Parameters.AddWithValue("@hasVeh", string.IsNullOrEmpty(normVeh) ? 0 : 1);
                    cmd.Parameters.AddWithValue("@vehLike", $"%{normVeh}%");

                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read() && list.Count < limit)
                        {
                            var name = r.GetString(1);
                            var phone = r.GetString(2);
                            var vehNo = r.GetString(3);
                            var vehName = r.GetString(4);
                            var addr = r.GetString(5);
                            var gstin = r.GetString(6);

                            var normRowPhone = NormalizationHelper.NormalizePhone(phone);
                            var key = $"{name}|{normRowPhone}|{NormalizationHelper.NormalizeVehicleRegistration(vehNo)}";
                            if (!seen.Add(key)) continue;
                            seenNamePhone.Add($"{name}|{normRowPhone}");

                            list.Add(new CustomerVehicleProfile
                            {
                                CustomerId = r.IsDBNull(0) ? (long?)null : r.GetInt64(0),
                                Name = name,
                                Phone = phone,
                                VehicleNumber = vehNo,
                                VehicleName = vehName,
                                Address = addr,
                                GSTIN = gstin,
                                DisplayLabel = FormatProfileLabel(fieldType, name, phone, vehNo, vehName)
                            });
                        }
                    }
                }

                // 2. Fallback to Customers table for customers without bills yet
                if (list.Count < limit && custWhere != "1 = 0")
                {
                    using (var cmd = new SQLiteCommand($@"
                        SELECT CustomerId, Name, Phone, Address, IFNULL(GSTIN, '')
                        FROM Customers
                        WHERE {custWhere}
                        ORDER BY CustomerId DESC
                        LIMIT 20;", conn))
                    {
                        cmd.Parameters.AddWithValue("@like", $"%{trimmed}%");
                        cmd.Parameters.AddWithValue("@hasPhone", string.IsNullOrEmpty(normPhone) ? 0 : 1);
                        cmd.Parameters.AddWithValue("@phoneLike", $"%{normPhone}%");

                        using (var r = cmd.ExecuteReader())
                        {
                            while (r.Read() && list.Count < limit)
                            {
                                var name = r.GetString(1);
                                var phone = r.GetString(2);
                                var normRowPhone = NormalizationHelper.NormalizePhone(phone);
                                var namePhoneKey = $"{name}|{normRowPhone}";
                                if (!seenNamePhone.Add(namePhoneKey)) continue;
                                var key = $"{namePhoneKey}|";
                                if (!seen.Add(key)) continue;

                                list.Add(new CustomerVehicleProfile
                                {
                                    CustomerId = r.GetInt64(0),
                                    Name = name,
                                    Phone = phone,
                                    Address = r.GetString(3),
                                    GSTIN = r.GetString(4),
                                    DisplayLabel = FormatProfileLabel(fieldType, name, phone, string.Empty, string.Empty)
                                });
                            }
                        }
                    }
                }
            }

            return list;
        }

        private static string FormatProfileLabel(string fieldType, string name, string phone, string vehNo, string vehName)
        {
            var vehPart = string.IsNullOrWhiteSpace(vehNo)
                ? string.Empty
                : (string.IsNullOrWhiteSpace(vehName) ? vehNo : $"{vehNo} ({vehName})");
            var phonePart = string.IsNullOrWhiteSpace(phone) ? "No Phone" : phone;

            if (fieldType == "Vehicle")
                return $"{(string.IsNullOrWhiteSpace(vehPart) ? "-" : vehPart)}  |  {name}  |  {phonePart}";
            if (fieldType == "Phone")
                return $"{phonePart}  |  {name}{(string.IsNullOrWhiteSpace(vehPart) ? "" : "  |  " + vehPart)}";
            return $"{name}  |  {phonePart}{(string.IsNullOrWhiteSpace(vehPart) ? "" : "  |  " + vehPart)}";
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
            var cleanGstin = customer.IsGstCustomer && !string.IsNullOrWhiteSpace(customer.GSTIN)
                ? customer.GSTIN.Trim().ToUpperInvariant()
                : null;

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                if (customer.CustomerId == 0)
                {
                    using (var cmd = new SQLiteCommand(@"
                        INSERT INTO Customers (Name, Phone, NormalizedPhone, Address, GSTIN, IsGstCustomer, CreatedAt)
                        VALUES (@name, @phone, @nphone, @addr, @gstin, @isGst, @now);
                        SELECT last_insert_rowid();", conn))
                    {
                        cmd.Parameters.AddWithValue("@name", customer.Name.Trim());
                        cmd.Parameters.AddWithValue("@phone", (customer.Phone ?? string.Empty).Trim());
                        cmd.Parameters.AddWithValue("@nphone", normPhone);
                        cmd.Parameters.AddWithValue("@addr", (customer.Address ?? string.Empty).Trim());
                        cmd.Parameters.AddWithValue("@gstin", (object)cleanGstin ?? DBNull.Value);
                        cmd.Parameters.AddWithValue("@isGst", customer.IsGstCustomer ? 1 : 0);
                        cmd.Parameters.AddWithValue("@now", now);
                        customer.CustomerId = Convert.ToInt64(cmd.ExecuteScalar());
                    }
                }
                else
                {
                    using (var cmd = new SQLiteCommand(@"
                        UPDATE Customers
                        SET Name = @name, Phone = @phone, NormalizedPhone = @nphone, Address = @addr, GSTIN = @gstin, IsGstCustomer = @isGst
                        WHERE CustomerId = @id;", conn))
                    {
                        cmd.Parameters.AddWithValue("@id", customer.CustomerId);
                        cmd.Parameters.AddWithValue("@name", customer.Name.Trim());
                        cmd.Parameters.AddWithValue("@phone", (customer.Phone ?? string.Empty).Trim());
                        cmd.Parameters.AddWithValue("@nphone", normPhone);
                        cmd.Parameters.AddWithValue("@addr", (customer.Address ?? string.Empty).Trim());
                        cmd.Parameters.AddWithValue("@gstin", (object)cleanGstin ?? DBNull.Value);
                        cmd.Parameters.AddWithValue("@isGst", customer.IsGstCustomer ? 1 : 0);
                        cmd.ExecuteNonQuery();
                    }
                }
            }
            return customer.CustomerId;
        }
    }
}
