using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using VNEXTInternshipCRM.Plugins.Common.Constants;
using VNEXTInternshipCRM.Plugins.Common.Context;
using VNEXTInternshipCRM.Plugins.Common.Exceptions;
using VNEXTInternshipCRM.Plugins.Common.Services;
using VNEXTInternshipCRM.Plugins.Common.Validation;
using VNEXTInternshipCRM.Plugins.Infrastructure;

namespace VNEXTInternshipCRM.Plugins.Guards
{
    /// <summary>
    /// PL02 SalesGuard — synchronous PreOperation guard on every supported write path of
    /// vn_lead, vn_opportunity, vn_opportunityline, vn_approvalrequest and the generated
    /// Opportunity BPF instance (vn_opportunitysalesprocess).
    ///
    /// Ordinary users may only make the ordinary edits listed here; every protected change must
    /// come from a recognized Custom API root (see ProtectedOperationScope). Lead capture,
    /// Mark Contacted and Disqualify (BR01, BR02, BR07) are validated here because they are
    /// ordinary saves rather than Custom APIs.
    /// </summary>
    public sealed class SalesGuardPlugin : CrmPluginBase
    {
        private static readonly string[] LeadProtected =
            { "vn_account", "vn_contact", "vn_opportunity", "vn_qualifiedon", "vn_disqualifiedon" };

        private static readonly HashSet<string> OpportunityOrdinaryFields = new HashSet<string>
        {
            "vn_decisionmaker", "vn_need", "vn_nextstep", "vn_proposalsummary", "vn_nextfollowupdate",
            "vn_expectedclosedate", "vn_budget", "vn_buyingtargetdate",
            // platform-maintained columns that can accompany an ordinary save
            "vn_opportunityid", "modifiedon", "modifiedby", "modifiedonbehalfby", "processid", "stageid", "traversedpath"
        };

        private static readonly string[] OpportunityProgressFields =
            { "vn_decisionmaker", "vn_need", "vn_nextstep", "vn_proposalsummary", "vn_expectedclosedate" };

        public SalesGuardPlugin(string unsecureConfiguration, string secureConfiguration)
            : base(typeof(SalesGuardPlugin)) { }

        protected override void Execute(PluginExecutionContext context)
        {
            var request = new GuardRequest(context.Context);
            switch (request.Table)
            {
                case "vn_lead": GuardLead(context, request); break;
                case "vn_opportunity": GuardOpportunity(context, request); break;
                case "vn_opportunityline": GuardLine(context, request); break;
                case "vn_approvalrequest": GuardApproval(context, request); break;
                case "vn_opportunitysalesprocess": GuardBpf(context, request); break;
            }
        }

        // ------------------------------------------------------------------ Lead (BR01, BR02, BR07)
        private static void GuardLead(PluginExecutionContext context, GuardRequest request)
        {
            if (request.IsDelete)
                throw CrmPluginException.Create("CRM017", "Leads are kept for history and cannot be deleted.");
            if (request.IsAssign)
                return;

            if (!request.IsCreate && ProtectedOperationScope.IsWithin(context.Context, request.Id, ApiNames.QualifyLead))
                return; // EXT10 nested write

            // Status change to Disqualified (Disqualify button, Deactivate, API): PostOperation makes
            // sure the server UTC time is stamped. An Update that includes statecode also runs
            // SetState as a child; the Update's PreOperation may already have stamped the time.
            if (context.Context.Stage == 40)
            {
                if (request.IsSetState && request.NewOption("statuscode") == LeadStatus.Disqualified)
                {
                    Entity saved = context.SystemReader.Retrieve("vn_lead", request.Id, new ColumnSet("vn_disqualifiedon"));
                    if (saved.GetAttributeValue<DateTime?>("vn_disqualifiedon") == null)
                    {
                        var stamp = new Entity("vn_lead", request.Id);
                        stamp["vn_disqualifiedon"] = DateTime.UtcNow;
                        context.Service.Update(stamp);
                    }
                }
                return;
            }
            if (request.IsUpdate && request.Has("vn_disqualifiedon") &&
                request.Changes.Attributes.Keys.All(k => k == "vn_disqualifiedon" || k == "vn_leadid" || IsPlatformColumn(k)) &&
                ProtectedOperationScope.IsWithin(context.Context, request.Id, "SetState", "SetStateDynamicEntity"))
                return; // the PostOperation stamp above

            context.Tracing.Trace("Lead {0} changes: {1}", request.Message, string.Join(",", request.Changes.Attributes.Keys));
            Entity current = request.LoadCurrent(context.SystemReader,
                "statecode", "statuscode", "vn_lastname", "vn_email", "vn_phone", "vn_nextfollowupdate",
                "vn_nextstep", "vn_budget", "vn_disqualificationreason", "vn_disqualificationcomments", "vn_duplicateof");

            if (current != null && GuardRequest.State(current) == LeadStatus.StateInactive)
                throw CrmPluginException.Create("CRM005", "This Lead is closed (Qualified or Disqualified) and can no longer be edited or reopened.");

            foreach (string field in LeadProtected)
                if (request.Has(field) && request.Changes[field] != null)
                    throw CrmPluginException.Create("CRM005", "Qualification and disqualification results are set by the system only.");

            int? newStatus = request.NewOption("statuscode");
            int? newState = request.NewOption("statecode");

            if (request.IsCreate)
            {
                if ((newState.HasValue && newState.Value != LeadStatus.StateActive) ||
                    (newStatus.HasValue && newStatus.Value != LeadStatus.New))
                    throw CrmPluginException.Create("CRM001", "A new Lead always starts as Active / New.");
            }

            Entity merged = GuardRequest.Merge(current, request.Changes);
            ValidateLeadData(merged, request);

            int currentStatus = current?.GetAttributeValue<OptionSetValue>("statuscode")?.Value ?? LeadStatus.New;

            if (newState == LeadStatus.StateInactive && !newStatus.HasValue)
                throw CrmPluginException.Create("CRM001", "Choose the Disqualified status reason to close a Lead. Use Qualify to convert it.");

            if (!newStatus.HasValue || newStatus.Value == currentStatus) return;

            switch (newStatus.Value)
            {
                case LeadStatus.Qualified:
                    throw CrmPluginException.Create("CRM005", "Leads are qualified only through the Qualify command.");

                case LeadStatus.New:
                    throw CrmPluginException.Create("CRM001", "A Contacted Lead cannot move back to New.");

                case LeadStatus.Contacted: // BR02 Mark Contacted
                    if (GuardRequest.IsBlank(merged, "vn_nextstep"))
                        throw CrmPluginException.Create("CRM001", "Next Step is required to mark the Lead as Contacted.");
                    if (GuardRequest.IsBlank(merged, "vn_nextfollowupdate"))
                        throw CrmPluginException.Create("CRM001", "Next Follow-up Date is required to mark the Lead as Contacted.");
                    break;

                case LeadStatus.Disqualified: // BR07 Disqualify
                    ValidateDisqualification(merged, request);
                    if (request.CanAmendTarget)
                    {
                        request.Changes["vn_disqualificationcomments"] = merged.GetAttributeValue<string>("vn_disqualificationcomments").Trim();
                        request.Changes["vn_disqualifiedon"] = DateTime.UtcNow;
                    }
                    // SetState path: reason/comments are already saved; PostOperation stamps vn_disqualifiedon.
                    break;

                default:
                    throw CrmPluginException.Create("CRM001", "This status reason is not allowed.");
            }
        }

        // Columns the platform adds to any update on its own (they never carry business data).
        private static bool IsPlatformColumn(string column) =>
            column.StartsWith("modified") || column == "versionnumber" ||
            column == "timezoneruleversionnumber" || column == "utcconversiontimezonecode";

        private static void ValidateLeadData(Entity lead, GuardRequest request)
        {
            if (!request.IsCreate && !request.IsUpdate) return;

            if (GuardRequest.IsBlank(lead, "vn_lastname"))
                throw CrmPluginException.Create("CRM001", "Last Name is required.");

            string email = lead.GetAttributeValue<string>("vn_email");
            string phone = lead.GetAttributeValue<string>("vn_phone");
            if (string.IsNullOrWhiteSpace(email) && string.IsNullOrWhiteSpace(phone))
                throw CrmPluginException.Create("CRM001", "Enter an Email or a Phone number.");
            if (request.Has("vn_email") && !string.IsNullOrWhiteSpace(email) && !ContactPointValidator.IsValidEmail(email))
                throw CrmPluginException.Create("CRM001", "Email is not a valid email address.");
            if (request.Has("vn_phone") && !string.IsNullOrWhiteSpace(phone) && !ContactPointValidator.IsValidPhone(phone))
                throw CrmPluginException.Create("CRM001", "Phone must contain at least 5 digits and only digits, spaces, +, -, (, ) or dots.");

            if (GuardRequest.IsBlank(lead, "vn_nextfollowupdate"))
                throw CrmPluginException.Create("CRM001", "Next Follow-up Date is required while the Lead is open.");

            Money budget = lead.GetAttributeValue<Money>("vn_budget");
            if (budget != null && budget.Value < 0)
                throw CrmPluginException.Create("CRM001", "Budget cannot be negative.");
        }

        private static void ValidateDisqualification(Entity lead, GuardRequest request)
        {
            int? reason = lead.GetAttributeValue<OptionSetValue>("vn_disqualificationreason")?.Value;
            if (!reason.HasValue || !DisqualificationReason.IsValid(reason.Value))
                throw CrmPluginException.Create("CRM001", "Choose a Disqualification Reason (No Fit, No Budget, No Response or Duplicate).");
            if (GuardRequest.IsBlank(lead, "vn_disqualificationcomments"))
                throw CrmPluginException.Create("CRM001", "Disqualification Comments are required.");

            if (reason.Value == DisqualificationReason.Duplicate)
            {
                EntityReference duplicateOf = lead.GetAttributeValue<EntityReference>("vn_duplicateof");
                if (duplicateOf == null)
                    throw CrmPluginException.Create("CRM001", "Duplicate Of is required when the reason is Duplicate.");
                if (duplicateOf.Id == request.Id)
                    throw CrmPluginException.Create("CRM001", "A Lead cannot be a duplicate of itself.");
            }
        }

        // ------------------------------------------------------------------ Opportunity (BR10–BR13, BR24)
        private static void GuardOpportunity(PluginExecutionContext context, GuardRequest request)
        {
            if (request.IsCreate)
            {
                Guid leadId = request.Changes.GetAttributeValue<EntityReference>("vn_originatinglead")?.Id ?? Guid.Empty;
                if (leadId == Guid.Empty || !ProtectedOperationScope.IsWithin(context.Context, leadId, ApiNames.QualifyLead))
                    throw CrmPluginException.Create("CRM005", "Opportunities are created only by qualifying a Lead.");
                return;
            }

            if (request.IsDelete)
                throw CrmPluginException.Create("CRM017", "Opportunities are kept for history and cannot be deleted.");
            if (request.IsAssign)
                throw CrmPluginException.Create("CRM018", "Opportunity ownership cannot be changed.");

            if (ProtectedOperationScope.IsWithin(context.Context, request.Id,
                    ApiNames.TransitionOpportunity, ApiNames.EditOpportunityLine, ApiNames.ManageDealApproval))
                return; // EXT11 / EXT12 / EXT13 nested write

            if (request.IsSetState)
                throw CrmPluginException.Create("CRM006", "Use Advance, Won or Lost to change the Opportunity's stage or outcome.");

            Entity current = request.LoadCurrent(context.SystemReader,
                "statecode", "vn_stage", "vn_need", "vn_decisionmaker", "vn_nextstep", "vn_proposalsummary",
                "vn_expectedclosedate", "vn_nextfollowupdate");

            if (GuardRequest.State(current) != OpportunityStatus.StateOpen)
                throw CrmPluginException.Create("CRM006", "This Opportunity is closed and can no longer be edited.");

            string blocked = request.Changes.Attributes.Keys.FirstOrDefault(k => !OpportunityOrdinaryFields.Contains(k));
            if (blocked != null)
                throw CrmPluginException.Create("CRM006", "The field '" + blocked + "' is maintained by the system and cannot be edited directly.");

            Entity merged = GuardRequest.Merge(current, request.Changes);
            int stage = merged.GetAttributeValue<OptionSetValue>("vn_stage")?.Value ?? OpportunityStage.Qualify;

            RequireKept(merged, request, "vn_nextstep", "Next Step");
            RequireKept(merged, request, "vn_nextfollowupdate", "Next Follow-up Date");
            RequireKept(merged, request, "vn_expectedclosedate", "Expected Close Date");
            if (stage >= OpportunityStage.Develop)
            {
                RequireKept(merged, request, "vn_need", "Need");
                RequireKept(merged, request, "vn_decisionmaker", "Decision-Maker");
            }
            if (stage >= OpportunityStage.Propose)
                RequireKept(merged, request, "vn_proposalsummary", "Proposal Summary");

            Money budget = merged.GetAttributeValue<Money>("vn_budget");
            if (budget != null && budget.Value < 0)
                throw CrmPluginException.Create("CRM007", "Budget cannot be negative.");

            // BR29: these saved edits are explicit business progress.
            if (OpportunityProgressFields.Any(request.Has))
                request.Changes["vn_lastprogresson"] = DateTime.UtcNow;
        }

        private static void RequireKept(Entity merged, GuardRequest request, string attribute, string label)
        {
            if (request.Has(attribute) && GuardRequest.IsBlank(merged, attribute))
                throw CrmPluginException.Create("CRM007", label + " is required at this stage and cannot be cleared.");
        }

        // ------------------------------------------------------------------ Opportunity Line (BR15, BR16)
        private static void GuardLine(PluginExecutionContext context, GuardRequest request)
        {
            Guid parentId;
            if (request.IsCreate)
                parentId = request.Changes.GetAttributeValue<EntityReference>("vn_opportunity")?.Id ?? Guid.Empty;
            else if (request.IsDelete)
                parentId = request.LoadCurrent(context.SystemReader, "vn_opportunity")
                                  ?.GetAttributeValue<EntityReference>("vn_opportunity")?.Id ?? Guid.Empty;
            else
                throw CrmPluginException.Create("CRM010", "Saved Lines cannot be edited. Remove the Line and add a new one.");

            if (parentId == Guid.Empty || !ProtectedOperationScope.IsWithin(context.Context, parentId, ApiNames.EditOpportunityLine))
                throw CrmPluginException.Create("CRM010", "Lines are added and removed only with the Add Line / Remove Line commands.");
        }

        // ------------------------------------------------------------------ Approval Request (BR19–BR21)
        private static void GuardApproval(PluginExecutionContext context, GuardRequest request)
        {
            if (request.IsDelete)
                throw CrmPluginException.Create("CRM017", "Approval history cannot be deleted.");

            Guid parentId = request.IsCreate
                ? request.Changes.GetAttributeValue<EntityReference>("vn_opportunity")?.Id ?? Guid.Empty
                : request.LoadCurrent(context.SystemReader, "vn_opportunity")
                         ?.GetAttributeValue<EntityReference>("vn_opportunity")?.Id ?? Guid.Empty;

            bool allowed = request.IsCreate || request.IsAssign
                ? ProtectedOperationScope.IsWithin(context.Context, parentId, ApiNames.ManageDealApproval)
                : ProtectedOperationScope.IsWithin(context.Context, parentId, ApiNames.ManageDealApproval, ApiNames.EditOpportunityLine);

            if (!allowed)
                throw CrmPluginException.Create("CRM013", "Approval Requests are changed only by the approval commands.");
        }

        // ------------------------------------------------------------------ Opportunity BPF instance (UX11)
        private static void GuardBpf(PluginExecutionContext context, GuardRequest request)
        {
            if (request.IsDelete)
                throw CrmPluginException.Create("CRM006", "The sales process cannot be deleted.");

            if (request.IsCreate)
            {
                if (!ProtectedOperationScope.IsWithin(context.Context, Guid.Empty, ApiNames.QualifyLead))
                    throw CrmPluginException.Create("CRM006", "The sales process is started only by qualifying a Lead.");
                return;
            }

            Guid opportunityId = request.Changes.GetAttributeValue<EntityReference>("bpf_vn_opportunityid")?.Id
                ?? request.LoadCurrent(context.SystemReader, "bpf_vn_opportunityid")
                          ?.GetAttributeValue<EntityReference>("bpf_vn_opportunityid")?.Id ?? Guid.Empty;

            if (opportunityId == Guid.Empty ||
                !ProtectedOperationScope.IsWithin(context.Context, opportunityId, ApiNames.TransitionOpportunity))
                throw CrmPluginException.Create("CRM006", "Use the Advance command to move the deal to the next stage.");
        }
    }
}
