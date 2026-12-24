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

        /// <summary>EXT13 Submit: Rep submits own deal; Manager submits a same-BU deal.</summary>
        public void ValidateApprovalSubmitter(Guid initiatingUserId, Entity opportunity)
        {
            ValidateSalesCaller(initiatingUserId,
                opportunity.GetAttributeValue<EntityReference>("ownerid"),
                "submit this deal for approval", allowAdministrator: false);
        }

        /// <summary>
        /// BR20/BR21: the person who may approve this owner's deals. Must be an enabled Sales Manager in the
        /// owner's Business Unit, and never the owner. Checked at Submit and again when the decision arrives.
        /// </summary>
        public void ValidateApprover(Guid approverId, Guid dealOwnerId)
        {
            if (approverId == dealOwnerId)
                throw CrmPluginException.Create("CRM013", "A deal owner cannot approve their own deal.");

            Entity approver = RetrieveUser(approverId);
            Entity owner = RetrieveUser(dealOwnerId);

            if (approver.GetAttributeValue<bool>("isdisabled"))
                throw CrmPluginException.Create("CRM013", "The deal owner's manager is disabled.");
            if (!HasRole(approverId, Roles.SalesManager))
                throw CrmPluginException.Create("CRM013", "The deal owner's manager does not have the Sales Manager role.");
            if (approver.GetAttributeValue<EntityReference>("businessunitid")?.Id !=
                owner.GetAttributeValue<EntityReference>("businessunitid")?.Id)
                throw CrmPluginException.Create("CRM013", "The deal owner's manager must be in the same Business Unit.");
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
