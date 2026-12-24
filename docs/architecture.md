# VNEXT Internship CRM: Architecture

## 1. Overview

The CRM is a model-driven Power App on Microsoft Dataverse. Dataverse holds the data, the security model and all business logic. The app only presents forms and calls commands. Anything an app can do, the Web API can also do, so every rule lives on the server.

```mermaid
flowchart TD
    U[Sales Representatives, Managers, Administrators]
    APP[VNEXT CRM<br/>model-driven app<br/>command buttons + dialogs]
    DV[(Microsoft Dataverse)]
    API[Custom APIs<br/>EXT10 · EXT11 · EXT12 · EXT13]
    GUARD[Guard plug-ins<br/>PL01 · PL02 · PL03]
    FLOW[Power Automate<br/>WF00 · WF01 · WF02 · WF04]
    AGENT[Copilot Studio*]
    BI[Power BI*]

    U --> APP
    APP <--> DV
    APP --> API
    API <--> DV
    DV --> GUARD
    FLOW <--> DV
    FLOW -- manager's decision --> API
    AGENT --> API
    BI --> DV
```

`*` planned (M6–M7).

## 2. Two kinds of server logic

| Kind | Where | Purpose |
|---|---|---|
| **Commands** | Custom APIs bound to a record, each backed by one plug-in | Do a business operation completely, or not at all: validate, write several records, update the BPF, return ids and a correlation id |
| **Guards** | Synchronous PreOperation steps on each table | Allow ordinary edits, block anything that would bypass a command or break a rule |

A command's own writes pass through the guards too. The guards recognize them by looking at the platform's execution chain (`ParentContext`): the write is allowed when a parent context is the expected Custom API, bound to the same record and started by the same user. A caller can't fake that chain. Shared variables, tags and `Depth` are deliberately **not** used as proof, because a caller can set or influence them.

```mermaid
sequenceDiagram
    participant App
    participant API as vn_EditOpportunityLine
    participant G as SalesGuardPlugin (PL02)
    participant DV as Dataverse
    App->>API: Add line (RowVersion, LineId, Product, Qty, Discount)
    API->>API: authorize caller, validate inputs
    API->>DV: Update Opportunity (IfRowVersionMatches) – latch
    DV->>G: PreOperation Update
    G-->>DV: allowed (parent = EXT12, same record, same user)
    API->>DV: Create Opportunity Line
    DV->>G: PreOperation Create
    G-->>DV: allowed
    API->>DV: Update Total, Max Discount, Last Progress
    API-->>App: LineId, Total, WasAlreadyApplied, CorrelationId
    App->>DV: Create Opportunity Line directly
    DV->>G: PreOperation Create
    G-->>App: CRM010 – use Add Line
```

## 3. Components

### 3.1 Custom APIs

| API | Bound to | Plug-in | What it does |
|---|---|---|---|
| `vn_QualifyLead` (EXT10) | Lead | `QualifyLeadPlugin` | Creates or reuses the Account and Contact, creates the Opportunity and its BPF, closes the Lead as Qualified and links it. Safe to repeat. |
| `vn_TransitionOpportunity` (EXT11) | Opportunity | `TransitionOpportunityPlugin` | Advance one stage, Won (from Close only), Lost. Checks readiness and approval, keeps stage, probability and BPF in step. |
| `vn_EditOpportunityLine` (EXT12) | Opportunity | `EditOpportunityLinePlugin` | Add or remove a line; recalculates Total and Max Discount, invalidates a pending or approved approval. Safe to repeat. |
| `vn_ManageDealApproval` (EXT13) | Opportunity | `ManageDealApprovalPlugin` | Submit a deal to the owner's manager, record the manager's real decision, cancel a Pending request. |

Parameters, responses and rules are in [m3-server-logic.md](m3-server-logic.md); EXT13 is in [m5-automation-approvals.md](m5-automation-approvals.md).

### 3.2 Guard plug-ins

| Guard | Tables | Main rules |
|---|---|---|
| `MasterDataValidationPlugin` (PL01) | Account, Contact, Product | Contact needs an Account and valid email/phone; Primary Contact belongs to the Account; an Account with Contacts can't be deleted; SKU format and uniqueness rules; price cap in USD; nothing in use is deactivated or deleted |
| `SalesGuardPlugin` (PL02) | Lead, Opportunity, Opportunity Line, Approval Request, Opportunity Sales Process (BPF) | Lead lifecycle (New → Contacted → Qualified/Disqualified); system-maintained fields are read-only; Opportunities and Lines change only through commands; no deletes or ownership changes |
| `ActivityHistoryPlugin` (PL03) | Task, Phone Call, Email | Completed or cancelled activities are frozen; Regarding must be a CRM record; date and participant rules; no email to Do Not Contact; a completed Phone Call or sent Email moves its New Lead to Contacted |

### 3.3 Code structure

```text
VNEXTInternshipCRM.Plugins/
├── Infrastructure/CrmPluginBase.cs     tracing, CRMxxx error contract, correlation id
├── Common/
│   ├── Constants/CrmConstants.cs       status values, stages, fixed limits, role, API and environment variable names
│   ├── Context/PluginExecutionContext.cs   caller service, SystemReader, InternalWriter
│   ├── Services/                       Authorization, ProtectedOperationScope, InternalWriter, BPF, Currency, PolicySettings, Dataverse helpers
│   └── Validation/                     contact points, row versions, lead qualification, argument checks
├── Guards/                             GuardRequest + PL01, PL02, PL03
├── Lead/QualifyLeadPlugin.cs
└── Opportunity/                        TransitionOpportunityPlugin, EditOpportunityLinePlugin, ManageDealApprovalPlugin
```

### 3.4 Money and policy values

The base currency is **US Dollar**; records keep their own currency (for example LBP deals). Every money limit is compared in USD: `CurrencyService` converts with the currency's exchange rate (`base = amount / rate`). The approval amount, approval discount and maximum discount come from the environment variables `vn_ApprovalAmount`, `vn_ApprovalDiscount` and `vn_MaxDiscount`, read by `PolicySettings` (invariant culture; a missing value fails with CRM009). `vn_StaleDays` (at-risk deals) is shown on the Welcome page; `vn_EscalationDays` is used by WF02. Details: [m4-ux-policy-updates.md](m4-ux-policy-updates.md).

### 3.5 Deal Health PCF

A read-only virtual (React) control on the Opportunity form. It gets six columns from the form (Last Progress On, Expected Close Date, Next Follow-up Date, Stage, Status, Next Step), applies the BR30 rules in the browser, and shows the result. It makes no Web API calls and has no outputs, so it can never be a second source of business logic or change data: the server-side guards stay the only authority. It sees only records the user can already open, because it reads values from the user's own form.

### 3.6 Sales Rep Workbench

A hosted code app (React, TypeScript) with a Today and a Qualify screen. It reads Dataverse through generated services as the signed-in user, edits only a Lead's Next Step and Next Follow-up Date, and qualifies through the same `vn_QualifyLead` Custom API as the model-driven app. See [m4-code-app-workbench.md](m4-code-app-workbench.md).

### 3.7 Flows and approval

WF00 sends notifications, WF01 creates the follow-up Task, WF02 sends daily reminders, and WF04 asks the manager and passes the answer to EXT13. The flows hold no business rules: EXT13 checks the answer against the Approvals tables before saving it. See [m5-automation-approvals.md](m5-automation-approvals.md).

## 4. Security model

### 4.1 Roles and record access

Privileges follow SRS §6.1 and are listed in [m2-security-configuration.md](m2-security-configuration.md). In short:

| Role | Scope |
|---|---|
| Sales Representative | Own Leads, Opportunities and Activities; reads all Contacts and Products; creates and edits own Contacts |
| Sales Manager | Records in their own business unit (Sales A or Sales B) |
| Sales Administrator | Organization-wide; maintains Products; can run Opportunity commands for any owner |

Sales A and Sales B can't see each other's Leads or Opportunities. This was tested in M3: Rep A2 and Manager B both got "no write access" on Rep A1's Opportunity.

The plug-ins repeat these checks in `AuthorizationService` (Rep: owner only; Manager: same business unit; Admin: allowed for Opportunity commands), so a direct API call gets the same answer as the app.

### 4.2 Which identity does what

| Identity | Used for | Why |
|---|---|---|
| **Calling user** (`context.Service`) | Every business read and write | Dataverse enforces the caller's own privileges and record access |
| **SYSTEM, read-only** (`context.SystemReader`) | Configuration reads (environment variable), role lookups, integrity checks such as "is this Product used by an open Opportunity?" or "does this LineId already belong to another Opportunity?" | The caller may not be able to see the record needed for the check. Only booleans and ids are used; nothing is returned to the caller. |
| **Internal writer** (`context.InternalWriter`) | Creating and updating Opportunity Sales Process (BPF) records; creating, deciding, cancelling and superseding approval requests | Users have no direct write access to these records, so they can't edit them by hand. The writer is the application user **VNEXT CRM Internal Writer**, whose id is stored in the environment variable `vn_InternalWriterUserId`. It is not SYSTEM. |
| **Automation Worker** (application user) | The flows' Dataverse connection; the only caller allowed to record an approval decision | Its role holds only what the flows need, and it cannot submit, cancel or approve. Its id is in `vn_AutomationWorkerId`. |

The writer's only role, **VNEXT Internal Writer**, grants organization-level create/read/write/append/append to (and assign) on Approval Request, create/read/write/append/append to on Opportunity Sales Process, read/write/append/append to on Opportunity, read on Process, User and Currency, and Append To on Process, User and Currency (each BPF record links to the process definition). It has no delete, share, import or customization rights.

### 4.3 Error contract

Every rejection is an `InvalidPluginExecutionException` with the message `CRMxxx: readable text (Correlation: <guid>)`. Platform faults are mapped as follows:

- Row-version conflicts become CRM021.
- Access-denied faults become CRM013.
- Anything else becomes a generic CRM000.

The original platform message, which can name records or users in other business units, is written only to the plug-in trace log. The full code list is in [m3-server-logic.md § Error codes](m3-server-logic.md#error-codes).

## 5. Design decisions

| Decision | Reason |
|---|---|
| Commands are Custom APIs, not form scripts | One transaction, the same rules for every client, and they can be called later from Power Automate and Copilot Studio |
| Guards are PreOperation, synchronous | Reject before anything is saved; can fix up the incoming record (trim, stamp dates) |
| Optimistic concurrency with `ExpectedRowVersion` plus `IfRowVersionMatches` | Two people editing the same deal can't overwrite each other silently; the loser gets CRM021 and refreshes |
| Idempotent commands (`WasAlreadyQualified`, `WasAlreadyApplied`) | A retry after a timeout doesn't create a duplicate Opportunity or Line |
| Client-generated `LineId` for EXT12 | Makes Add safe to repeat. The id is checked so that it can't be reused on another Opportunity. |
| Status reason values follow the environment, not the SRS | The values were created before the SRS numbers were fixed. Changing them would mean recreating the choice columns. `CrmConstants` is the single source of truth. See [m3-server-logic.md § Status values](m3-server-logic.md#status-values). |
| Fiscal year = calendar year, quarterly periods | Lets the "Closed Deals This Quarter" view use the `this-fiscal-period` operator |
| Base currency USD; limits compared in base currency | The SRS states limits "in base currency"; one rule for deals in any currency |
| Policy values in environment variables | SRS §1; can be changed per environment without a rebuild, and the Welcome page shows the same numbers the plug-ins use |
| Account delete blocked by PL01 | The native Account → Contact delete cascade is locked by the platform; the guard enforces the SRS "Restrict unsafe delete" |

## 6. Implementation status

| Component | Status |
|---|---|
| Data model, roles, app, forms, views | Done (M1–M2) |
| EXT10 Qualify Lead | Deployed and tested |
| EXT11 Transition Opportunity | Deployed and tested (Advance, Won, Lost; Won with a real approval tested in M5) |
| Command buttons and dialogs | Deployed; tested up to the server call |
| EXT12 Edit Opportunity Line | Deployed and tested |
| PL01 / PL02 / PL03 guards (60 steps) | Deployed and tested |
| EXT13 Deal approval and Submit/Cancel commands | Deployed; real approval tested, rejection and late answer pending; see [m5-automation-approvals.md](m5-automation-approvals.md) |
| Flows WF00, WF01, WF02, WF04 | On; first scheduled WF02 run on 25 December |
| Welcome page, dashboards in navigation, Do Not Contact banner | Deployed (21–22 Dec) |
| Least-privilege internal writer (application user) | Deployed and tested (Advance Stage) |
| Deal Health PCF (`VNEXT.DealHealthPanel`) | Deployed on the Opportunity form (M4 Part 1); see [m4-pcf-deal-health.md](m4-pcf-deal-health.md) |
| Sales Rep Workbench code app | Published and shared with the reps (M4 Part 2); one Rep A1 test pending; see [m4-code-app-workbench.md](m4-code-app-workbench.md) |
| Copilot Studio, Power BI | Planned |
