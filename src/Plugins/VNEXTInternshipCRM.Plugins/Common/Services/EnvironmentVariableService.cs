using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using VNEXTInternshipCRM.Plugins.Common.Exceptions;

namespace VNEXTInternshipCRM.Plugins.Common.Services
{
    /// <summary>Reads settings that identify a technical account. Only administrators can change them.</summary>
    public static class EnvironmentVariableService
    {
        /// <summary>The systemuserid stored in an environment variable. Fails with CRM013 when missing or invalid.</summary>
        /// <param name="label">What the account is, for the error message, for example "internal writer".</param>
        public static Guid ReadUserId(IOrganizationService reader, string schemaName, string label)
        {
            var query = new QueryExpression("environmentvariabledefinition")
            {
                ColumnSet = new ColumnSet("defaultvalue"),
                TopCount = 1
            };
            query.Criteria.AddCondition("schemaname", ConditionOperator.Equal, schemaName);

            LinkEntity values = query.AddLink("environmentvariablevalue",
                "environmentvariabledefinitionid", "environmentvariabledefinitionid", JoinOperator.LeftOuter);
            values.Columns = new ColumnSet("value");
            values.EntityAlias = "v";

            EntityCollection rows = reader.RetrieveMultiple(query);
            if (rows.Entities.Count == 0)
                throw CrmPluginException.Create("CRM013",
                    "The " + label + " is not configured (environment variable " + schemaName + ").");

            Entity row = rows.Entities[0];
            string raw = (row.GetAttributeValue<AliasedValue>("v.value")?.Value as string)
                         ?? row.GetAttributeValue<string>("defaultvalue");

            Guid id;
            if (string.IsNullOrWhiteSpace(raw) || !Guid.TryParse(raw.Trim(), out id) || id == Guid.Empty)
                throw CrmPluginException.Create("CRM013",
                    "The " + label + " configuration is invalid (environment variable " + schemaName + ").");

            return id;
        }
    }
}
