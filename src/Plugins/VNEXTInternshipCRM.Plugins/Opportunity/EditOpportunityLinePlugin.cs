using System;
using System.Linq;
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
    /// EXT12 — main operation of the Opportunity-bound Custom API vn_EditOpportunityLine
    /// (BR14–BR19, §7.3). Operations: Add, Remove. One request = one operation = one transaction.
    ///
    /// Order inside the transaction (EXT02 / §6.3):
    ///   1. validate caller, Open parent, RowVersion and inputs (no writes)
    ///   2. conditional compare-and-bump of vn_commandsequence (first mutation)
    ///   3. create or delete the Line
    ///   4. recompute Total / MaxDiscount from stored Lines and invalidate the current approval
    /// Any failure after step 2 rolls back everything, including the bump.
    /// </summary>
    public sealed class EditOpportunityLinePlugin : CrmPluginBase
    {
        private const string OpportunityTable = "vn_opportunity";
        private const string LineTable = "vn_opportunityline";

        public EditOpportunityLinePlugin(string unsecureConfiguration, string secureConfiguration)
            : base(typeof(EditOpportunityLinePlugin)) { }

        protected override void Execute(PluginExecutionContext context)
        {
            context.RequireTransaction();
            var execution = context.Context;

            var target = PluginValidator.RequireInput<EntityReference>(execution, "Target");
            if (target.LogicalName != OpportunityTable || target.Id == Guid.Empty)
                throw CrmPluginException.Create("CRM001", "Target must reference a valid Opportunity.");

            string operation = (PluginValidator.RequireInput<string>(execution, "Operation") ?? "").Trim();
            if (operation != "Add" && operation != "Remove")
                throw CrmPluginException.Create("CRM008", "Operation must be Add or Remove.");

            string expectedVersion = RowVersionHelper.Normalize(PluginValidator.RequireInput<string>(execution, "ExpectedRowVersion"));
            if (string.IsNullOrWhiteSpace(expectedVersion))
                throw CrmPluginException.Create("CRM021", "ExpectedRowVersion is required.");

            Guid lineId = PluginValidator.RequireInput<Guid>(execution, "LineId");
            if (lineId == Guid.Empty)
                throw CrmPluginException.Create("CRM008", "LineId must be a non-empty GUID.");

            var caller = new DataverseService(context.Service);
            Entity opportunity = caller.Retrieve(OpportunityTable, target.Id,
                "ownerid", "statecode", "statuscode", "vn_commandsequence", "vn_currentapproval",
                "transactioncurrencyid", "vn_total");

            new AuthorizationService(context.SystemReader)
                .ValidateOpportunityCaller(context.InitiatingUserId, opportunity, "change this Opportunity's Lines");

            if ((opportunity.GetAttributeValue<OptionSetValue>("statecode")?.Value ?? -1) != OpportunityStatus.StateOpen ||
                (opportunity.GetAttributeValue<OptionSetValue>("statuscode")?.Value ?? -1) != OpportunityStatus.Open)
                throw CrmPluginException.Create("CRM010", "Lines cannot change on a closed Opportunity.");

            // Existing Line lookup uses the read-only system reader so that a GUID belonging to another
            // deal can be refused WITHOUT disclosing anything about that deal.
            Entity existing = TryRetrieveLine(context.SystemReader, lineId);

            if (operation == "Add")
            {
                if (existing != null)
                {
                    if (existing.GetAttributeValue<EntityReference>("vn_opportunity")?.Id == opportunity.Id)
                    {
                        // Uncertain earlier Add that actually committed: report it, change nothing.
                        WriteOutput(context, lineId, GetMoney(opportunity, "vn_total"), wasAlreadyApplied: true);
                        return;
                    }
                    throw CrmPluginException.Create("CRM008", "This LineId cannot be used. Generate a new LineId and retry.");
                }
            }
            else
            {
                if (existing == null)
                {
                    // Already absent: not a second financial event; nothing changes.
                    WriteOutput(context, lineId, GetMoney(opportunity, "vn_total"), wasAlreadyApplied: true);
                    return;
                }
                if (existing.GetAttributeValue<EntityReference>("vn_opportunity")?.Id != opportunity.Id)
                    throw CrmPluginException.Create("CRM010", "That Line does not belong to this Opportunity.");
            }

            if (!string.Equals(opportunity.RowVersion, expectedVersion, StringComparison.Ordinal))
                throw CrmPluginException.Create("CRM021", "The Opportunity changed. Refresh it before retrying.");

            Entity newLine = null;
            if (operation == "Add")
                newLine = BuildLine(execution, caller, context.SystemReader, opportunity, lineId);   // all validation before any write

            // ---- 1st mutation: conditional compare-and-bump (EXT02) --------------------------
            int sequence = opportunity.GetAttributeValue<int?>("vn_commandsequence") ?? 0;
            var latch = new Entity(OpportunityTable, opportunity.Id) { RowVersion = opportunity.RowVersion };
            latch["vn_commandsequence"] = checked(sequence + 1);
            caller.UpdateIfRowVersionMatches(latch);

            // ---- Line change (caller's own privileges; PL02 permits it only inside this API) --
            if (operation == "Add")
                caller.Create(newLine);
            else
                context.Service.Delete(LineTable, lineId);

            // ---- Aggregates + approval invalidation (BR17–BR19) --------------------------------
            decimal total = RecalculateAndInvalidate(context, caller, opportunity);

            WriteOutput(context, lineId, total, wasAlreadyApplied: false);
            context.Tracing.Trace("EXT12 {0} committed. Opportunity {1}, Line {2}, Total {3}.", operation, opportunity.Id, lineId, total);
        }

        private static Entity BuildLine(IPluginExecutionContext execution, DataverseService caller, IOrganizationService rates, Entity opportunity, Guid lineId)
        {
            Guid productId = PluginValidator.RequireInput<Guid>(execution, "ProductId");
            decimal quantity = PluginValidator.RequireInput<decimal>(execution, "Quantity");
            decimal discount = execution.InputParameters.Contains("DiscountPercent") && execution.InputParameters["DiscountPercent"] != null
                ? PluginValidator.RequireInput<decimal>(execution, "DiscountPercent")
                : 0m;

            if (quantity <= 0m || quantity > Policy.MaxQuantity || decimal.Round(quantity, 3) != quantity)
                throw CrmPluginException.Create("CRM008", "Quantity must be greater than 0, at most 10,000, with up to 3 decimal places.");
            decimal maxDiscount = PolicySettings.Load(rates).MaxDiscount;
            if (discount < 0m || discount > maxDiscount || decimal.Round(discount, 2) != discount)
                throw CrmPluginException.Create("CRM008", "Discount % must be between 0 and " +
                    maxDiscount.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + ", with up to 2 decimal places.");

            Entity product;
            try
            {
                product = caller.Retrieve("vn_product", productId, "vn_name", "vn_sku", "vn_unitprice", "transactioncurrencyid", "statecode");
            }
            catch (Exception)
            {
                throw CrmPluginException.Create("CRM008", "The selected Product is not available.");
            }
            if ((product.GetAttributeValue<OptionSetValue>("statecode")?.Value ?? -1) != 0)
                throw CrmPluginException.Create("CRM008", "Only an active Product can be added.");

            decimal productPrice = product.GetAttributeValue<Money>("vn_unitprice")?.Value ?? 0m;
            string sku = product.GetAttributeValue<string>("vn_sku");
            string name = product.GetAttributeValue<string>("vn_name");

            // Currency: the Product's price is in the Product's currency; the Line is in the deal's currency.
            // The price cap is in the base currency (USD).
            EntityReference productCurrency = product.GetAttributeValue<EntityReference>("transactioncurrencyid");
            EntityReference dealCurrency = opportunity.GetAttributeValue<EntityReference>("transactioncurrencyid");
            decimal productRate = CurrencyService.GetRate(rates, productCurrency);
            decimal dealRate = CurrencyService.SameCurrency(productCurrency, dealCurrency) ? productRate : CurrencyService.GetRate(rates, dealCurrency);

            if (productPrice <= 0m || CurrencyService.ToBase(productPrice, productRate) > Policy.MaxUnitPrice || string.IsNullOrWhiteSpace(sku))
                throw CrmPluginException.Create("CRM008", "The Product has an invalid SKU or Unit Price.");

            // Same currency: copy the price exactly. Different currency: convert and round to 2 decimals (BR17 rounding).
            decimal unitPrice = CurrencyService.SameCurrency(productCurrency, dealCurrency)
                ? productPrice
                : Round2(CurrencyService.Convert(productPrice, productRate, dealRate));
            if (unitPrice <= 0m)
                throw CrmPluginException.Create("CRM008", "The Product's price is too small to express in this deal's currency.");

            // BR17: exact decimal arithmetic, midpoint away from zero.
            decimal gross, discountAmount, net;
            try
            {
                gross = Round2(checked(quantity * unitPrice));
                discountAmount = Round2(gross * discount / 100m);
                net = gross - discountAmount;
            }
            catch (OverflowException)
            {
                throw CrmPluginException.Create("CRM009", "The Line amount is too large.");
            }

            var line = new Entity(LineTable, lineId);
            line["vn_linename"] = string.IsNullOrWhiteSpace(name) ? sku : name;
            line["vn_opportunity"] = opportunity.ToEntityReference();
            line["vn_product"] = new EntityReference("vn_product", productId);
            line["vn_snapshotsku"] = sku;
            line["vn_snapshotname"] = name;
            line["vn_unitprice"] = new Money(unitPrice);
            line["vn_quantity"] = quantity;
            line["vn_discountpercent"] = discount;
            line["vn_grossamount"] = new Money(gross);
            line["vn_discountamount"] = new Money(discountAmount);
            line["vn_netamount"] = new Money(net);
            line["ownerid"] = opportunity.GetAttributeValue<EntityReference>("ownerid");
            EntityReference currency = opportunity.GetAttributeValue<EntityReference>("transactioncurrencyid");
            if (currency != null) line["transactioncurrencyid"] = currency;
            return line;
        }

        /// <summary>
        /// Total = sum of stored Line Nets, MaxDiscount = max stored Line discount (zero with no Lines).
        /// Every real Add/Remove supersedes a Pending/Approved current Request and clears the pointer;
        /// a Rejected current Request keeps its result and only loses the pointer (R-02).
        /// </summary>
        private static decimal RecalculateAndInvalidate(PluginExecutionContext context, DataverseService caller, Entity opportunity)
        {
            var query = new QueryExpression(LineTable) { ColumnSet = new ColumnSet("vn_netamount", "vn_discountpercent") };
            query.Criteria.AddCondition("vn_opportunity", ConditionOperator.Equal, opportunity.Id);
            query.Criteria.AddCondition("statecode", ConditionOperator.Equal, 0);
            var lines = context.Service.RetrieveMultiple(query).Entities;

            decimal total = lines.Sum(l => l.GetAttributeValue<Money>("vn_netamount")?.Value ?? 0m);
            decimal maxDiscount = lines.Count == 0 ? 0m : lines.Max(l => l.GetAttributeValue<decimal?>("vn_discountpercent") ?? 0m);

            // The cap is in the base currency (USD): convert the deal Total before comparing.
            decimal dealRate = CurrencyService.GetRate(context.SystemReader, opportunity.GetAttributeValue<EntityReference>("transactioncurrencyid"));
            if (total < 0m || CurrencyService.ToBase(total, dealRate) > Policy.MaxTotal)
                throw CrmPluginException.Create("CRM009", "The Opportunity Total would exceed 1,000,000,000 USD (base currency).");

            var parent = new Entity(OpportunityTable, opportunity.Id);
            parent["vn_total"] = new Money(total);
            parent["vn_maximumdiscount"] = maxDiscount;
            parent["vn_lastprogresson"] = DateTime.UtcNow;

            EntityReference current = opportunity.GetAttributeValue<EntityReference>("vn_currentapproval");
            if (current != null)
            {
                IOrganizationService writer = context.InternalWriter;
                Entity request = writer.Retrieve("vn_approvalrequest", current.Id, new ColumnSet("vn_result"));
                int result = request.GetAttributeValue<OptionSetValue>("vn_result")?.Value ?? -1;
                if (result == ApprovalResult.Pending || result == ApprovalResult.Approved)
                {
                    var supersede = new Entity("vn_approvalrequest", current.Id);
                    supersede["vn_result"] = new OptionSetValue(ApprovalResult.Superseded);
                    writer.Update(supersede);
                }
                parent["vn_currentapproval"] = null;
            }

            caller.Update(parent);
            return total;
        }

        private static Entity TryRetrieveLine(IOrganizationService reader, Guid lineId)
        {
            var query = new QueryExpression(LineTable) { ColumnSet = new ColumnSet("vn_opportunity", "statecode"), TopCount = 1 };
            query.Criteria.AddCondition("vn_opportunitylineid", ConditionOperator.Equal, lineId);
            return reader.RetrieveMultiple(query).Entities.FirstOrDefault();
        }

        private static void WriteOutput(PluginExecutionContext context, Guid lineId, decimal total, bool wasAlreadyApplied)
        {
            var output = context.Context.OutputParameters;
            output["LineId"] = lineId;
            output["Total"] = total;
            output["WasAlreadyApplied"] = wasAlreadyApplied;
            output["CorrelationId"] = context.CorrelationId.ToString("D");
        }

        private static decimal Round2(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);

        private static decimal GetMoney(Entity entity, string attribute) =>
            entity.GetAttributeValue<Money>(attribute)?.Value ?? 0m;
    }
}
