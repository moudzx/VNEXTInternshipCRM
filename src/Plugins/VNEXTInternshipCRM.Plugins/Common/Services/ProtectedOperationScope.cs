using System;
using Microsoft.Xrm.Sdk;

namespace VNEXTInternshipCRM.Plugins.Common.Services
{
    /// <summary>
    /// EXT03 — recognizes a nested write that belongs to one of the protected Custom API roots.
    ///
    /// A write is trusted only when the platform-provided execution chain (ParentContext, which a
    /// caller cannot author) contains the expected Custom API message, bound to the expected
    /// parent record, and started by the same initiating user. No caller-supplied shared
    /// variable, tag or Depth value is used as proof.
    /// </summary>
    public static class ProtectedOperationScope
    {
        /// <param name="context">The guard plug-in's execution context.</param>
        /// <param name="boundEntityId">The record the root API must be bound to, or Guid.Empty to accept any bound record.</param>
        /// <param name="apiNames">Allowed root Custom API unique names.</param>
        public static bool IsWithin(IPluginExecutionContext context, Guid boundEntityId, params string[] apiNames)
        {
            if (context == null || apiNames == null || apiNames.Length == 0) return false;

            IPluginExecutionContext current = context.ParentContext;
            while (current != null)
            {
                if (Array.IndexOf(apiNames, current.MessageName) >= 0 &&
                    current.InitiatingUserId == context.InitiatingUserId)
                {
                    if (boundEntityId == Guid.Empty) return true;
                    if (BoundId(current) == boundEntityId) return true;
                }
                current = current.ParentContext;
            }
            return false;
        }

        private static Guid BoundId(IPluginExecutionContext apiContext)
        {
            if (apiContext.InputParameters.Contains("Target") &&
                apiContext.InputParameters["Target"] is EntityReference target)
                return target.Id;
            // SetState / SetStateDynamicEntity carry the record as EntityMoniker.
            if (apiContext.InputParameters.Contains("EntityMoniker") &&
                apiContext.InputParameters["EntityMoniker"] is EntityReference moniker)
                return moniker.Id;
            return apiContext.PrimaryEntityId;
        }
    }
}
