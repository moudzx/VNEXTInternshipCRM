using System;
using System.Text.RegularExpressions;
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
    /// PL01 MasterDataValidation — native Account/Contact relationship, state and contactability
    /// (BR08, BR09) and Product catalog integrity (BR14), on all supported write paths.
    /// </summary>
    public sealed class MasterDataValidationPlugin : CrmPluginBase
    {
        private static readonly Regex SkuPattern = new Regex("^[A-Z0-9-]{1,50}$", RegexOptions.Compiled);

        public MasterDataValidationPlugin(string unsecureConfiguration, string secureConfiguration)
            : base(typeof(MasterDataValidationPlugin)) { }

        protected override void Execute(PluginExecutionContext context)
        {
            var request = new GuardRequest(context.Context);
            switch (request.Table)
            {
                case "contact": GuardContact(context, request); break;
                case "account": GuardAccount(context, request); break;
                case "vn_product": GuardProduct(context, request); break;
            }
        }

        // ------------------------------------------------------------------ Contact
        private static void GuardContact(PluginExecutionContext context, GuardRequest request)
        {
            if (request.IsDelete || request.IsAssign) return;

            Entity current = request.LoadCurrent(context.SystemReader,
                "statecode", "lastname", "parentcustomerid", "emailaddress1", "mobilephone", "telephone1", "vn_preferredmethod");

            if (request.IsSetState || (request.IsUpdate && request.NewOption("statecode") == 1))
            {
                if (request.NewOption("statecode") == 1 && IsUsedByOpenOpportunity(context.SystemReader, "vn_primarycontact", request.Id))
                    throw CrmPluginException.Create("CRM017", "This Contact is the Primary Contact of an open Opportunity and cannot be deactivated.");
                if (request.IsSetState) return;
            }

            if (request.IsUpdate && request.Has("parentcustomerid"))
            {
                Guid before = current?.GetAttributeValue<EntityReference>("parentcustomerid")?.Id ?? Guid.Empty;
                Guid after = request.Changes.GetAttributeValue<EntityReference>("parentcustomerid")?.Id ?? Guid.Empty;
                if (before != after)
                    throw CrmPluginException.Create("CRM004", "A Contact's Account cannot be changed after the Contact is created.");
            }

            Entity contact = GuardRequest.Merge(current, request.Changes);

            if (GuardRequest.IsBlank(contact, "lastname"))
                throw CrmPluginException.Create("CRM003", "Last Name is required.");

            EntityReference parent = contact.GetAttributeValue<EntityReference>("parentcustomerid");
            if (parent == null || parent.LogicalName != "account")
                throw CrmPluginException.Create("CRM004", "A Contact must belong to an Account.");

            if (request.IsCreate)
            {
                Entity account = context.SystemReader.Retrieve("account", parent.Id, new ColumnSet("statecode"));
                if (GuardRequest.State(account) != 0)
                    throw CrmPluginException.Create("CRM004", "A Contact can only be created under an active Account.");
            }

            string email = contact.GetAttributeValue<string>("emailaddress1");
            string mobile = contact.GetAttributeValue<string>("mobilephone");
            string phone = contact.GetAttributeValue<string>("telephone1");
            bool hasEmail = !string.IsNullOrWhiteSpace(email);
            bool hasPhone = !string.IsNullOrWhiteSpace(mobile) || !string.IsNullOrWhiteSpace(phone);

            if (!hasEmail && !hasPhone)
                throw CrmPluginException.Create("CRM003", "A Contact needs an Email or a Phone number.");
            if (request.Has("emailaddress1") && hasEmail && !ContactPointValidator.IsValidEmail(email))
                throw CrmPluginException.Create("CRM003", "Email is not a valid email address.");
            if (request.Has("mobilephone") && !string.IsNullOrWhiteSpace(mobile) && !ContactPointValidator.IsValidPhone(mobile))
                throw CrmPluginException.Create("CRM003", "Mobile Phone is not a valid phone number.");
            if (request.Has("telephone1") && !string.IsNullOrWhiteSpace(phone) && !ContactPointValidator.IsValidPhone(phone))
                throw CrmPluginException.Create("CRM003", "Business Phone is not a valid phone number.");

            int? preferred = contact.GetAttributeValue<OptionSetValue>("vn_preferredmethod")?.Value;
            if (preferred == ContactMethod.Email && !hasEmail)
                throw CrmPluginException.Create("CRM003", "Preferred Method is Email, so an Email address is required.");
            if (preferred == ContactMethod.Phone && !hasPhone)
                throw CrmPluginException.Create("CRM003", "Preferred Method is Phone, so a Phone number is required.");
        }

        // ------------------------------------------------------------------ Account
        private static void GuardAccount(PluginExecutionContext context, GuardRequest request)
        {
            // §4.7 Account → Contact: Restrict unsafe delete. The native contact_customer_accounts relationship's
            // delete cascade is locked by the platform, so it is enforced here (registered at PreValidation, which
            // runs before the platform cascades the delete to the Contacts).
            if (request.IsDelete)
            {
                if (HasContacts(context.SystemReader, request.Id))
                    throw CrmPluginException.Create("CRM017", "This Account has Contacts and cannot be deleted. Deactivate it instead.");
                return;
            }
            if (request.IsAssign) return;

            if (request.NewOption("statecode") == 1 && IsUsedByOpenOpportunity(context.SystemReader, "vn_account", request.Id))
                throw CrmPluginException.Create("CRM017", "This Account is used by an open Opportunity and cannot be deactivated.");

            if (request.Has("primarycontactid"))
            {
                EntityReference primary = request.Changes.GetAttributeValue<EntityReference>("primarycontactid");
                if (primary != null)
                {
                    if (request.IsCreate)
                        throw CrmPluginException.Create("CRM004", "Set the Primary Contact after the Account and its Contact exist.");
                    Entity contact = context.SystemReader.Retrieve("contact", primary.Id, new ColumnSet("parentcustomerid"));
                    if (contact.GetAttributeValue<EntityReference>("parentcustomerid")?.Id != request.Id)
                        throw CrmPluginException.Create("CRM004", "The Primary Contact must belong to this Account.");
                }
            }
        }

        // ------------------------------------------------------------------ Product (BR14)
        private static void GuardProduct(PluginExecutionContext context, GuardRequest request)
        {
            if (request.IsDelete)
            {
                if (IsProductReferenced(context.SystemReader, request.Id))
                    throw CrmPluginException.Create("CRM017", "This Product is used on Opportunity Lines and cannot be deleted. Deactivate it instead.");
                return;
            }
            if (!request.IsCreate && !request.IsUpdate) return;

            if (request.Has("vn_sku"))
            {
                string sku = (request.Changes.GetAttributeValue<string>("vn_sku") ?? "").Trim().ToUpperInvariant();
                if (!SkuPattern.IsMatch(sku))
                    throw CrmPluginException.Create("CRM008", "SKU must use only A–Z, 0–9 and hyphens (max 50 characters).");

                if (request.IsUpdate)
                {
                    Entity current = request.LoadCurrent(context.SystemReader, "vn_sku");
                    if (!string.Equals(current?.GetAttributeValue<string>("vn_sku"), sku, StringComparison.Ordinal) &&
                        IsProductReferenced(context.SystemReader, request.Id))
                        throw CrmPluginException.Create("CRM017", "This Product's SKU is used on Opportunity Lines and cannot be changed.");
                }
                request.Changes["vn_sku"] = sku; // stored trimmed and uppercase
            }
            else if (request.IsCreate)
            {
                throw CrmPluginException.Create("CRM008", "SKU is required.");
            }

            if (request.Has("vn_unitprice") || request.IsCreate)
            {
                decimal? price = request.Changes.GetAttributeValue<Money>("vn_unitprice")?.Value;
                if (!price.HasValue || price.Value <= 0m || decimal.Round(price.Value, 4) != price.Value)
                    throw CrmPluginException.Create("CRM008", "Unit Price must be greater than 0, with up to 4 decimal places.");

                // The cap is in the base currency (USD): convert the product's price before comparing.
                EntityReference currency = request.Has("transactioncurrencyid")
                    ? request.Changes.GetAttributeValue<EntityReference>("transactioncurrencyid")
                    : (request.IsUpdate ? request.LoadCurrent(context.SystemReader, "transactioncurrencyid")?.GetAttributeValue<EntityReference>("transactioncurrencyid") : null);
                decimal basePrice = CurrencyService.ToBase(price.Value, CurrencyService.GetRate(context.SystemReader, currency));
                if (basePrice > Policy.MaxUnitPrice)
                    throw CrmPluginException.Create("CRM008", "Unit Price must be at most 1,000,000 USD (base currency) or the equivalent in the Product's currency.");
            }

            if ((request.IsCreate || request.Has("vn_description")) && GuardRequest.IsBlank(request.Changes, "vn_description"))
                throw CrmPluginException.Create("CRM008", "Description is required.");
        }

        private static bool IsUsedByOpenOpportunity(IOrganizationService reader, string lookup, Guid id)
        {
            var query = new QueryExpression("vn_opportunity") { ColumnSet = new ColumnSet(false), TopCount = 1 };
            query.Criteria.AddCondition(lookup, ConditionOperator.Equal, id);
            query.Criteria.AddCondition("statecode", ConditionOperator.Equal, OpportunityStatus.StateOpen);
            return reader.RetrieveMultiple(query).Entities.Count > 0;
        }

        private static bool HasContacts(IOrganizationService reader, Guid accountId)
        {
            var query = new QueryExpression("contact") { ColumnSet = new ColumnSet(false), TopCount = 1 };
            query.Criteria.AddCondition("parentcustomerid", ConditionOperator.Equal, accountId);
            return reader.RetrieveMultiple(query).Entities.Count > 0;
        }

        private static bool IsProductReferenced(IOrganizationService reader, Guid productId)
        {
            var query = new QueryExpression("vn_opportunityline") { ColumnSet = new ColumnSet(false), TopCount = 1 };
            query.Criteria.AddCondition("vn_product", ConditionOperator.Equal, productId);
            return reader.RetrieveMultiple(query).Entities.Count > 0;
        }
    }
}
