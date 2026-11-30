using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using MohitRkMotors.Billing.Core.Models;
using MohitRkMotors.Billing.Core.Services;

namespace MohitRkMotors.Billing.Core.Data
{
    public class UserRepository
    {
        private readonly AppPaths _paths;

        public UserRepository(AppPaths paths)
        {
            _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        }

        public void EnsureDefaultOwnerExists()
        {
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var countCmd = new SQLiteCommand("SELECT COUNT(1) FROM Users;", conn))
                {
                    if (Convert.ToInt32(countCmd.ExecuteScalar()) > 0) return;
                }

                var owner = AppUser.DefaultOwner();
                owner.PinHash = SecurityHelper.HashSecret("1234");
                Save(owner);
            }
        }

        public List<AppUser> GetAll(bool includeInactive = false)
        {
            var list = new List<AppUser>();
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var cmd = new SQLiteCommand(@"
                    SELECT UserId, Username, DisplayName, Role, PinHash,
                           CanEditPrices, CanGiveDiscounts, CanCancelInvoices, CanManageSettings, CanRestoreBackup,
                           IsActive, CreatedAt
                    FROM Users
                    WHERE (@inc = 1 OR IsActive = 1)
                    ORDER BY Role DESC, DisplayName ASC;", conn))
                {
                    cmd.Parameters.AddWithValue("@inc", includeInactive ? 1 : 0);
                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            list.Add(MapUser(r));
                        }
                    }
                }
            }
            return list;
        }

        public AppUser Authenticate(string username, string pin)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(pin)) return null;

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var cmd = new SQLiteCommand(@"
                    SELECT UserId, Username, DisplayName, Role, PinHash,
                           CanEditPrices, CanGiveDiscounts, CanCancelInvoices, CanManageSettings, CanRestoreBackup,
                           IsActive, CreatedAt
                    FROM Users
                    WHERE Username = @uname COLLATE NOCASE AND IsActive = 1 LIMIT 1;", conn))
                {
                    cmd.Parameters.AddWithValue("@uname", username.Trim());
                    using (var r = cmd.ExecuteReader())
                    {
                        if (!r.Read()) return null;
                        var user = MapUser(r);
                        return SecurityHelper.VerifySecret(pin, user.PinHash) ? user : null;
                    }
                }
            }
        }

        public long Save(AppUser user)
        {
            if (user == null) throw new ArgumentNullException(nameof(user));
            if (string.IsNullOrWhiteSpace(user.Username)) throw new ArgumentException("Username is required.");
            if (string.IsNullOrWhiteSpace(user.DisplayName)) user.DisplayName = user.Username.Trim();

            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                if (user.UserId == 0)
                {
                    using (var cmd = new SQLiteCommand(@"
                        INSERT INTO Users (Username, DisplayName, Role, PinHash, CanEditPrices, CanGiveDiscounts, CanCancelInvoices, CanManageSettings, CanRestoreBackup, IsActive, CreatedAt)
                        VALUES (@u, @d, @r, @p, @ep, @gd, @ci, @ms, @rb, @act, @now);
                        SELECT last_insert_rowid();", conn))
                    {
                        Bind(cmd, user);
                        cmd.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o"));
                        user.UserId = Convert.ToInt64(cmd.ExecuteScalar());
                    }
                }
                else
                {
                    using (var cmd = new SQLiteCommand(@"
                        UPDATE Users
                        SET Username = @u, DisplayName = @d, Role = @r, PinHash = @p,
                            CanEditPrices = @ep, CanGiveDiscounts = @gd, CanCancelInvoices = @ci,
                            CanManageSettings = @ms, CanRestoreBackup = @rb, IsActive = @act
                        WHERE UserId = @id;", conn))
                    {
                        cmd.Parameters.AddWithValue("@id", user.UserId);
                        Bind(cmd, user);
                        cmd.ExecuteNonQuery();
                    }
                }
            }
            return user.UserId;
        }

        private static void Bind(SQLiteCommand cmd, AppUser user)
        {
            cmd.Parameters.AddWithValue("@u", user.Username.Trim());
            cmd.Parameters.AddWithValue("@d", user.DisplayName.Trim());
            cmd.Parameters.AddWithValue("@r", (int)user.Role);
            cmd.Parameters.AddWithValue("@p", user.PinHash ?? string.Empty);
            cmd.Parameters.AddWithValue("@ep", user.CanEditPrices ? 1 : 0);
            cmd.Parameters.AddWithValue("@gd", user.CanGiveDiscounts ? 1 : 0);
            cmd.Parameters.AddWithValue("@ci", user.CanCancelInvoices ? 1 : 0);
            cmd.Parameters.AddWithValue("@ms", user.CanManageSettings ? 1 : 0);
            cmd.Parameters.AddWithValue("@rb", user.CanRestoreBackup ? 1 : 0);
            cmd.Parameters.AddWithValue("@act", user.IsActive ? 1 : 0);
        }

        private static AppUser MapUser(SQLiteDataReader r)
        {
            return new AppUser
            {
                UserId = r.GetInt64(0),
                Username = r.GetString(1),
                DisplayName = r.GetString(2),
                Role = (UserRole)r.GetInt32(3),
                PinHash = r.GetString(4),
                CanEditPrices = r.GetInt32(5) == 1,
                CanGiveDiscounts = r.GetInt32(6) == 1,
                CanCancelInvoices = r.GetInt32(7) == 1,
                CanManageSettings = r.GetInt32(8) == 1,
                CanRestoreBackup = r.GetInt32(9) == 1,
                IsActive = r.GetInt32(10) == 1,
                CreatedAt = DateTime.Parse(r.GetString(11), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
            };
        }
    }
}
