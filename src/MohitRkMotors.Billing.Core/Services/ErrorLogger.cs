using System;
using System.IO;
using System.Text;
using MohitRkMotors.Billing.Core.Data;

namespace MohitRkMotors.Billing.Core.Services
{
    public class ErrorLogger
    {
        private readonly AppPaths _paths;
        private readonly object _sync = new object();

        public ErrorLogger(AppPaths paths)
        {
            _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        }

        public void LogError(string context, Exception ex)
        {
            try
            {
                Directory.CreateDirectory(_paths.LogDirectory);
                var logFile = Path.Combine(_paths.LogDirectory, $"app-{DateTime.Now:yyyy-MM-dd}.log");
                var sb = new StringBuilder();
                sb.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] ERROR in {context}: {ex?.GetType().Name}: {ex?.Message}");
                if (ex?.InnerException != null)
                    sb.AppendLine($"  Inner: {ex.InnerException.GetType().Name}: {ex.InnerException.Message}");
                if (!string.IsNullOrEmpty(ex?.StackTrace))
                    sb.AppendLine(ex.StackTrace);

                lock (_sync)
                {
                    File.AppendAllText(logFile, sb.ToString());
                }
            }
            catch
            {
                // Logging must never crash the desktop app
            }
        }

        public void LogInfo(string context, string message)
        {
            try
            {
                Directory.CreateDirectory(_paths.LogDirectory);
                var logFile = Path.Combine(_paths.LogDirectory, $"app-{DateTime.Now:yyyy-MM-dd}.log");
                var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] INFO ({context}): {message}{Environment.NewLine}";
                lock (_sync)
                {
                    File.AppendAllText(logFile, line);
                }
            }
            catch
            {
                // Ignore logging errors
            }
        }
    }
}
