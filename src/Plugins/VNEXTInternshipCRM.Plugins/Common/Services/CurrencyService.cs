using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using VNEXTInternshipCRM.Plugins.Common.Exceptions;

namespace VNEXTInternshipCRM.Plugins.Common.Services
{
    /// <summary>
    /// Converts money between a record's own (transaction) currency and the organization base currency.
    /// Dataverse stores each currency's exchange rate as "units of this currency per 1 unit of base currency",
    /// so: base amount = amount / rate, and amount in currency B = amount in A / rateA * rateB.
    /// Policy limits (approval amount, price and total caps) are defined in the base currency (USD),
    /// so every rule converts to base before comparing.
    /// </summary>
    public static class CurrencyService
    {
        /// <summary>Exchange rate of the given currency; 1 when no currency is set (the base currency applies).</summary>
        public static decimal GetRate(IOrganizationService reader, EntityReference currency)
        {
            if (currency == null) return 1m;

            Entity record = reader.Retrieve("transactioncurrency", currency.Id, new ColumnSet("exchangerate"));
            decimal? rate = record.GetAttributeValue<decimal?>("exchangerate");
            if (!rate.HasValue || rate.Value <= 0m)
                throw CrmPluginException.Create("CRM009", "The record's currency has no valid exchange rate.");
            return rate.Value;
        }

        /// <summary>Amount expressed in the base currency.</summary>
        public static decimal ToBase(decimal amount, decimal rate) => amount / rate;

        /// <summary>Converts an amount between two currencies given their exchange rates.</summary>
        public static decimal Convert(decimal amount, decimal fromRate, decimal toRate) =>
            fromRate == toRate ? amount : amount / fromRate * toRate;

        public static bool SameCurrency(EntityReference a, EntityReference b) =>
            (a == null && b == null) || (a != null && b != null && a.Id == b.Id);
    }
}
