namespace VNEXTInternshipCRM.Plugins.Common.Constants
{
    /// <summary>
    /// Single source of truth for choice, status and policy values used by the server logic.
    ///
    /// IMPORTANT: Lead and Opportunity status reason values intentionally follow the values that
    /// exist in this environment (platform defaults 1/2 plus publisher-prefixed 12744xxxx values),
    /// not the integers listed in BRD/SRS §4.1. This deviation is documented in
    /// docs/m3-server-logic.md. If the environment is ever rebuilt with the specification values,
    /// change them here only.
    /// </summary>
    public static class LeadStatus
    {
        public const int StateActive = 0;
        public const int StateInactive = 1;

        public const int New = 1;                    // Active
        public const int Contacted = 127440001;      // Active
        public const int Qualified = 2;              // Inactive
        public const int Disqualified = 127440002;   // Inactive
    }

    public static class OpportunityStatus
    {
        public const int StateOpen = 0;
        public const int StateClosed = 1;

        public const int Open = 1;                   // Active
        public const int Won = 2;                    // Inactive
        public const int Lost = 127440001;           // Inactive
    }

    public static class OpportunityStage
    {
        public const int Qualify = 100000000;
        public const int Develop = 100000001;
        public const int Propose = 100000002;
        public const int Close = 100000003;

        public static int ProbabilityFor(int stage)
        {
            switch (stage)
            {
                case Qualify: return 10;
                case Develop: return 30;
                case Propose: return 60;
                case Close: return 90;
                default: return -1;
            }
        }
    }

    /// <summary>Platform status values of the native Phone Call and Email activities.</summary>
    public static class ActivityStatus
    {
        public const int StateCompleted = 1;

        public const int EmailReceived = 4;
        public const int EmailPendingSend = 6;
        public const int EmailSending = 7;
    }

    public static class DisqualificationReason
    {
        public const int NoFit = 100000000;
        public const int NoBudget = 100000001;
        public const int NoResponse = 100000002;
        public const int Duplicate = 100000003;

        public static bool IsValid(int value)
        {
            return value >= NoFit && value <= Duplicate;
        }
    }

    public static class LossReason
    {
        public static bool IsValid(int value)
        {
            return value >= 100000000 && value <= 100000005;
        }
    }

    public static class ApprovalResult
    {
        public const int Pending = 100000000;
        public const int Approved = 100000001;
        public const int Rejected = 100000002;
        public const int Superseded = 100000003;
        public const int Cancelled = 100000005;
    }

    public static class ContactMethod
    {
        public const int Email = 100000000;
        public const int Phone = 100000001;
    }

    public static class AccountType
    {
        public const int Prospect = 100000000;
    }

    /// <summary>
    /// Policy limits. Money limits are in the organization base currency (USD); the plug-ins convert
    /// each record's amount to base with CurrencyService before comparing.
    /// </summary>
    public static class Policy
    {
        // Approval amount, approval discount and max discount are environment variables: see PolicySettings.
        public const decimal MaxQuantity = 10000m;
        public const decimal MaxUnitPrice = 1000000m;
        public const decimal MaxTotal = 1000000000m;
    }

    public static class Roles
    {
        public const string SalesRepresentative = "Sales Representative";
        public const string SalesManager = "Sales Manager";
        public const string SalesAdministrator = "Sales Administrator";
    }

    /// <summary>Names of the four protected Custom API roots (EXT10–EXT13).</summary>
    public static class ApiNames
    {
        public const string QualifyLead = "vn_QualifyLead";
        public const string TransitionOpportunity = "vn_TransitionOpportunity";
        public const string EditOpportunityLine = "vn_EditOpportunityLine";
        public const string ManageDealApproval = "vn_ManageDealApproval";
    }

    public static class EnvironmentVariables
    {
        /// <summary>systemuserid of the least-privilege internal writer (SR03).</summary>
        public const string InternalWriterUserId = "vn_InternalWriterUserId";

        /// <summary>systemuserid of the flow account, the only caller allowed to record a decision (SR03).</summary>
        public const string AutomationWorkerId = "vn_AutomationWorkerId";

        /// <summary>SRS policy values (read by PolicySettings).</summary>
        public const string ApprovalAmount = "vn_ApprovalAmount";
        public const string ApprovalDiscount = "vn_ApprovalDiscount";
        public const string MaxDiscount = "vn_MaxDiscount";
        public const string StaleDays = "vn_StaleDays";
        public const string EscalationDays = "vn_EscalationDays";
    }
}
