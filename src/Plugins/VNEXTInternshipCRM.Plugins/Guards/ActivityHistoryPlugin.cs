using System;
using System.Collections.Generic;
using Microsoft.Xrm.Sdk;
using VNEXTInternshipCRM.Plugins.Common.Constants;
using VNEXTInternshipCRM.Plugins.Common.Context;
using VNEXTInternshipCRM.Plugins.Common.Exceptions;
using VNEXTInternshipCRM.Plugins.Common.Services;
using VNEXTInternshipCRM.Plugins.Infrastructure;

namespace VNEXTInternshipCRM.Plugins.Guards
{
    /// <summary>
    /// PL03 native activity history — Task, PhoneCall and Email (BR26, BR27, DM12).
    /// Validates Regarding targets, dates and parties; protects completed/cancelled history and the
    /// generated Task automation key; refuses emails to Do Not Contact Contacts (CRM020).
    /// A completed PhoneCall or sent Email also marks its New Lead as Contacted (LeadContactService):
    /// PreOperation checks that the Lead is ready, PostOperation moves it.
    /// </summary>
    public sealed class ActivityHistoryPlugin : CrmPluginBase
    {
        private static readonly HashSet<string> AllowedRegarding =
            new HashSet<string> { "vn_lead", "vn_opportunity", "account", "contact" };

        // What a user wrote. Other columns of a sent email are delivery details kept by the platform.
        private static readonly string[] EmailContent =
            { "subject", "description", "from", "to", "cc", "bcc", "regardingobjectid" };

        public ActivityHistoryPlugin(string unsecureConfiguration, string secureConfiguration)
            : base(typeof(ActivityHistoryPlugin)) { }

        protected override void Execute(PluginExecutionContext context)
        {
            var request = new GuardRequest(context.Context);
            if (request.Table != "task" && request.Table != "phonecall" && request.Table != "email") return;

            if (request.Message == "Send")
            {
                ValidateSend(context);
                return;
            }

            if (context.Context.Stage == 40)
            {
                if (IsContactMade(request))
                {
                    Entity done = request.LoadCurrent(context.SystemReader, ColumnsFor(request.Table));
                    if (!IsIncomingEmail(done))
                        LeadContactService.MarkContacted(context, done.GetAttributeValue<EntityReference>("regardingobjectid"));
                }
                return;
            }

            Entity current = request.LoadCurrent(context.SystemReader, ColumnsFor(request.Table));

            // Completed (1) or Cancelled (2) work is frozen history: no edit, reopen or delete.
            if (current != null && GuardRequest.State(current) != 0 && !IsEmailDelivery(request, current))
                throw CrmPluginException.Create("CRM015", "Completed or cancelled activities are kept as history and cannot be changed, reopened or deleted.");

            if (request.IsSetState && GuardRequest.State(current) == 0 && IsBeingCompleted(request))
                ValidateCompletion(context, current);

            if (request.IsDelete || request.IsAssign || request.IsSetState) return;

            if (request.Has("regardingobjectid"))
            {
                EntityReference regarding = request.Changes.GetAttributeValue<EntityReference>("regardingobjectid");
                if (regarding != null && !AllowedRegarding.Contains(regarding.LogicalName))
                    throw CrmPluginException.Create("CRM016", "Regarding must be a Lead, Opportunity, Account or Contact.");
            }

            Entity merged = GuardRequest.Merge(current, request.Changes);
            if (request.Table == "email" && !IsIncomingEmail(merged) && !HasRecipient(merged) &&
                (request.IsCreate || request.Has("regardingobjectid")))
                LeadPartyService.Fill(context.SystemReader, request.Changes, "to",
                    merged.GetAttributeValue<EntityReference>("regardingobjectid"), "vn_email");
            if (request.Table == "email" && !IsIncomingEmail(merged) && DoNotContactService.HasRecipientChange(request.Changes))
                DoNotContactService.Validate(context.SystemReader, request.Changes);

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
                foreach (string side in new[] { "from", "to" })
                    if (!HasParty(request.Changes, side))
                        LeadPartyService.Fill(context.SystemReader, request.Changes, side,
                            request.Changes.GetAttributeValue<EntityReference>("regardingobjectid"), "vn_phone",
                            request.Changes.GetAttributeValue<string>("phonenumber"));
                if (!HasParty(request.Changes, "from") || !HasParty(request.Changes, "to"))
                    throw CrmPluginException.Create("CRM016", "A Phone Call needs both a Call From and a Call To participant. For a call about a Lead, enter a Phone Number on the call or on the Lead.");
            }
        }

        private static string[] ColumnsFor(string table)
        {
            switch (table)
            {
                case "task":
                    return new[] { "statecode", "scheduledstart", "scheduledend", "vn_automationkey" };
                case "email":
                    return new[] { "statecode", "statuscode", "scheduledstart", "scheduledend", "regardingobjectid", "directioncode", "to", "cc", "bcc" };
                default:
                    return new[] { "statecode", "scheduledstart", "scheduledend", "regardingobjectid" };
            }
        }

        // ------------------------------------------------------------------ completion (BR02 extension)
        private static void ValidateSend(PluginExecutionContext context)
        {
            if (!context.Context.InputParameters.Contains("EmailId")) return;
            var id = (Guid)context.Context.InputParameters["EmailId"];
            ValidateCompletion(context, context.SystemReader.Retrieve("email", id,
                new Microsoft.Xrm.Sdk.Query.ColumnSet(ColumnsFor("email"))));
        }

        private static void ValidateCompletion(PluginExecutionContext context, Entity activity)
        {
            if (activity.LogicalName == "email")
            {
                if (IsIncomingEmail(activity)) return;
                if (!HasRecipient(activity))
                    throw CrmPluginException.Create("CRM016", "An Email needs at least one recipient.");
                DoNotContactService.Validate(context.SystemReader, activity);
            }
            LeadContactService.RequireReady(context, activity.GetAttributeValue<EntityReference>("regardingobjectid"));
        }

        /// <summary>A Phone Call or Email is being completed, or an Email is being queued for sending.</summary>
        private static bool IsBeingCompleted(GuardRequest request) =>
            request.Table != "task" && request.NewOption("statecode") == ActivityStatus.StateCompleted &&
            !(request.Table == "email" && request.NewOption("statuscode") == ActivityStatus.EmailReceived);

        /// <summary>The contact really happened: a completed call or an email that has left, not one still queued.</summary>
        private static bool IsContactMade(GuardRequest request) =>
            request.IsSetState && IsBeingCompleted(request) &&
            !(request.Table == "email" && IsQueued(request.NewOption("statuscode")));

        private static bool IsIncomingEmail(Entity activity) =>
            activity.LogicalName == "email" && activity.Contains("directioncode") &&
            !activity.GetAttributeValue<bool>("directioncode");

        private static bool IsQueued(int? status) =>
            status == ActivityStatus.EmailPendingSend || status == ActivityStatus.EmailSending;

        /// <summary>Changes the platform makes itself: moving a queued email on, or noting delivery details.</summary>
        private static bool IsEmailDelivery(GuardRequest request, Entity current)
        {
            if (request.Table != "email" || request.IsDelete) return false;
            if (IsQueued(current.GetAttributeValue<OptionSetValue>("statuscode")?.Value)) return true;
            return request.IsUpdate && !Array.Exists(EmailContent, request.Has);
        }

        private static bool HasRecipient(Entity email) =>
            HasParty(email, "to") || HasParty(email, "cc") || HasParty(email, "bcc");

        private static bool HasParty(Entity entity, string attribute)
        {
            var parties = entity.GetAttributeValue<EntityCollection>(attribute);
            return parties != null && parties.Entities.Count > 0;
        }
    }
}
