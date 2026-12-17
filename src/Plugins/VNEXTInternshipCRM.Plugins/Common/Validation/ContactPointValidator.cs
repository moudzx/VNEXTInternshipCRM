using System;
using System.Linq;
using System.Net.Mail;
using System.Text.RegularExpressions;

namespace VNEXTInternshipCRM.Plugins.Common.Validation
{
    /// <summary>Format checks for supplied email and phone values (BR01, BR09).</summary>
    public static class ContactPointValidator
    {
        private static readonly Regex PhonePattern =
            new Regex(@"^\+?[0-9 ()\-.]{5,50}$", RegexOptions.Compiled);

        public static bool IsValidEmail(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            string trimmed = value.Trim();
            if (trimmed.Length > 254) return false;
            try
            {
                var address = new MailAddress(trimmed);
                return string.Equals(address.Address, trimmed, StringComparison.OrdinalIgnoreCase)
                       && trimmed.IndexOf('@') > 0
                       && trimmed.Substring(trimmed.IndexOf('@')).Contains(".");
            }
            catch (FormatException)
            {
                return false;
            }
        }

        public static bool IsValidPhone(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            string trimmed = value.Trim();
            return PhonePattern.IsMatch(trimmed) && trimmed.Count(char.IsDigit) >= 5;
        }
    }
}
