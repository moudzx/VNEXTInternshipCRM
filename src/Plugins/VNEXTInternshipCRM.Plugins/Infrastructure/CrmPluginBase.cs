using System;
using System.ServiceModel;
using Microsoft.Xrm.Sdk;
using VNEXTInternshipCRM.Plugins.Common.Context;

namespace VNEXTInternshipCRM.Plugins.Infrastructure
{
    /// <summary>
    /// Base class for every CRM plug-in. Adds tracing and the §6.3 error contract:
    /// readable CRMxxx messages with a correlation id, never a stack trace or another BU's data.
    /// </summary>
    public abstract class CrmPluginBase : PluginBase
    {
        // Dataverse fault code for a failed IfRowVersionMatches update.
        private const int ConcurrencyVersionMismatch = unchecked((int)0x80060882);

        protected CrmPluginBase(Type pluginType) : base(pluginType) { }

        protected override void ExecuteDataversePlugin(ILocalPluginContext localContext)
        {
            if (localContext == null) throw new ArgumentNullException(nameof(localContext));

            var context = new PluginExecutionContext(localContext);
            string correlation = context.CorrelationId.ToString("D");

            context.Tracing.Trace("Executing {0}. Message: {1}/{2}. Stage: {3}. Depth: {4}. CorrelationId: {5}. InitiatingUser: {6}.",
                PluginClassName, context.Context.MessageName, context.Context.PrimaryEntityName,
                context.Context.Stage, context.Context.Depth, correlation, context.InitiatingUserId);

            try
            {
                Execute(context);
            }
            catch (InvalidPluginExecutionException ex)
            {
                context.Tracing.Trace("Rejected: {0}", ex.Message);
                throw WithCorrelation(ex.Message, correlation);
            }
            catch (FaultException<OrganizationServiceFault> ex)
            {
                context.Tracing.Trace("Dataverse fault {0}: {1}", ex.Detail?.ErrorCode, ex.Message);
                if (ex.Detail != null && ex.Detail.ErrorCode == ConcurrencyVersionMismatch)
                    throw WithCorrelation("CRM021: The record changed while this command was running. Refresh it before retrying.", correlation);
                if (ex.Detail != null && IsAccessDenied(ex.Detail.ErrorCode))
                    throw WithCorrelation("CRM013: You do not have permission to perform this operation.", correlation);
                // Platform messages can name records or users; keep them in the trace log only.
                throw WithCorrelation(ex.Message.StartsWith("CRM") ? ex.Message : "CRM000: The operation could not be completed.", correlation);
            }
        }

        // 0x80040220 = privilege missing, 0x80048306 = no access to that record, 0x80042F09 = privilege denied.
        private static bool IsAccessDenied(int code) =>
            code == unchecked((int)0x80040220) || code == unchecked((int)0x80048306) || code == unchecked((int)0x80042F09);

        private static InvalidPluginExecutionException WithCorrelation(string message, string correlation)
        {
            if (message != null && message.Contains("Correlation:"))
                return new InvalidPluginExecutionException(message);
            return new InvalidPluginExecutionException(message + " (Correlation: " + correlation + ")");
        }

        protected abstract void Execute(PluginExecutionContext context);
    }
}
