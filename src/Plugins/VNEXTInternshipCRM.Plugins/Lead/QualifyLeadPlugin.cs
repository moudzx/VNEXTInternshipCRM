using System;
using Microsoft.Xrm.Sdk;
using VNEXTInternshipCRM.Plugins.Common.Constants;
using VNEXTInternshipCRM.Plugins.Common.Context;
using VNEXTInternshipCRM.Plugins.Common.Exceptions;
using VNEXTInternshipCRM.Plugins.Common.Services;
using VNEXTInternshipCRM.Plugins.Common.Validation;
using VNEXTInternshipCRM.Plugins.Infrastructure;

namespace VNEXTInternshipCRM.Plugins.Lead
{
    /// <summary>
    /// EXT10 — main operation of the Lead-bound Custom API vn_QualifyLead (BR03–BR06, §7.1).
    /// One synchronous transaction creates or explicitly reuses the customer, creates exactly one
    /// originating Opportunity with its BPF instance, and closes the Lead as Qualified — or rolls
    /// everything back.
    /// </summary>
    public sealed class QualifyLeadPlugin : CrmPluginBase
    {
        public QualifyLeadPlugin(string unsecureConfiguration, string secureConfiguration)
            : base(typeof(QualifyLeadPlugin)) { }

        protected override void Execute(PluginExecutionContext context)
        {
            context.RequireTransaction();
            var execution = context.Context;
            var service = new DataverseService(context.Service);

            EntityReference target = PluginValidator.RequireInput<EntityReference>(execution, "Target");
            if (target.LogicalName != "vn_lead" || target.Id == Guid.Empty)
                throw CrmPluginException.Create("CRM001", "Target must reference a valid Lead.");

            // Customer-path parameters are validated first: Contact without Account is never a fourth path.
            Guid? existingAccountId = ReadOptionalGuid(execution, "ExistingAccountId");
            Guid? existingContactId = ReadOptionalGuid(execution, "ExistingContactId");
            if (existingContactId.HasValue && !existingAccountId.HasValue)
                throw CrmPluginException.Create("CRM003", "An existing Contact can only be reused together with its existing Account.");

            // Read with the caller's service: enforces the caller's Lead Read access.
            Entity lead = service.Retrieve("vn_lead", target.Id,
                "vn_name", "vn_firstname", "vn_lastname", "vn_companyname", "vn_email", "vn_phone",
                "vn_need", "vn_nextstep", "vn_nextfollowupdate", "vn_budget", "ownerid",
                "statecode", "statuscode", "vn_account", "vn_contact", "vn_opportunity", "vn_qualifiedon");

            new AuthorizationService(context.SystemReader)
                .ValidateLeadQualification(context.InitiatingUserId, lead);

            // BR06: a retry of an already-qualified Lead returns the stored result, never a second deal.
            if (IsAlreadyQualified(lead))
            {
                ReturnExistingQualification(lead, context);
                return;
            }

            string expectedRowVersion = RowVersionHelper.Normalize(ReadOptionalString(execution, "ExpectedRowVersion"));
            if (string.IsNullOrWhiteSpace(expectedRowVersion))
                throw CrmPluginException.Create("CRM021", "ExpectedRowVersion is required for a first qualification attempt.");
            if (!string.Equals(lead.RowVersion, expectedRowVersion, StringComparison.Ordinal))
                throw CrmPluginException.Create("CRM021", "The Lead has changed. Refresh it before qualifying again.");

            string opportunityName = PluginValidator.RequireInput<string>(execution, "OpportunityName");
            if (string.IsNullOrWhiteSpace(opportunityName))
                throw CrmPluginException.Create("CRM002", "Opportunity Name is required.");
            opportunityName = opportunityName.Trim();
            if (opportunityName.Length > 200)
                throw CrmPluginException.Create("CRM002", "Opportunity Name cannot exceed 200 characters.");

            DateTime expectedCloseDate = PluginValidator.RequireInput<DateTime>(execution, "ExpectedCloseDate").Date;
            if (expectedCloseDate < DateTime.UtcNow.Date)
                throw CrmPluginException.Create("CRM002", "Expected Close Date cannot be earlier than today (UTC).");

            LeadQualificationValidator.Validate(lead);

            EntityReference owner = lead.GetAttributeValue<EntityReference>("ownerid");

            // ---- Customer selection (BR04 / §7.1 matrix) ----------------------------------
            Entity account;
            bool createdAccount = false;
            if (existingAccountId.HasValue)
            {
                account = RetrieveAccessible(service, "account", existingAccountId.Value, "Account",
                    "name", "statecode", "ownerid", "primarycontactid");
                EnsureActive(account, "Account");
            }
            else
            {
                account = CreateAccount(lead, owner);
                account.Id = service.Create(account);
                createdAccount = true;
            }

            Entity contact;
            bool createdContact = false;
            if (existingContactId.HasValue)
            {
                contact = RetrieveAccessible(service, "contact", existingContactId.Value, "Contact",
                    "firstname", "lastname", "parentcustomerid", "statecode", "ownerid");
                EnsureActive(contact, "Contact");

                EntityReference parent = contact.GetAttributeValue<EntityReference>("parentcustomerid");
                if (parent == null || parent.LogicalName != "account" || parent.Id != account.Id)
                    throw CrmPluginException.Create("CRM004", "The selected Contact does not belong to the selected Account.");
            }
            else
            {
                contact = CreateContact(lead, account.ToEntityReference(), owner);
                contact.Id = service.Create(contact);
                createdContact = true;
            }

            // BR05: only a NEW Account gets its Primary Contact set, after both records exist.
            if (createdAccount)
            {
                var accountUpdate = new Entity("account", account.Id);
                accountUpdate["primarycontactid"] = contact.ToEntityReference();
                service.Update(accountUpdate);
            }

            // ---- Opportunity (BR10) --------------------------------------------------------
            Entity opportunity = CreateOpportunity(opportunityName, expectedCloseDate, lead,
                account.ToEntityReference(), contact.ToEntityReference(), owner, service.RetrieveBaseCurrency());

            // The Active alternate key on vn_originatinglead makes a concurrent second attempt fail here.
            opportunity.Id = service.Create(opportunity);

            // Exactly one BPF instance, written by the configured internal writer inside this transaction.
            Guid bpfId = new BusinessProcessFlowService(context.InternalWriter).CreateForOpportunity(opportunity.Id);

            // ---- Close the Lead as Qualified with protected result links -------------------
            var leadUpdate = new Entity("vn_lead", lead.Id) { RowVersion = lead.RowVersion };
            leadUpdate["statecode"] = new OptionSetValue(LeadStatus.StateInactive);
            leadUpdate["statuscode"] = new OptionSetValue(LeadStatus.Qualified);
            leadUpdate["vn_account"] = account.ToEntityReference();
            leadUpdate["vn_contact"] = contact.ToEntityReference();
            leadUpdate["vn_opportunity"] = opportunity.ToEntityReference();
            leadUpdate["vn_qualifiedon"] = DateTime.UtcNow;
            service.UpdateIfRowVersionMatches(leadUpdate);

            execution.OutputParameters["AccountId"] = account.Id;
            execution.OutputParameters["ContactId"] = contact.Id;
            execution.OutputParameters["OpportunityId"] = opportunity.Id;
            execution.OutputParameters["WasAlreadyQualified"] = false;
            execution.OutputParameters["CorrelationId"] = context.CorrelationId.ToString("D");

            context.Tracing.Trace("EXT10 completed. Lead {0} -> Opportunity {1}, BPF {2}, new Account: {3}, new Contact: {4}.",
                lead.Id, opportunity.Id, bpfId, createdAccount, createdContact);
        }

        private static Entity RetrieveAccessible(DataverseService service, string table, Guid id, string label, params string[] columns)
        {
            try
            {
                return service.Retrieve(table, id, columns);
            }
            catch (Exception)
            {
                // Same message whether the record is missing or not accessible: no existence disclosure.
                throw CrmPluginException.Create("CRM003", "The selected " + label + " is not available to you.");
            }
        }

        private static Guid? ReadOptionalGuid(IPluginExecutionContext context, string name)
        {
            if (!context.InputParameters.Contains(name) || context.InputParameters[name] == null)
                return null;
            if (!(context.InputParameters[name] is Guid))
                throw CrmPluginException.Create("CRM003", name + " must be a GUID.");
            // Dataverse delivers an omitted optional Guid parameter as Guid.Empty, so an empty GUID
            // is treated as "not supplied" (= request a new record), never as a record reference.
            Guid id = (Guid)context.InputParameters[name];
            return id == Guid.Empty ? (Guid?)null : id;
        }

        private static string ReadOptionalString(IPluginExecutionContext context, string name)
        {
            if (!context.InputParameters.Contains(name) || context.InputParameters[name] == null) return null;
            return context.InputParameters[name] as string;
        }

        private static bool IsAlreadyQualified(Entity lead)
        {
            return (lead.GetAttributeValue<OptionSetValue>("statecode")?.Value ?? -1) == LeadStatus.StateInactive &&
                   (lead.GetAttributeValue<OptionSetValue>("statuscode")?.Value ?? -1) == LeadStatus.Qualified &&
                   lead.GetAttributeValue<EntityReference>("vn_account") != null &&
                   lead.GetAttributeValue<EntityReference>("vn_contact") != null &&
                   lead.GetAttributeValue<EntityReference>("vn_opportunity") != null;
        }

        private static void ReturnExistingQualification(Entity lead, PluginExecutionContext context)
        {
            var output = context.Context.OutputParameters;
            output["AccountId"] = lead.GetAttributeValue<EntityReference>("vn_account").Id;
            output["ContactId"] = lead.GetAttributeValue<EntityReference>("vn_contact").Id;
            output["OpportunityId"] = lead.GetAttributeValue<EntityReference>("vn_opportunity").Id;
            output["WasAlreadyQualified"] = true;
            output["CorrelationId"] = context.CorrelationId.ToString("D");
        }

        private static void EnsureActive(Entity entity, string label)
        {
            if ((entity.GetAttributeValue<OptionSetValue>("statecode")?.Value ?? -1) != 0)
                throw CrmPluginException.Create("CRM003", "The selected " + label + " must be active.");
        }

        private static Entity CreateAccount(Entity lead, EntityReference owner)
        {
            var account = new Entity("account");
            account["name"] = lead.GetAttributeValue<string>("vn_companyname").Trim();
            account["vn_accounttype"] = new OptionSetValue(AccountType.Prospect);
            string phone = lead.GetAttributeValue<string>("vn_phone");
            if (!string.IsNullOrWhiteSpace(phone)) account["telephone1"] = phone.Trim();
            account["ownerid"] = owner;
            return account;
        }

        private static Entity CreateContact(Entity lead, EntityReference account, EntityReference owner)
        {
            var contact = new Entity("contact");
            string firstName = lead.GetAttributeValue<string>("vn_firstname");
            string email = lead.GetAttributeValue<string>("vn_email");
            string phone = lead.GetAttributeValue<string>("vn_phone");

            if (!string.IsNullOrWhiteSpace(firstName)) contact["firstname"] = firstName.Trim();
            contact["lastname"] = lead.GetAttributeValue<string>("vn_lastname").Trim();
            contact["parentcustomerid"] = account;
            if (!string.IsNullOrWhiteSpace(email)) contact["emailaddress1"] = email.Trim();
            if (!string.IsNullOrWhiteSpace(phone)) contact["mobilephone"] = phone.Trim();

            // BR09: prefer Email when available, otherwise Phone.
            contact["vn_preferredmethod"] = new OptionSetValue(
                string.IsNullOrWhiteSpace(email) ? ContactMethod.Phone : ContactMethod.Email);
            contact["vn_donotcontact"] = false;
            contact["ownerid"] = owner;
            return contact;
        }

        private static Entity CreateOpportunity(string name, DateTime expectedCloseDate, Entity lead,
            EntityReference account, EntityReference contact, EntityReference owner, EntityReference baseCurrency)
        {
            DateTime now = DateTime.UtcNow;
            var opportunity = new Entity("vn_opportunity");
            opportunity["vn_name"] = name;
            opportunity["vn_account"] = account;
            opportunity["vn_primarycontact"] = contact;
            opportunity["vn_originatinglead"] = lead.ToEntityReference();
            opportunity["transactioncurrencyid"] = baseCurrency;
            opportunity["vn_expectedclosedate"] = expectedCloseDate;
            opportunity["vn_need"] = lead.GetAttributeValue<string>("vn_need").Trim();
            opportunity["vn_nextstep"] = lead.GetAttributeValue<string>("vn_nextstep").Trim();
            opportunity["vn_nextfollowupdate"] = lead.GetAttributeValue<DateTime>("vn_nextfollowupdate").Date;
            Money budget = lead.GetAttributeValue<Money>("vn_budget");
            if (budget != null) opportunity["vn_budget"] = new Money(budget.Value);
            opportunity["vn_stage"] = new OptionSetValue(OpportunityStage.Qualify);
            opportunity["vn_probability"] = OpportunityStage.ProbabilityFor(OpportunityStage.Qualify);
            opportunity["vn_total"] = new Money(0m);
            opportunity["vn_maximumdiscount"] = 0m;
            opportunity["vn_commandsequence"] = 0;
            opportunity["vn_lastprogresson"] = now;
            opportunity["vn_stageenteredon"] = now;
            opportunity["ownerid"] = owner;
            return opportunity;
        }
    }
}
