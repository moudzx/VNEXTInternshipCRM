using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using VNEXTInternshipCRM.Plugins.Common.Constants;
using VNEXTInternshipCRM.Plugins.Common.Exceptions;

namespace VNEXTInternshipCRM.Plugins.Common.Services
{
    /// <summary>
    /// EXT04 — checks the real initiating user before any protected nested write.
    /// Dataverse record-level privileges are still enforced separately because every read and
    /// business write in the APIs runs with the initiating user's service.
    /// </summary>
    public sealed class AuthorizationService
    {
        private readonly IOrganizationService _service;

        public AuthorizationService(IOrganizationService service)
        {
            _service = service ?? throw new ArgumentNullException(nameof(service));
        }

        /// <summary>EXT10: Rep qualifies own Lead; Manager qualifies a same-BU Lead.</summary>
        public void ValidateLeadQualification(Guid initiatingUserId, Entity lead)
        {
            if (initiatingUserId == Guid.Empty || lead == null || lead.LogicalName != "vn_lead")
                throw CrmPluginException.Create("CRM013", "The initiating user or Lead is invalid.");

            ValidateSalesCaller(initiatingUserId,
                lead.GetAttributeValue<EntityReference>("ownerid"),
                "qualify this Lead", allowAdministrator: false);
        }

        /// <summary>
        /// EXT11/EXT12: Rep acts on own Opportunity; Manager on a same-BU Opportunity;
        /// Sales Administrator on any Opportunity it can access.
        /// </summary>
        public void ValidateOpportunityCaller(Guid initiatingUserId, Entity opportunity, string action)
        {
            ValidateSalesCaller(initiatingUserId,
                opportunity.GetAttributeValue<EntityReference>("ownerid"),
                action, allowAdministrator: true);
        }

        private void ValidateSalesCaller(Guid callerId, EntityReference ownerRef, string action, bool allowAdministrator)
        {
            if (ownerRef == null || ownerRef.LogicalName != "systemuser")
                throw CrmPluginException.Create("CRM013", "The record must be owned by an enabled sales user.");

            Entity caller = RetrieveUser(callerId);
            Entity owner = RetrieveUser(ownerRef.Id);

            if (caller.GetAttributeValue<bool>("isdisabled"))
                throw CrmPluginException.Create("CRM013", "Disabled users cannot " + action + ".");
            if (owner.GetAttributeValue<bool>("isdisabled"))
                throw CrmPluginException.Create("CRM013", "The record owner is disabled.");

            bool isRep = HasRole(callerId, Roles.SalesRepresentative);
            bool isManager = HasRole(callerId, Roles.SalesManager);
            bool isAdmin = allowAdministrator && HasRole(callerId, Roles.SalesAdministrator);

            if (!isRep && !isManager && !isAdmin)
                throw CrmPluginException.Create("CRM013", "You do not have a sales role that can " + action + ".");

            if (isAdmin) return;

            Guid callerBu = caller.GetAttributeValue<EntityReference>("businessunitid")?.Id ?? Guid.Empty;
            Guid ownerBu = owner.GetAttributeValue<EntityReference>("businessunitid")?.Id ?? Guid.Empty;

            if (callerBu == Guid.Empty || callerBu != ownerBu)
                throw CrmPluginException.Create("CRM013", "You can only " + action + " within your own Business Unit.");

            if (isRep && !isManager && ownerRef.Id != callerId)
                throw CrmPluginException.Create("CRM013", "A Sales Representative can only " + action + " for records they own.");
        }

        private Entity RetrieveUser(Guid userId)
        {
            try
            {
                return _service.Retrieve("systemuser", userId, new ColumnSet("businessunitid", "isdisabled"));
            }
            catch (Exception)
            {
                throw CrmPluginException.Create("CRM013", "The user could not be verified.");
            }
        }

        public bool HasRole(Guid userId, string roleName)
        {
            var query = new QueryExpression("role") { ColumnSet = new ColumnSet("name"), TopCount = 1 };
            LinkEntity userRoles = query.AddLink("systemuserroles", "roleid", "roleid", JoinOperator.Inner);
            userRoles.LinkCriteria.AddCondition("systemuserid", ConditionOperator.Equal, userId);
            query.Criteria.AddCondition("name", ConditionOperator.Equal, roleName);
            return _service.RetrieveMultiple(query).Entities.Count > 0;
        }
    }
}
