using System;
using System.Text;

namespace MohitRkMotors.Billing.Core.Services
{
    public static class NumberToWordsConverter
    {
        private static readonly string[] Ones =
        {
            "", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine",
            "Ten", "Eleven", "Twelve", "Thirteen", "Fourteen", "Fifteen", "Sixteen",
            "Seventeen", "Eighteen", "Nineteen"
        };

        private static readonly string[] Tens =
        {
            "", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety"
        };

        public static string ToIndianCurrencyWords(decimal amount)
        {
            var rounded = Math.Round(Math.Abs(amount), 2, MidpointRounding.AwayFromZero);
            var rupees = (long)Math.Floor(rounded);
            var paise = (int)((rounded - rupees) * 100m);

            var sb = new StringBuilder();
            sb.Append(rupees == 0 ? "Zero" : ConvertWholeNumber(rupees));
            sb.Append(" Rupees");

            if (paise > 0)
            {
                sb.Append(" and ");
                sb.Append(ConvertWholeNumber(paise));
                sb.Append(" Paise");
            }

            sb.Append(" Only");
            return sb.ToString();
        }

        private static string ConvertWholeNumber(long number)
        {
            if (number == 0) return string.Empty;

            var sb = new StringBuilder();

            if (number >= 10000000)
            {
                sb.Append(ConvertWholeNumber(number / 10000000)).Append(" Crore ");
                number %= 10000000;
            }
            if (number >= 100000)
            {
                sb.Append(ConvertWholeNumber(number / 100000)).Append(" Lakh ");
                number %= 100000;
            }
            if (number >= 1000)
            {
                sb.Append(ConvertWholeNumber(number / 1000)).Append(" Thousand ");
                number %= 1000;
            }
            if (number >= 100)
            {
                sb.Append(ConvertWholeNumber(number / 100)).Append(" Hundred ");
                number %= 100;
            }
            if (number > 0)
            {
                if (number < 20)
                {
                    sb.Append(Ones[number]);
                }
                else
                {
                    sb.Append(Tens[number / 10]);
                    if (number % 10 > 0)
                        sb.Append(" ").Append(Ones[number % 10]);
                }
            }

            return sb.ToString().Trim();
        }
    }
}
