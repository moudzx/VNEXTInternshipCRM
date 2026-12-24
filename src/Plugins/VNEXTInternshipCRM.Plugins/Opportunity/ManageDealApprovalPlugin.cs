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
    /// EXT13 — main operation of the Opportunity-bound Custom API vn_ManageDealApproval (BR20–BR22, §7.4).
    ///
    ///   Submit          a Rep or same-BU Manager asks the deal owner's native Manager for a decision
    ///   RecordDecision  only the flow account (WF04), and only with that Manager's real connector response
    ///   Cancel          only a Sales Administrator, and only the current Pending Request
    ///
    /// Every write starts with a conditional update of the Opportunity (EXT02), so two commands on the same
    /// deal cannot both succeed. The internal writer changes the Request and the pointer only after the real
    /// caller has been checked. Any failure rolls back everything.
    /// </summary>
    public sealed class ManageDealApprovalPlugin : CrmPluginBase
    {
        private const string OpportunityTable = "vn_opportunity";
        private const string RequestTable = "vn_approvalrequest";
        private const int MaxNameLength = 200;
        private const int MaxCommentsLength = 2000;

        public ManageDealApprovalPlugin(string unsecureConfiguration, string secureConfiguration)
            : base(typeof(ManageDealApprovalPlugin)) { }

        protected override void Execute(PluginExecutionContext context)
        {
            context.RequireTransaction();

            var target = PluginValidator.RequireInput<EntityReference>(context.Context, "Target");
            if (target.LogicalName != OpportunityTable || target.Id == Guid.Empty)
                throw CrmPluginException.Create("CRM001", "Target must reference a valid Opportunity.");

            string operation = ReadText(context.Context, "Operation");
            switch (operation)
            {
                case "Submit": Submit(context, target.Id); break;
                case "RecordDecision": RecordDecision(context, target.Id); break;
                case "Cancel": Cancel(context, target.Id); break;
                default: throw CrmPluginException.Create("CRM013", "Operation must be Submit, RecordDecision or Cancel.");
            }
        }

        // ------------------------------------------------------------------ Submit (BR20)
        private static void Submit(PluginExecutionContext context, Guid opportunityId)
        {
            if (ReadGuid(context.Context, "RequestId") != Guid.Empty)
                throw CrmPluginException.Create("CRM013", "RequestId is not allowed when submitting.");

            Entity opportunity = LoadOpportunity(context, opportunityId);
            var authorization = new AuthorizationService(context.SystemReader);
            authorization.ValidateApprovalSubmitter(context.InitiatingUserId, opportunity);
            RequireOpen(opportunity);
            RequireExpectedVersion(context.Context, opportunity);

            int stage = opportunity.GetAttributeValue<OptionSetValue>("vn_stage")?.Value ?? -1;
            if (stage != OpportunityStage.Propose && stage != OpportunityStage.Close)
                throw CrmPluginException.Create("CRM007", "Approval can only be requested at the Propose or Close stage.");

            decimal total = opportunity.GetAttributeValue<Money>("vn_total")?.Value ?? 0m;
            decimal maxDiscount = opportunity.GetAttributeValue<decimal?>("vn_maximumdiscount") ?? 0m;
            EntityReference currency = opportunity.GetAttributeValue<EntityReference>("transactioncurrencyid");
            RequireThreshold(context.SystemReader, total, maxDiscount, currency);
            RequireNoCurrentRequest(context.SystemReader, opportunity);

            EntityReference owner = opportunity.GetAttributeValue<EntityReference>("ownerid");
            EntityReference approver = ResolveManager(context, authorization, owner.Id, opportunityId);

            Lock(new DataverseService(context.Service), opportunity);

            var request = new Entity(RequestTable, Guid.NewGuid());
            request["vn_name"] = Truncate("Approval – " + opportunity.GetAttributeValue<string>("vn_name"), MaxNameLength);
            request["vn_opportunity"] = opportunity.ToEntityReference();
            request["ownerid"] = owner;
            request["vn_dealowner"] = owner;
            request["vn_approver"] = approver;
            if (currency != null) request["transactioncurrencyid"] = currency;
            request["vn_total"] = new Money(total);
            request["vn_maximumdiscount"] = maxDiscount;
            request["vn_submittedon"] = DateTime.UtcNow;
            request["vn_result"] = new OptionSetValue(ApprovalResult.Pending);
            context.InternalWriter.Create(request);
            SetCurrentRequest(context, opportunityId, request.ToEntityReference());

            WriteOutput(context, request.Id, ApprovalResult.Pending, true, "Submitted to " + approver.Name + ".");
        }

        private static void RequireThreshold(IOrganizationService reader, decimal total, decimal maxDiscount, EntityReference currency)
        {
            PolicySettings policy = PolicySettings.Load(reader);
            decimal totalInBase = CurrencyService.ToBase(total, CurrencyService.GetRate(reader, currency));
            if (totalInBase < policy.ApprovalAmount && maxDiscount <= policy.ApprovalDiscount)
                throw CrmPluginException.Create("CRM022", "This deal does not need approval. You can mark it Won from the Close stage.");
        }

        private static void RequireNoCurrentRequest(IOrganizationService reader, Entity opportunity)
        {
            EntityReference current = opportunity.GetAttributeValue<EntityReference>("vn_currentapproval");
            if (current == null) return;

            switch (Result(reader.Retrieve(RequestTable, current.Id, new ColumnSet("vn_result"))))
            {
                case ApprovalResult.Pending:
                    throw CrmPluginException.Create("CRM012", "This deal is already waiting for the manager's decision.");
                case ApprovalResult.Approved:
                    throw CrmPluginException.Create("CRM012", "This deal is already approved.");
                case ApprovalResult.Rejected: // R-02
                    throw CrmPluginException.Create("CRM012", "This deal was rejected. Add or remove a Line before submitting it again.");
            }
        }

        /// <summary>R-01: the approver is always the saved owner's native Manager. Callers cannot choose one.</summary>
        private static EntityReference ResolveManager(PluginExecutionContext context, AuthorizationService authorization, Guid ownerId, Guid opportunityId)
        {
            EntityReference manager = context.SystemReader
                .Retrieve("systemuser", ownerId, new ColumnSet("parentsystemuserid"))
                .GetAttributeValue<EntityReference>("parentsystemuserid");
            if (manager == null)
                throw CrmPluginException.Create("CRM013", "The deal owner has no manager. Ask an administrator to set one.");

            authorization.ValidateApprover(manager.Id, ownerId);

            try
            {
                // Reading as the manager proves they can open the deal they are asked to approve.
                context.ServiceFactory.CreateOrganizationService(manager.Id).Retrieve(OpportunityTable, opportunityId, new ColumnSet(false));
            }
            catch (Exception)
            {
                throw CrmPluginException.Create("CRM013", "The deal owner's manager cannot open this deal.");
            }
            return manager;
        }

        // ------------------------------------------------------------------ RecordDecision (BR21)
        private static void RecordDecision(PluginExecutionContext context, Guid opportunityId)
        {
            RequireWorker(context);

            Guid requestId = RequireRequestId(context.Context);
            string outcome = ReadText(context.Context, "Outcome");
            if (outcome != "Approve" && outcome != "Reject")
                throw CrmPluginException.Create("CRM013", "Outcome must be Approve or Reject.");
            int decision = outcome == "Approve" ? ApprovalResult.Approved : ApprovalResult.Rejected;

            string comments = ReadText(context.Context, "Comments");
            if (decision == ApprovalResult.Rejected && comments.Length == 0)
                throw CrmPluginException.Create("CRM013", "Comments are required to reject a deal.");
            if (comments.Length > MaxCommentsLength)
                throw CrmPluginException.Create("CRM013", "Comments cannot exceed 2,000 characters.");

            Entity opportunity = LoadOpportunity(context, opportunityId);
            Entity request = LoadRequest(context.SystemReader, requestId, opportunityId);
            Guid approverId = request.GetAttributeValue<EntityReference>("vn_approver")?.Id ?? Guid.Empty;

            if (FindUserByEntraId(context.SystemReader, ReadText(context.Context, "ResponderEntraId")) != approverId ||
                !ApprovalConnectorService.HasResponse(context.SystemReader, requestId, approverId, outcome))
                throw CrmPluginException.Create("CRM013", "The decision could not be verified as the assigned manager's own response.");

            int result = Result(request);
            if (result == decision)
            {
                // The flow repeated a call whose first attempt was saved: report it, change nothing.
                WriteOutput(context, requestId, result, true, "This decision was already recorded.");
                return;
            }
            string stale = FindStaleReason(opportunity, request);
            if (stale != null)
            {
                // A late answer is reported, never applied (BR21).
                WriteOutput(context, requestId, result, false, stale);
                return;
            }
            new AuthorizationService(context.SystemReader)
                .ValidateApprover(approverId, opportunity.GetAttributeValue<EntityReference>("ownerid").Id);

            // The flow account has no Write on Opportunities, so the internal writer takes the lock here.
            Lock(new DataverseService(context.InternalWriter), opportunity);

            var update = new Entity(RequestTable, requestId);
            update["vn_result"] = new OptionSetValue(decision);
            update["vn_responder"] = new EntityReference("systemuser", approverId);
            update["vn_respondedon"] = DateTime.UtcNow;
            update["vn_responsecomments"] = comments.Length == 0 ? null : comments;
            context.InternalWriter.Update(update);
            // A Rejected Request stays current until a Line changes (R-02), so the pointer is kept.

            WriteOutput(context, requestId, decision, true, decision == ApprovalResult.Approved ? "Approved." : "Rejected.");
        }

        private static void RequireWorker(PluginExecutionContext context)
        {
            Guid workerId = EnvironmentVariableService.ReadUserId(
                context.SystemReader, EnvironmentVariables.AutomationWorkerId, "automation worker");
            if (context.InitiatingUserId != workerId)
                throw CrmPluginException.Create("CRM013", "Decisions are recorded only by the approval flow.");

            Entity worker = context.SystemReader.Retrieve("systemuser", workerId, new ColumnSet("isdisabled", "applicationid"));
            if (worker.GetAttributeValue<bool>("isdisabled") || worker.GetAttributeValue<Guid?>("applicationid") == null)
                throw CrmPluginException.Create("CRM013", "The automation worker must be an enabled application user.");
        }

        private static Guid FindUserByEntraId(IOrganizationService reader, string entraId)
        {
            Guid objectId;
            if (!Guid.TryParse(entraId, out objectId) || objectId == Guid.Empty)
                throw CrmPluginException.Create("CRM013", "ResponderEntraId must be the responder's Entra object id.");

            var query = new QueryExpression("systemuser") { ColumnSet = new ColumnSet(false), TopCount = 1 };
            query.Criteria.AddCondition("azureactivedirectoryobjectid", ConditionOperator.Equal, objectId);
            EntityCollection users = reader.RetrieveMultiple(query);
            return users.Entities.Count == 0 ? Guid.Empty : users.Entities[0].Id;
        }

        /// <summary>Why a genuine answer no longer applies, or null when it still does.</summary>
        private static string FindStaleReason(Entity opportunity, Entity request)
        {
            if (!IsOpen(opportunity)) return "The deal is already closed.";
            if (Result(request) != ApprovalResult.Pending ||
                opportunity.GetAttributeValue<EntityReference>("vn_currentapproval")?.Id != request.Id)
                return "This request is no longer waiting for a decision.";
            if (request.GetAttributeValue<EntityReference>("vn_dealowner")?.Id != opportunity.GetAttributeValue<EntityReference>("ownerid")?.Id ||
                request.GetAttributeValue<Money>("vn_total")?.Value != opportunity.GetAttributeValue<Money>("vn_total")?.Value ||
                request.GetAttributeValue<decimal?>("vn_maximumdiscount") != (opportunity.GetAttributeValue<decimal?>("vn_maximumdiscount") ?? 0m))
                return "The deal changed after it was submitted.";
            return null;
        }

        // ------------------------------------------------------------------ Cancel (BR21)
        private static void Cancel(PluginExecutionContext context, Guid opportunityId)
        {
            if (!new AuthorizationService(context.SystemReader).HasRole(context.InitiatingUserId, Roles.SalesAdministrator))
                throw CrmPluginException.Create("CRM013", "Only a Sales Administrator can cancel an approval request.");

            Guid requestId = RequireRequestId(context.Context);
            Entity opportunity = LoadOpportunity(context, opportunityId);
            RequireOpen(opportunity);
            RequireExpectedVersion(context.Context, opportunity);

            Entity request = LoadRequest(context.SystemReader, requestId, opportunityId);
            if (opportunity.GetAttributeValue<EntityReference>("vn_currentapproval")?.Id != requestId ||
                Result(request) != ApprovalResult.Pending)
                throw CrmPluginException.Create("CRM013", "Only the deal's current Pending request can be cancelled.");

            Lock(new DataverseService(context.Service), opportunity);

            var update = new Entity(RequestTable, requestId);
            update["vn_result"] = new OptionSetValue(ApprovalResult.Cancelled);
            context.InternalWriter.Update(update);
            SetCurrentRequest(context, opportunityId, null);

            WriteOutput(context, requestId, ApprovalResult.Cancelled, true, "Cancelled. The deal can be submitted again.");
        }

        // ------------------------------------------------------------------ shared
        /// <summary>Reads with the caller's own rights, so a deal they cannot see stays hidden.</summary>
        private static Entity LoadOpportunity(PluginExecutionContext context, Guid id) =>
            new DataverseService(context.Service).Retrieve(OpportunityTable, id,
                "vn_name", "ownerid", "statecode", "statuscode", "vn_stage", "vn_total", "vn_maximumdiscount",
                "transactioncurrencyid", "vn_commandsequence", "vn_currentapproval");

        private static Entity LoadRequest(IOrganizationService reader, Guid requestId, Guid opportunityId)
        {
            var query = new QueryExpression(RequestTable)
            {
                ColumnSet = new ColumnSet("vn_result", "vn_dealowner", "vn_approver", "vn_total", "vn_maximumdiscount"),
                TopCount = 1
            };
            query.Criteria.AddCondition("vn_approvalrequestid", ConditionOperator.Equal, requestId);
            query.Criteria.AddCondition("vn_opportunity", ConditionOperator.Equal, opportunityId);
            EntityCollection requests = reader.RetrieveMultiple(query);
            if (requests.Entities.Count == 0)
                throw CrmPluginException.Create("CRM013", "That approval request does not belong to this deal.");
            return requests.Entities[0];
        }

        private static bool IsOpen(Entity opportunity) =>
            opportunity.GetAttributeValue<OptionSetValue>("statecode")?.Value == OpportunityStatus.StateOpen &&
            opportunity.GetAttributeValue<OptionSetValue>("statuscode")?.Value == OpportunityStatus.Open;

        private static void RequireOpen(Entity opportunity)
        {
            if (!IsOpen(opportunity))
                throw CrmPluginException.Create("CRM006", "This Opportunity is closed; its approval can no longer change.");
        }

        private static void RequireExpectedVersion(IPluginExecutionContext execution, Entity opportunity)
        {
            string expected = RowVersionHelper.Normalize(ReadText(execution, "ExpectedRowVersion"));
            if (string.IsNullOrWhiteSpace(expected))
                throw CrmPluginException.Create("CRM021", "ExpectedRowVersion is required.");
            if (!string.Equals(opportunity.RowVersion, expected, StringComparison.Ordinal))
                throw CrmPluginException.Create("CRM021", "The Opportunity changed. Refresh it before retrying.");
        }

        /// <summary>EXT02: the first write. It fails if anything changed the deal since it was read.</summary>
        private static void Lock(DataverseService service, Entity opportunity)
        {
            var latch = new Entity(OpportunityTable, opportunity.Id) { RowVersion = opportunity.RowVersion };
            latch["vn_commandsequence"] = checked((opportunity.GetAttributeValue<int?>("vn_commandsequence") ?? 0) + 1);
            service.UpdateIfRowVersionMatches(latch);
        }

        private static void SetCurrentRequest(PluginExecutionContext context, Guid opportunityId, EntityReference request)
        {
            var pointer = new Entity(OpportunityTable, opportunityId);
            pointer["vn_currentapproval"] = request;
            context.InternalWriter.Update(pointer);
        }

        private static int Result(Entity request) => request.GetAttributeValue<OptionSetValue>("vn_result")?.Value ?? -1;

        private static Guid RequireRequestId(IPluginExecutionContext execution)
        {
            Guid id = ReadGuid(execution, "RequestId");
            if (id == Guid.Empty)
                throw CrmPluginException.Create("CRM013", "RequestId is required.");
            return id;
        }

        private static Guid ReadGuid(IPluginExecutionContext execution, string name) =>
            execution.InputParameters.Contains(name) && execution.InputParameters[name] is Guid id ? id : Guid.Empty;

        private static string ReadText(IPluginExecutionContext execution, string name) =>
            execution.InputParameters.Contains(name) ? (execution.InputParameters[name] as string ?? "").Trim() : "";

        private static string Truncate(string text, int length) => text.Length <= length ? text : text.Substring(0, length);

        private static void WriteOutput(PluginExecutionContext context, Guid requestId, int result, bool accepted, string reason)
        {
            var output = context.Context.OutputParameters;
            output["RequestId"] = requestId;
            output["Result"] = result;
            output["Accepted"] = accepted;
            output["Reason"] = reason;
            output["CorrelationId"] = context.CorrelationId.ToString("D");
            context.Tracing.Trace("EXT13: Request {0}, Result {1}, Accepted {2}. {3}", requestId, result, accepted, reason);
        }
    }
}
