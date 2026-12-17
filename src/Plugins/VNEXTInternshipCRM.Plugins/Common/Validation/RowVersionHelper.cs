namespace VNEXTInternshipCRM.Plugins.Common.Validation
{
    public static class RowVersionHelper
    {
        /// <summary>
        /// Normalizes an SDK RowVersion or Web API ETag (W/"123") to the plain string "123".
        /// The value is compared as a string and never parsed as a business revision.
        /// </summary>
        public static string Normalize(string value)
        {
            if (value == null) return null;
            value = value.Trim();
            if (value.StartsWith("W/\"") && value.EndsWith("\"") && value.Length >= 4)
                return value.Substring(3, value.Length - 4);
            if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"')
                return value.Substring(1, value.Length - 2);
            return value;
        }
    }
}
