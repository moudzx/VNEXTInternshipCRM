using System;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using VNEXTInternshipCRM.Plugins.Common.Constants;
using VNEXTInternshipCRM.Plugins.Common.Context;
using VNEXTInternshipCRM.Plugins.Common.Exceptions;

namespace VNEXTInternshipCRM.Plugins.Common.Services
{
    /// <summary>
    /// Automatic Mark Contacted (extension of BR02): a completed Phone Call or a sent Email regarding
    /// a New Lead moves that Lead to Contacted. The Lead update runs as the acting user, so row
    /// security and the PL02 Lead rules apply exactly as they do for a manual change.
    /// </summary>
    public static class LeadContactService
    {
        /// <summary>
        /// Before the activity is completed: the Lead must be ready for Contacted (BR02), otherwise
        /// the completion is refused with a message that says what is missing.
        /// </summary>
        public static void RequireReady(PluginExecutionContext context, EntityReference regarding)
        {
            Entity lead = FindNewLead(context, regarding);
            if (lead == null) return;

            string missing = Missing(lead);
            if (missing != null)
                throw CrmPluginException.Create("CRM001", "Fill in " + missing + " on the Lead \"" +
                    lead.GetAttributeValue<string>("vn_name") + "\" first. Completing this activity marks the Lead as Contacted.");
        }

        /// <summary>After the activity is completed: moves the Lead to Contacted in the same transaction.</summary>
        public static void MarkContacted(PluginExecutionContext context, EntityReference regarding)
        {
            Entity lead = FindNewLead(context, regarding);
            if (lead == null) return;

            // Only possible when a queued email is delivered later: the Lead changed after it was sent.
            // The message has already left, so the delivery result is kept and the Lead stays New.
            if (Missing(lead) != null)
            {
                context.Tracing.Trace("Lead {0} stays New: {1} is missing.", lead.Id, Missing(lead));
                return;
            }

            var update = new Entity("vn_lead", lead.Id);
            update["statuscode"] = new OptionSetValue(LeadStatus.Contacted);
            context.Service.Update(update);
            context.Tracing.Trace("Lead {0} marked as Contacted.", lead.Id);
        }

        /// <summary>The regarding Lead when it is still New and the acting user may edit it; otherwise null.</summary>
        private static Entity FindNewLead(PluginExecutionContext context, EntityReference regarding)
        {
            if (regarding == null || regarding.LogicalName != "vn_lead") return null;

            Entity lead = context.SystemReader.Retrieve("vn_lead", regarding.Id,
                new ColumnSet("vn_name", "statecode", "statuscode", "vn_nextstep", "vn_nextfollowupdate"));
            if (lead.GetAttributeValue<OptionSetValue>("statecode")?.Value != LeadStatus.StateActive ||
                lead.GetAttributeValue<OptionSetValue>("statuscode")?.Value != LeadStatus.New)
                return null;

            // Someone who may not edit the Lead can still complete their own activity; the Lead stays New.
            var access = (RetrievePrincipalAccessResponse)context.SystemReader.Execute(new RetrievePrincipalAccessRequest
            {
                Principal = new EntityReference("systemuser", context.InitiatingUserId),
                Target = regarding
            });
            if ((access.AccessRights & AccessRights.WriteAccess) == 0)
            {
                context.Tracing.Trace("Lead {0} stays New: the acting user cannot edit it.", regarding.Id);
                return null;
            }
            return lead;
        }

        private static string Missing(Entity lead)
        {
            if (string.IsNullOrWhiteSpace(lead.GetAttributeValue<string>("vn_nextstep"))) return "Next Step";
            if (lead.GetAttributeValue<DateTime?>("vn_nextfollowupdate") == null) return "Next Follow-up Date";
            return null;
        }
    }
}
