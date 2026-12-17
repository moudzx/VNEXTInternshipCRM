using System;
using System.Collections.Generic;
using Microsoft.Xrm.Sdk;
using VNEXTInternshipCRM.Plugins.Common.Context;
using VNEXTInternshipCRM.Plugins.Common.Exceptions;
using VNEXTInternshipCRM.Plugins.Infrastructure;

namespace VNEXTInternshipCRM.Plugins.Guards
{
    /// <summary>
    /// PL03 native activity history — Task and PhoneCall (BR26, BR27, DM12).
    /// Validates Regarding targets, dates and PhoneCall parties; protects completed/cancelled
    /// history and the generated Task automation key.
    /// </summary>
    public sealed class ActivityHistoryPlugin : CrmPluginBase
    {
        private static readonly HashSet<string> AllowedRegarding =
            new HashSet<string> { "vn_lead", "vn_opportunity", "account", "contact" };

        public ActivityHistoryPlugin(string unsecureConfiguration, string secureConfiguration)
            : base(typeof(ActivityHistoryPlugin)) { }

        protected override void Execute(PluginExecutionContext context)
        {
            var request = new GuardRequest(context.Context);
            if (request.Table != "task" && request.Table != "phonecall") return;

            Entity current = request.LoadCurrent(context.SystemReader,
                "statecode", "scheduledstart", "scheduledend", request.Table == "task" ? "vn_automationkey" : "subject");

            // Completed (1) or Cancelled (2) work is frozen history: no edit, reopen or delete.
            if (current != null && GuardRequest.State(current) != 0)
                throw CrmPluginException.Create("CRM015", "Completed or cancelled activities are kept as history and cannot be changed, reopened or deleted.");

            if (request.IsDelete || request.IsAssign || request.IsSetState) return;

            if (request.Has("regardingobjectid"))
            {
                EntityReference regarding = request.Changes.GetAttributeValue<EntityReference>("regardingobjectid");
                if (regarding != null && !AllowedRegarding.Contains(regarding.LogicalName))
                    throw CrmPluginException.Create("CRM016", "Regarding must be a Lead, Opportunity, Account or Contact.");
            }

            Entity merged = GuardRequest.Merge(current, request.Changes);
            DateTime? start = merged.GetAttributeValue<DateTime?>("scheduledstart");
            DateTime? end = merged.GetAttributeValue<DateTime?>("scheduledend");
            if (start.HasValue && end.HasValue && start.Value > end.Value)
                throw CrmPluginException.Create("CRM016", "Start date must be on or before the due date.");

            if (request.Table == "task" && request.IsUpdate && request.Has("vn_automationkey"))
            {
                string before = current?.GetAttributeValue<string>("vn_automationkey");
                string after = request.Changes.GetAttributeValue<string>("vn_automationkey");
                if (!string.IsNullOrEmpty(before) && !string.Equals(before, after, StringComparison.Ordinal))
                    throw CrmPluginException.Create("CRM015", "The automation key of a generated Task cannot be changed.");
            }

            if (request.Table == "phonecall" && request.IsCreate)
            {
                if (!end.HasValue)
                    throw CrmPluginException.Create("CRM016", "A Phone Call needs a due date (Scheduled End).");
                if (!HasParty(request.Changes, "from") || !HasParty(request.Changes, "to"))
                    throw CrmPluginException.Create("CRM016", "A Phone Call needs both a Call From and a Call To participant.");
            }
        }

        private static bool HasParty(Entity entity, string attribute)
        {
            var parties = entity.GetAttributeValue<EntityCollection>(attribute);
            return parties != null && parties.Entities.Count > 0;
        }
    }
}
