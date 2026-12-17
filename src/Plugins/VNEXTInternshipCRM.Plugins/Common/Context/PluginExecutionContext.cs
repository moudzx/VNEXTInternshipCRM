using System;
using Microsoft.Xrm.Sdk;
using VNEXTInternshipCRM.Plugins.Common.Services;

namespace VNEXTInternshipCRM.Plugins.Common.Context
{
    /// <summary>
    /// Wraps the Dataverse plug-in context and exposes the three service identities used by the
    /// CRM server logic, each with a single, documented purpose.
    /// </summary>
    public sealed class PluginExecutionContext
    {
        private IOrganizationService _systemReader;
        private IOrganizationService _internalWriter;

        public IPluginExecutionContext Context { get; }

        /// <summary>
        /// The real initiating user's service. All business reads and writes use it, so
        /// Dataverse row-level security always applies to the actual caller.
        /// </summary>
        public IOrganizationService Service { get; }

        public IOrganizationServiceFactory ServiceFactory { get; }

        public ITracingService Tracing { get; }

        public Guid InitiatingUserId => Context.InitiatingUserId;

        public Guid CorrelationId => Context.CorrelationId;

        public bool IsInTransaction => Context.IsInTransaction;

        /// <summary>
        /// Read-only integrity lookups (roles, users, configuration, cross-record checks the caller
        /// might not be able to see, such as "is this Product used by any Line"). Never used to write.
        /// </summary>
        public IOrganizationService SystemReader =>
            _systemReader ?? (_systemReader = ServiceFactory.CreateOrganizationService(null));

        /// <summary>
        /// The configured least-privilege internal writer (vn_InternalWriterUserId) for narrowly
        /// scoped nested writes to the BPF instance and Approval Request. Resolve it only after the
        /// initiating caller has been authorized.
        /// </summary>
        public IOrganizationService InternalWriter =>
            _internalWriter ?? (_internalWriter = InternalWriterService.Create(ServiceFactory));

        public PluginExecutionContext(ILocalPluginContext localContext)
        {
            if (localContext == null)
                throw new ArgumentNullException(nameof(localContext));

            Context = localContext.PluginExecutionContext;
            Service = localContext.InitiatingUserService;
            ServiceFactory = localContext.OrgSvcFactory;
            Tracing = localContext.TracingService;

            if (Context == null)
                throw new InvalidPluginExecutionException("Dataverse execution context is unavailable.");
            if (Service == null)
                throw new InvalidPluginExecutionException("Initiating user service is unavailable.");
            if (ServiceFactory == null)
                throw new InvalidPluginExecutionException("Organization service factory is unavailable.");
            if (Tracing == null)
                throw new InvalidPluginExecutionException("Tracing service is unavailable.");
        }

        /// <summary>Protected mutations require a synchronous transactional pipeline.</summary>
        public void RequireTransaction()
        {
            if (!IsInTransaction)
                throw new InvalidPluginExecutionException(
                    "This operation must execute inside a synchronous Dataverse transaction.");
        }
    }
}
