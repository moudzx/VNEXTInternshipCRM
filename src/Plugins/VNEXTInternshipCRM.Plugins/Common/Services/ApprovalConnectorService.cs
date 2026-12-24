using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace VNEXTInternshipCRM.Plugins.Common.Services
{
    /// <summary>
    /// BR21 — checks a decision against the response the Approvals connector itself stored in Dataverse.
    ///
    /// The flow's parameters are only a claim. The proof is a row in Approval Responses that is owned by the
    /// Manager, carries the same outcome, and belongs to an approval whose item link names this Request.
    /// WF04 must therefore put the Request's record link in the approval's Item link.
    /// </summary>
    public static class ApprovalConnectorService
    {
        public static bool HasResponse(IOrganizationService reader, Guid requestId, Guid responderId, string outcome)
        {
            var query = new QueryExpression("msdyn_flow_approvalresponse")
            {
                ColumnSet = new ColumnSet(false),
                TopCount = 1
            };
            query.Criteria.AddCondition("owninguser", ConditionOperator.Equal, responderId);
            query.Criteria.AddCondition("msdyn_flow_approvalresponse_response", ConditionOperator.Equal, outcome);

            LinkEntity approval = query.AddLink("msdyn_flow_approval",
                "msdyn_flow_approvalresponse_approval", "msdyn_flow_approvalid", JoinOperator.Inner);
            approval.LinkCriteria.AddCondition("msdyn_flow_approval_itemlink", ConditionOperator.Like,
                "%" + requestId.ToString("D") + "%");

            return reader.RetrieveMultiple(query).Entities.Count > 0;
        }
    }
}
