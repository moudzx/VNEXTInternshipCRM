using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using VNEXTInternshipCRM.Plugins.Common.Exceptions;

namespace VNEXTInternshipCRM.Plugins.Common.Services
{
    /// <summary>Refuses outgoing emails addressed to a Contact marked Do Not Contact (CRM020).</summary>
    public static class DoNotContactService
    {
        private static readonly string[] RecipientColumns = { "to", "cc", "bcc" };

        public static bool HasRecipientChange(Entity email) => RecipientColumns.Any(email.Contains);

        public static void Validate(IOrganizationService systemReader, Entity email)
        {
            var contacts = new HashSet<Guid>();
            var addresses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string column in RecipientColumns)
            {
                var parties = email.GetAttributeValue<EntityCollection>(column);
                if (parties == null) continue;
                foreach (Entity party in parties.Entities)
                {
                    EntityReference who = party.GetAttributeValue<EntityReference>("partyid");
                    if (who != null && who.LogicalName == "contact") contacts.Add(who.Id);
                    // A typed address counts too, so the rule can't be avoided by not picking the Contact.
                    string address = party.GetAttributeValue<string>("addressused");
                    if (!string.IsNullOrWhiteSpace(address)) addresses.Add(address.Trim());
                }
            }
            if (contacts.Count == 0 && addresses.Count == 0) return;

            var query = new QueryExpression("contact") { ColumnSet = new ColumnSet("contactid"), TopCount = 1 };
            query.Criteria.AddCondition("vn_donotcontact", ConditionOperator.Equal, true);
            FilterExpression any = query.Criteria.AddFilter(LogicalOperator.Or);
            if (contacts.Count > 0)
                any.AddCondition("contactid", ConditionOperator.In, contacts.Cast<object>().ToArray());
            if (addresses.Count > 0)
                any.AddCondition("emailaddress1", ConditionOperator.In, addresses.Cast<object>().ToArray());

            if (systemReader.RetrieveMultiple(query).Entities.Count > 0)
                throw CrmPluginException.Create("CRM020", "A recipient is marked Do Not Contact. Remove that recipient; this email cannot be saved or sent to them.");
        }
    }
}
