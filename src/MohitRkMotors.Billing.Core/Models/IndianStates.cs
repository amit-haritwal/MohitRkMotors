using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MohitRkMotors.Billing.Core.Models
{
    public static class IndianStates
    {
        public static readonly IReadOnlyList<string> All = new[]
        {
            "01-Jammu & Kashmir",
            "02-Himachal Pradesh",
            "03-Punjab",
            "04-Chandigarh",
            "05-Uttarakhand",
            "06-Haryana",
            "07-Delhi",
            "08-Rajasthan",
            "09-Uttar Pradesh",
            "10-Bihar",
            "11-Sikkim",
            "12-Arunachal Pradesh",
            "13-Nagaland",
            "14-Manipur",
            "15-Mizoram",
            "16-Tripura",
            "17-Meghalaya",
            "18-Assam",
            "19-West Bengal",
            "20-Jharkhand",
            "21-Odisha",
            "22-Chhattisgarh",
            "23-Madhya Pradesh",
            "24-Gujarat",
            "26-Dadra & Nagar Haveli and Daman & Diu",
            "27-Maharashtra",
            "29-Karnataka",
            "30-Goa",
            "31-Lakshadweep",
            "32-Kerala",
            "33-Tamil Nadu",
            "34-Puducherry",
            "35-Andaman & Nicobar Islands",
            "36-Telangana",
            "37-Andhra Pradesh",
            "38-Ladakh"
        };

        private static readonly Regex GstinRegex = new Regex(@"^\d{2}[A-Z]{5}\d{4}[A-Z][A-Z0-9]Z[A-Z0-9]$", RegexOptions.Compiled);

        public static string ExtractStateCode(string stateCodeAndName)
        {
            if (string.IsNullOrWhiteSpace(stateCodeAndName)) return string.Empty;
            var trimmed = stateCodeAndName.Trim();
            if (trimmed.Length >= 2 && char.IsDigit(trimmed[0]) && char.IsDigit(trimmed[1]))
                return trimmed.Substring(0, 2);
            return string.Empty;
        }

        public static string FindByStateCode(string stateCode)
        {
            if (string.IsNullOrWhiteSpace(stateCode) || stateCode.Length < 2) return null;
            var prefix = stateCode.Substring(0, 2) + "-";
            return All.FirstOrDefault(s => s.StartsWith(prefix, StringComparison.Ordinal));
        }

        public static bool IsInterStateSupply(string businessState, string placeOfSupply)
        {
            var bizCode = ExtractStateCode(businessState);
            var posCode = ExtractStateCode(placeOfSupply);
            if (!string.IsNullOrEmpty(bizCode) && !string.IsNullOrEmpty(posCode))
                return !string.Equals(bizCode, posCode, StringComparison.Ordinal);

            if (string.IsNullOrWhiteSpace(businessState) || string.IsNullOrWhiteSpace(placeOfSupply))
                return false;

            return !string.Equals(businessState.Trim(), placeOfSupply.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsValidGstinFormat(string gstin)
        {
            if (string.IsNullOrWhiteSpace(gstin)) return false;
            return GstinRegex.IsMatch(gstin.Trim().ToUpperInvariant());
        }

        public static (string StateName, string StateCode) SplitStateNameAndCode(string stateCodeAndName)
        {
            if (string.IsNullOrWhiteSpace(stateCodeAndName))
                return ("Rajasthan", "08");

            var trimmed = stateCodeAndName.Trim();
            var dashIdx = trimmed.IndexOf('-');
            if (dashIdx > 0 && dashIdx < trimmed.Length - 1)
            {
                var code = trimmed.Substring(0, dashIdx).Trim();
                var name = trimmed.Substring(dashIdx + 1).Trim();
                return (name, code);
            }
            return (trimmed, ExtractStateCode(trimmed));
        }
    }
}
