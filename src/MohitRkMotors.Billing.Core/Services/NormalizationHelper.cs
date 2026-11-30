using System.Text;

namespace MohitRkMotors.Billing.Core.Services
{
    public static class NormalizationHelper
    {
        /// <summary>
        /// Strips non-alphanumeric characters and normalizes phone numbers for matching
        /// across spaces, hyphens, and +91/leading-zero variants.
        /// </summary>
        public static string NormalizePhone(string phone)
        {
            if (string.IsNullOrWhiteSpace(phone))
                return string.Empty;

            var sb = new StringBuilder(phone.Length);
            foreach (var ch in phone)
            {
                if (char.IsDigit(ch))
                    sb.Append(ch);
            }

            var digits = sb.ToString();
            if (digits.Length > 10 && digits.StartsWith("91"))
                digits = digits.Substring(digits.Length - 10);
            else if (digits.Length == 11 && digits.StartsWith("0"))
                digits = digits.Substring(1);

            return digits;
        }

        /// <summary>
        /// Normalizes vehicle registration numbers (e.g., "RJ-14 AB 1234" -> "RJ14AB1234")
        /// for space/hyphen-insensitive lookups.
        /// </summary>
        public static string NormalizeVehicleRegistration(string regNumber)
        {
            if (string.IsNullOrWhiteSpace(regNumber))
                return string.Empty;

            var sb = new StringBuilder(regNumber.Length);
            foreach (var ch in regNumber)
            {
                if (char.IsLetterOrDigit(ch))
                    sb.Append(char.ToUpperInvariant(ch));
            }
            return sb.ToString();
        }
    }
}
