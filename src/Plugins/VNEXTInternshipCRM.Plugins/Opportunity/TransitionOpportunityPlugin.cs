using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using VNEXTInternshipCRM.Plugins.Common.Constants;
using VNEXTInternshipCRM.Plugins.Common.Context;
using VNEXTInternshipCRM.Plugins.Common.Exceptions;
using VNEXTInternshipCRM.Plugins.Common.Services;
using VNEXTInternshipCRM.Plugins.Common.Validation;
using VNEXTInternshipCRM.Plugins.Infrastructure;

namespace VNEXTInternshipCRM.Plugins.Opportunity
{
    /// <summary>
    /// EXT11 — main operation of the Opportunity-bound Custom API vn_TransitionOpportunity
    /// (BR11–BR13, BR22–BR23, §7.2). Commands: Advance, Won, Lost.
    /// </summary>
    public sealed class TransitionOpportunityPlugin : CrmPluginBase
    {
        private const string OpportunityTable = "vn_opportunity";

        public TransitionOpportunityPlugin(string unsecureConfiguration, string secureConfiguration)
            : base(typeof(TransitionOpportunityPlugin)) { }

        protected override void Execute(PluginExecutionContext context)
        {
            context.RequireTransaction();
            var execution = context.Context;

            var target = PluginValidator.RequireInput<EntityReference>(execution, "Target");
            if (target.LogicalName != OpportunityTable || target.Id == Guid.Empty)
                throw CrmPluginException.Create("CRM001", "Target must reference a valid Opportunity.");

            string command = (PluginValidator.RequireInput<string>(execution, "Command") ?? "").Trim();
            if (command != "Advance" && command != "Won" && command != "Lost")
                throw CrmPluginException.Create("CRM006", "Command must be Advance, Won or Lost.");

            string expectedVersion = RowVersionHelper.Normalize(PluginValidator.RequireInput<string>(execution, "ExpectedRowVersion"));
            if (string.IsNullOrWhiteSpace(expectedVersion))
                throw CrmPluginException.Create("CRM021", "ExpectedRowVersion is required.");

            // Caller-service read: retrieves the current RowVersion and enforces record-level Read.
            var callerService = new DataverseService(context.Service);
            Entity opportunity = callerService.Retrieve(OpportunityTable, target.Id,
                "vn_name", "ownerid", "statecode", "statuscode", "vn_stage", "vn_probability",
                "vn_total", "transactioncurrencyid", "vn_maximumdiscount", "vn_commandsequence", "vn_currentapproval",
                "vn_decisionmaker", "vn_need", "vn_account", "vn_primarycontact",
                "vn_expectedclosedate", "vn_nextstep", "vn_proposalsummary", "createdon");

            new AuthorizationService(context.SystemReader)
                .ValidateOpportunityCaller(context.InitiatingUserId, opportunity, "change this Opportunity's stage or outcome");

            if ((opportunity.GetAttributeValue<OptionSetValue>("statecode")?.Value ?? -1) != OpportunityStatus.StateOpen ||
                (opportunity.GetAttributeValue<OptionSetValue>("statuscode")?.Value ?? -1) != OpportunityStatus.Open)
                throw CrmPluginException.Create("CRM006", "This Opportunity is closed; its stage and outcome can no longer change.");

            if (!string.Equals(opportunity.RowVersion, expectedVersion, StringComparison.Ordinal))
                throw CrmPluginException.Create("CRM021", "The Opportunity changed. Refresh it before retrying.");

            int currentStage = opportunity.GetAttributeValue<OptionSetValue>("vn_stage")?.Value ?? -1;
            if (OpportunityStage.ProbabilityFor(currentStage) < 0)
                throw CrmPluginException.Create("CRM006", "The saved Opportunity stage is invalid.");

            var update = new Entity(OpportunityTable, opportunity.Id) { RowVersion = opportunity.RowVersion };
            int sequence = opportunity.GetAttributeValue<int?>("vn_commandsequence") ?? 0;
            update["vn_commandsequence"] = checked(sequence + 1);
            DateTime now = DateTime.UtcNow;

            int responseStage = currentStage;
            int responseStatus;

            if (command == "Advance")
            {
                int targetStage = PluginValidator.RequireInput<int>(execution, "TargetStage");
                if (targetStage != currentStage + 1 || targetStage > OpportunityStage.Close)
                    throw CrmPluginException.Create("CRM006", "Advance must move exactly one stage forward (Qualify → Develop → Propose → Close).");

                ValidateReadiness(context.Service, opportunity, targetStage);

                update["vn_stage"] = new OptionSetValue(targetStage);
                update["vn_probability"] = OpportunityStage.ProbabilityFor(targetStage);
                update["vn_stageenteredon"] = now;
                update["vn_lastprogresson"] = now;
                responseStage = targetStage;
                responseStatus = OpportunityStatus.Open;
            }
            else
            {
                string comments = ReadOptionalString(execution, "Comments");
                if (string.IsNullOrWhiteSpace(comments))
                    throw CrmPluginException.Create("CRM014", "Closing comments are required for Won and Lost.");
                comments = comments.Trim();
                if (comments.Length > 2000)
                    throw CrmPluginException.Create("CRM014", "Closing comments cannot exceed 2,000 characters.");

                DateTime actualCloseDate = PluginValidator.RequireInput<DateTime>(execution, "ActualCloseDate").Date;
                ValidateCloseDate(opportunity, actualCloseDate);

                update["statecode"] = new OptionSetValue(OpportunityStatus.StateClosed);
                update["vn_actualclosedate"] = actualCloseDate;
                update["vn_closecomments"] = comments;
                update["vn_lastprogresson"] = now;

                if (command == "Won")
                {
                    // BR22: Won only from the Close stage.
                    if (currentStage != OpportunityStage.Close)
                        throw CrmPluginException.Create("CRM014", "Won can only be recorded from the Close stage.");

                    decimal total = GetMoney(opportunity, "vn_total");
                    decimal maxDiscount = GetDecimal(opportunity, "vn_maximumdiscount");
                    if (total <= 0m || !HasPositiveLine(context.Service, opportunity.Id))
                        throw CrmPluginException.Create("CRM014", "Won requires at least one positive Line and a positive Total.");

                    // BR22: the approval amount is in the base currency (USD), so compare the Total converted to base.
                    decimal totalInBase = CurrencyService.ToBase(total,
                        CurrencyService.GetRate(context.SystemReader, opportunity.GetAttributeValue<EntityReference>("transactioncurrencyid")));
                    PolicySettings policy = PolicySettings.Load(context.SystemReader);
                    if (totalInBase >= policy.ApprovalAmount || maxDiscount > policy.ApprovalDiscount)
                        ValidateCurrentApproval(context.Service, opportunity, total, maxDiscount);

                    update["statuscode"] = new OptionSetValue(OpportunityStatus.Won);
                    update["vn_probability"] = 100;
                    update["vn_closedamount"] = new Money(total);
                    responseStatus = OpportunityStatus.Won;
                }
                else
                {
                    int reason = PluginValidator.RequireInput<int>(execution, "LossReason");
                    if (!LossReason.IsValid(reason))
                        throw CrmPluginException.Create("CRM014", "Loss Reason must be Price, Timing, Competitor, No Budget, No Decision or Other.");

                    update["statuscode"] = new OptionSetValue(OpportunityStatus.Lost);
                    update["vn_lossreason"] = new OptionSetValue(reason);
                    update["vn_probability"] = 0;
                    update["vn_closedamount"] = new Money(0m);
                    responseStatus = OpportunityStatus.Lost;
                }
            }

            // EXT02: the conditional parent write is the first mutation and the serialization point.
            callerService.UpdateIfRowVersionMatches(update);

            // UX11: mirror the BPF in the same transaction via the configured internal writer.
            // A failure here throws and rolls back the stage change.
            var bpf = new BusinessProcessFlowService(context.InternalWriter);
            if (command == "Advance") bpf.Advance(target.Id, responseStage);
            else if (command == "Won") bpf.Finish(target.Id);
            else bpf.Abort(target.Id);

            execution.OutputParameters["Stage"] = responseStage;
            execution.OutputParameters["StatusReason"] = responseStatus;
            execution.OutputParameters["CommandSequence"] = sequence + 1;
            execution.OutputParameters["CorrelationId"] = context.CorrelationId.ToString("D");
        }

        /// <summary>BR12 stage readiness, evaluated on persisted values.</summary>
        private static void ValidateReadiness(IOrganizationService service, Entity opportunity, int targetStage)
        {
            RequireText(opportunity, "vn_need", "Need");
            RequireText(opportunity, "vn_decisionmaker", "Decision-Maker");
            RequireText(opportunity, "vn_nextstep", "Next Step");

            EntityReference contactRef = opportunity.GetAttributeValue<EntityReference>("vn_primarycontact");
            EntityReference accountRef = opportunity.GetAttributeValue<EntityReference>("vn_account");
            if (contactRef == null || accountRef == null)
                throw CrmPluginException.Create("CRM007", "An active Account and Primary Contact are required.");

            Entity account = service.Retrieve("account", accountRef.Id, new ColumnSet("statecode"));
            if ((account.GetAttributeValue<OptionSetValue>("statecode")?.Value ?? -1) != 0)
                throw CrmPluginException.Create("CRM007", "The Opportunity's Account must be active.");

            Entity contact = service.Retrieve("contact", contactRef.Id, new ColumnSet("statecode", "parentcustomerid"));
            if ((contact.GetAttributeValue<OptionSetValue>("statecode")?.Value ?? -1) != 0)
                throw CrmPluginException.Create("CRM007", "The Primary Contact must be active.");
            if (contact.GetAttributeValue<EntityReference>("parentcustomerid")?.Id != accountRef.Id)
                throw CrmPluginException.Create("CRM007", "The Primary Contact must belong to the Opportunity's Account.");

            if (targetStage >= OpportunityStage.Propose)
            {
                RequireText(opportunity, "vn_proposalsummary", "Proposal Summary");
                if (GetMoney(opportunity, "vn_total") <= 0m || !HasPositiveLine(service, opportunity.Id))
                    throw CrmPluginException.Create("CRM007", "Propose requires at least one positive Line and a positive Total.");
            }

            if (targetStage == OpportunityStage.Close && !opportunity.Contains("vn_expectedclosedate"))
                throw CrmPluginException.Create("CRM007", "Expected Close Date is required before Close.");
        }

        private static bool HasPositiveLine(IOrganizationService service, Guid opportunityId)
        {
            var query = new QueryExpression("vn_opportunityline") { ColumnSet = new ColumnSet("vn_netamount"), TopCount = 1 };
            query.Criteria.AddCondition("vn_opportunity", ConditionOperator.Equal, opportunityId);
            query.Criteria.AddCondition("statecode", ConditionOperator.Equal, 0);
            query.Criteria.AddCondition("vn_netamount", ConditionOperator.GreaterThan, 0m);
            return service.RetrieveMultiple(query).Entities.Count > 0;
        }

        /// <summary>BR22: approval-required Won needs the genuinely current Approved Request.</summary>
        private static void ValidateCurrentApproval(IOrganizationService service, Entity opportunity, decimal total, decimal maxDiscount)
        {
            EntityReference requestRef = opportunity.GetAttributeValue<EntityReference>("vn_currentapproval");
            if (requestRef == null)
                throw CrmPluginException.Create("CRM012", "This deal needs a current Manager approval before it can be Won.");

            Entity request = service.Retrieve("vn_approvalrequest", requestRef.Id,
                new ColumnSet("vn_result", "vn_opportunity", "vn_dealowner", "vn_approver", "vn_responder", "vn_total", "vn_maximumdiscount"));

            Guid? approverId = request.GetAttributeValue<EntityReference>("vn_approver")?.Id;

            bool matches =
                (request.GetAttributeValue<OptionSetValue>("vn_result")?.Value ?? -1) == ApprovalResult.Approved &&
                request.GetAttributeValue<EntityReference>("vn_opportunity")?.Id == opportunity.Id &&
                request.GetAttributeValue<EntityReference>("vn_dealowner")?.Id == opportunity.GetAttributeValue<EntityReference>("ownerid")?.Id &&
                approverId.HasValue && request.GetAttributeValue<EntityReference>("vn_responder")?.Id == approverId &&
                request.GetAttributeValue<Money>("vn_total")?.Value == total &&
                GetDecimal(request, "vn_maximumdiscount") == maxDiscount;

            if (!matches)
                throw CrmPluginException.Create("CRM012", "The current approval is not an Approved request that matches this deal's owner and amounts.");
        }

        private static void ValidateCloseDate(Entity opportunity, DateTime actualDate)
        {
            DateTime created = opportunity.GetAttributeValue<DateTime>("createdon").ToUniversalTime().Date;
            if (actualDate < created || actualDate > DateTime.UtcNow.Date)
                throw CrmPluginException.Create("CRM014", "Actual Close Date must be between the Opportunity's creation date and today (UTC).");
        }

        private static string ReadOptionalString(IPluginExecutionContext context, string name)
        {
            if (!context.InputParameters.Contains(name) || context.InputParameters[name] == null) return null;
            return context.InputParameters[name] as string;
        }

        private static decimal GetMoney(Entity entity, string attribute) =>
            entity.GetAttributeValue<Money>(attribute)?.Value ?? 0m;

        private static decimal GetDecimal(Entity entity, string attribute)
        {
            if (!entity.Contains(attribute) || entity[attribute] == null) return 0m;
            return Convert.ToDecimal(entity[attribute]);
        }

        private static void RequireText(Entity entity, string attribute, string label)
        {
            if (string.IsNullOrWhiteSpace(entity.GetAttributeValue<string>(attribute)))
                throw CrmPluginException.Create("CRM007", label + " is required for this stage.");
        }
    }
}
