using Microsoft.Xrm.Sdk;
using VNEXTInternshipCRM.Plugins.Common.Constants;
using VNEXTInternshipCRM.Plugins.Common.Exceptions;

namespace VNEXTInternshipCRM.Plugins.Common.Validation
{
    /// <summary>BR03 readiness predicates for qualifying a Lead.</summary>
    public static class LeadQualificationValidator
    {
        public static void Validate(Entity lead)
        {
            if (lead == null || lead.LogicalName != "vn_lead")
                throw CrmPluginException.Create("CRM001", "The requested Lead could not be found.");

            int state = lead.GetAttributeValue<OptionSetValue>("statecode")?.Value ?? -1;
            int status = lead.GetAttributeValue<OptionSetValue>("statuscode")?.Value ?? -1;

            if (state != LeadStatus.StateActive)
                throw CrmPluginException.Create("CRM005", "Only an active Lead can be qualified.");

            if (status != LeadStatus.Contacted)
                throw CrmPluginException.Create("CRM002", "Mark the Lead as Contacted before qualifying it.");

            RequireText(lead, "vn_companyname", "Company Name");
            RequireText(lead, "vn_lastname", "Last Name");
            RequireText(lead, "vn_need", "Need");
            RequireText(lead, "vn_nextstep", "Next Step");

            if (!lead.Contains("vn_nextfollowupdate") || lead["vn_nextfollowupdate"] == null)
                throw CrmPluginException.Create("CRM002", "Next Follow-up Date is required for qualification.");

            string email = lead.GetAttributeValue<string>("vn_email");
            string phone = lead.GetAttributeValue<string>("vn_phone");

            if (string.IsNullOrWhiteSpace(email) && string.IsNullOrWhiteSpace(phone))
                throw CrmPluginException.Create("CRM002", "Email or Phone is required for qualification.");

            if (!string.IsNullOrWhiteSpace(email) && !ContactPointValidator.IsValidEmail(email))
                throw CrmPluginException.Create("CRM002", "The Lead email address is not valid.");

            if (!string.IsNullOrWhiteSpace(phone) && !ContactPointValidator.IsValidPhone(phone))
                throw CrmPluginException.Create("CRM002", "The Lead phone number is not valid.");

            Money budget = lead.GetAttributeValue<Money>("vn_budget");
            if (budget != null && budget.Value < 0)
                throw CrmPluginException.Create("CRM002", "Budget cannot be negative.");
        }

        private static void RequireText(Entity entity, string attribute, string label)
        {
            if (string.IsNullOrWhiteSpace(entity.GetAttributeValue<string>(attribute)))
                throw CrmPluginException.Create("CRM002", label + " is required for qualification.");
        }
    }
}
