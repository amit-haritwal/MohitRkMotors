using System;
using System.Linq;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace MohitRkMotors.Billing.Core.Services
{
    /// <summary>
    /// Computes a deterministic machine fingerprint and binds the local database
    /// to a single Windows device to prevent unauthorized copying across devices.
    /// </summary>
    public static class DeviceLockService
    {
        private const string LicenseSalt = "RKM-DEVICE-LOCK-V1";

        public static string GetCurrentDeviceFingerprint()
        {
            var machineGuid = TryGetWindowsMachineGuid();
            var machineName = Environment.MachineName ?? string.Empty;
            var mac = TryGetPrimaryMacAddress();

            var raw = !string.IsNullOrWhiteSpace(machineGuid)
                ? $"WIN:{machineGuid}|{machineName}"
                : $"GEN:{machineName}|{Environment.UserDomainName}|{Environment.ProcessorCount}|{mac}";

            return ComputeSha256Hex(raw);
        }

        public static string FormatDeviceCode(string fingerprint)
        {
            if (string.IsNullOrWhiteSpace(fingerprint))
                return "UNKNOWN";

            var clean = fingerprint.Trim().ToUpperInvariant();
            if (clean.Length < 12) return clean;
            return $"{clean.Substring(0, 4)}-{clean.Substring(4, 4)}-{clean.Substring(8, 4)}";
        }

        public static string HashDeviceFingerprint(string fingerprint)
        {
            if (string.IsNullOrWhiteSpace(fingerprint))
                throw new ArgumentException("Device fingerprint cannot be empty.", nameof(fingerprint));

            return ComputeSha256Hex($"{LicenseSalt}:{fingerprint.Trim().ToUpperInvariant()}");
        }

        public static bool VerifyDevice(string storedDeviceHash, string currentFingerprint)
        {
            if (string.IsNullOrWhiteSpace(storedDeviceHash) || string.IsNullOrWhiteSpace(currentFingerprint))
                return false;

            var expected = HashDeviceFingerprint(currentFingerprint);
            return FixedTimeEquals(storedDeviceHash.Trim(), expected);
        }

        private static string TryGetWindowsMachineGuid()
        {
            try
            {
                using (var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var cryptoKey = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography"))
                {
                    var val = cryptoKey?.GetValue("MachineGuid")?.ToString();
                    if (!string.IsNullOrWhiteSpace(val))
                        return val.Trim();
                }
            }
            catch
            {
                // Non-Windows or restricted registry access falls back to generic hardware identifiers
            }

            return string.Empty;
        }

        private static string TryGetPrimaryMacAddress()
        {
            try
            {
                var nic = NetworkInterface.GetAllNetworkInterfaces()
                    .FirstOrDefault(n =>
                        n.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                        n.NetworkInterfaceType != NetworkInterfaceType.Tunnel &&
                        !string.IsNullOrWhiteSpace(n.GetPhysicalAddress()?.ToString()));

                return nic?.GetPhysicalAddress()?.ToString() ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string ComputeSha256Hex(string input)
        {
            using (var sha = SHA256.Create())
            {
                var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(input));
                var sb = new StringBuilder(bytes.Length * 2);
                foreach (var b in bytes)
                    sb.Append(b.ToString("X2"));
                return sb.ToString();
            }
        }

        private static bool FixedTimeEquals(string a, string b)
        {
            if (a.Length != b.Length) return false;
            var diff = 0;
            for (var i = 0; i < a.Length; i++)
                diff |= a[i] ^ b[i];
            return diff == 0;
        }
    }
}
