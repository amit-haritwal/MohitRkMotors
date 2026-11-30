using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using MohitRkMotors.Billing.Core.Models;

namespace MohitRkMotors.Billing.Core.Data
{
    public class AuditRepository
    {
        private readonly AppPaths _paths;

        public AuditRepository(AppPaths paths)
        {
            _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        }

        public void Log(string action, string entityType, string entityId, string details, string user = "Operator")
        {
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                Log(conn, null, action, entityType, entityId, details, user);
            }
        }

        internal static void Log(SQLiteConnection conn, SQLiteTransaction tx, string action, string entityType, string entityId, string details, string user = "Operator")
        {
            using (var cmd = new SQLiteCommand(@"
                INSERT INTO AuditEvents (Timestamp, User, Action, EntityType, EntityId, Details)
                VALUES (@ts, @user, @action, @etype, @eid, @details);", conn, tx))
            {
                cmd.Parameters.AddWithValue("@ts", DateTime.UtcNow.ToString("o"));
                cmd.Parameters.AddWithValue("@user", string.IsNullOrWhiteSpace(user) ? "Operator" : user);
                cmd.Parameters.AddWithValue("@action", action ?? string.Empty);
                cmd.Parameters.AddWithValue("@etype", entityType ?? string.Empty);
                cmd.Parameters.AddWithValue("@eid", entityId ?? string.Empty);
                cmd.Parameters.AddWithValue("@details", details ?? string.Empty);
                cmd.ExecuteNonQuery();
            }
        }

        public List<AuditEvent> GetRecent(int limit = 100)
        {
            var list = new List<AuditEvent>();
            using (var conn = new SQLiteConnection(_paths.BuildConnectionString()))
            {
                conn.Open();
                using (var cmd = new SQLiteCommand(@"
                    SELECT EventId, Timestamp, User, Action, EntityType, EntityId, Details
                    FROM AuditEvents
                    ORDER BY EventId DESC
                    LIMIT @limit;", conn))
                {
                    cmd.Parameters.AddWithValue("@limit", limit);
                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            list.Add(new AuditEvent
                            {
                                EventId = r.GetInt64(0),
                                Timestamp = DateTime.Parse(r.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                                User = r.GetString(2),
                                Action = r.GetString(3),
                                EntityType = r.GetString(4),
                                EntityId = r.GetString(5),
                                Details = r.GetString(6)
                            });
                        }
                    }
                }
            }
            return list;
        }
    }
}
