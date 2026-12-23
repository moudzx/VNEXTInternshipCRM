using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace VNEXTInternshipCRM.Plugins.Common.Services
{
    /// <summary>
    /// A custom Lead can't be chosen as an activity participant, and a New Lead has no Contact yet.
    /// When a Phone Call or Email about a Lead has no other participant, the Lead's own phone number
    /// or email address is filled in as an unresolved participant.
    /// </summary>
    public static class LeadPartyService
    {
        /// <summary>Fills an empty party column with the Lead's address. Does nothing if there is none.</summary>
        public static void Fill(IOrganizationService systemReader, Entity target, string partyColumn,
            EntityReference regarding, string leadColumn, string typedAddress = null)
        {
            if (regarding == null || regarding.LogicalName != "vn_lead") return;

            string address = typedAddress;
            if (string.IsNullOrWhiteSpace(address))
                address = systemReader.Retrieve("vn_lead", regarding.Id, new ColumnSet(leadColumn))
                    .GetAttributeValue<string>(leadColumn);
            if (string.IsNullOrWhiteSpace(address)) return;

            var party = new Entity("activityparty");
            party["addressused"] = address.Trim();
            target[partyColumn] = new EntityCollection(new[] { party }) { EntityName = "activityparty" };
        }
    }
}
