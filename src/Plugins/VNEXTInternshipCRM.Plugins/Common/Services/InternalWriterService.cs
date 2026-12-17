using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using VNEXTInternshipCRM.Plugins.Common.Constants;
using VNEXTInternshipCRM.Plugins.Common.Exceptions;

namespace VNEXTInternshipCRM.Plugins.Common.Services
{
    /// <summary>
    /// Resolves the configured least-privilege internal writer (SR03 / EXT03 / EXT04).
    ///
    /// The writer's systemuserid is read from the environment variable vn_InternalWriterUserId,
    /// which only platform administration can set. It is never taken from a request parameter.
    /// The returned service is used only for narrowly scoped nested writes (BPF instance,
    /// Approval Request) AFTER the root API has validated the real initiating caller.
    /// </summary>
    public static class InternalWriterService
    {
        public static IOrganizationService Create(IOrganizationServiceFactory factory)
        {
            if (factory == null) throw new ArgumentNullException(nameof(factory));

            // Configuration read only. The SYSTEM service is used to read the environment
            // variable and to verify the writer is enabled; it never performs a business write.
            IOrganizationService configReader = factory.CreateOrganizationService(null);

            Guid writerId = ReadWriterId(configReader);

            Entity writer;
            try
            {
                writer = configReader.Retrieve("systemuser", writerId, new ColumnSet("isdisabled"));
            }
            catch (Exception)
            {
                throw CrmPluginException.Create("CRM013",
                    "The configured internal writer could not be found. Contact your administrator.");
            }

            if (writer.GetAttributeValue<bool>("isdisabled"))
                throw CrmPluginException.Create("CRM013",
                    "The configured internal writer is disabled. Contact your administrator.");

            return factory.CreateOrganizationService(writerId);
        }

        private static Guid ReadWriterId(IOrganizationService service)
        {
            var query = new QueryExpression("environmentvariabledefinition")
            {
                ColumnSet = new ColumnSet("defaultvalue"),
                TopCount = 1
            };
            query.Criteria.AddCondition("schemaname", ConditionOperator.Equal,
                EnvironmentVariables.InternalWriterUserId);

            LinkEntity values = query.AddLink("environmentvariablevalue",
                "environmentvariabledefinitionid", "environmentvariabledefinitionid", JoinOperator.LeftOuter);
            values.Columns = new ColumnSet("value");
            values.EntityAlias = "v";

            EntityCollection rows = service.RetrieveMultiple(query);
            if (rows.Entities.Count == 0)
                throw CrmPluginException.Create("CRM013",
                    "The internal writer is not configured (environment variable " +
                    EnvironmentVariables.InternalWriterUserId + ").");

            Entity row = rows.Entities[0];
            string raw = (row.GetAttributeValue<AliasedValue>("v.value")?.Value as string)
                         ?? row.GetAttributeValue<string>("defaultvalue");

            Guid id;
            if (string.IsNullOrWhiteSpace(raw) || !Guid.TryParse(raw.Trim(), out id) || id == Guid.Empty)
                throw CrmPluginException.Create("CRM013",
                    "The internal writer configuration is invalid (environment variable " +
                    EnvironmentVariables.InternalWriterUserId + ").");

            return id;
        }
    }
}
