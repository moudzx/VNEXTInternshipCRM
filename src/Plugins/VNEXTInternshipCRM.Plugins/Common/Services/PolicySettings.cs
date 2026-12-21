using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using VNEXTInternshipCRM.Plugins.Common.Constants;
using VNEXTInternshipCRM.Plugins.Common.Exceptions;

namespace VNEXTInternshipCRM.Plugins.Common.Services
{
    /// <summary>
    /// Policy values from the SRS environment variables (vn_ApprovalAmount, vn_ApprovalDiscount, vn_MaxDiscount,
    /// vn_StaleDays, vn_EscalationDays). A current value overrides the definition's default value.
    /// Missing or unreadable configuration fails safely with CRM009 instead of silently using another number:
    /// the SRS forbids changing policy values to make a test pass, so a misconfiguration must be visible.
    /// Numbers are parsed with the invariant culture, so the environment's culture never changes a comparison.
    /// </summary>
    public sealed class PolicySettings
    {
        /// <summary>Approval threshold, in the base currency (USD).</summary>
        public decimal ApprovalAmount { get; private set; }
        public decimal ApprovalDiscount { get; private set; }
        public decimal MaxDiscount { get; private set; }
        public int StaleDays { get; private set; }
        public int EscalationDays { get; private set; }

        public static PolicySettings Load(IOrganizationService reader)
        {
            if (reader == null) throw new ArgumentNullException(nameof(reader));

            var query = new QueryExpression("environmentvariabledefinition") { ColumnSet = new ColumnSet("schemaname", "defaultvalue") };
            query.Criteria.AddCondition("schemaname", ConditionOperator.In,
                EnvironmentVariables.ApprovalAmount, EnvironmentVariables.ApprovalDiscount, EnvironmentVariables.MaxDiscount,
                EnvironmentVariables.StaleDays, EnvironmentVariables.EscalationDays);
            LinkEntity values = query.AddLink("environmentvariablevalue",
                "environmentvariabledefinitionid", "environmentvariabledefinitionid", JoinOperator.LeftOuter);
            values.Columns = new ColumnSet("value");
            values.EntityAlias = "v";

            var raw = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Entity row in reader.RetrieveMultiple(query).Entities)
            {
                string value = (row.GetAttributeValue<AliasedValue>("v.value")?.Value as string)
                               ?? row.GetAttributeValue<string>("defaultvalue");
                raw[row.GetAttributeValue<string>("schemaname")] = value;
            }

            return new PolicySettings
            {
                ApprovalAmount = ReadDecimal(raw, EnvironmentVariables.ApprovalAmount, 0m),
                ApprovalDiscount = ReadDecimal(raw, EnvironmentVariables.ApprovalDiscount, 0m, 100m),
                MaxDiscount = ReadDecimal(raw, EnvironmentVariables.MaxDiscount, 0m, 100m),
                StaleDays = (int)ReadDecimal(raw, EnvironmentVariables.StaleDays, 1m, 3650m),
                EscalationDays = (int)ReadDecimal(raw, EnvironmentVariables.EscalationDays, 1m, 3650m)
            };
        }

        private static decimal ReadDecimal(IDictionary<string, string> raw, string name, decimal min, decimal max = decimal.MaxValue)
        {
            string text;
            decimal value;
            if (!raw.TryGetValue(name, out text) || string.IsNullOrWhiteSpace(text) ||
                !decimal.TryParse(text.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out value) ||
                value < min || value > max)
            {
                throw CrmPluginException.Create("CRM009",
                    "The policy setting " + name + " is missing or invalid. Contact your administrator.");
            }
            return value;
        }
    }
}
