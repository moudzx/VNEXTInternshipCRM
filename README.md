# VNEXT Internship CRM

A sales CRM built on Microsoft Power Platform for the **VNEXT Internship 2026**. Sales representatives work Leads, qualify them into Opportunities, build quotes from Products, and move each deal through a four-stage sales process. All business rules are enforced on the server, so they hold no matter how a record is changed: the app, the Web API, Excel import or a flow.

| | |
|---|---|
| Environment | `moss.crm4.dynamics.com` (development, Managed Environment) |
| Solution | `VNEXTInternshipCRM` (unmanaged), publisher prefix `vn` |
| App | **VNEXT CRM** (model-driven) |
| Server logic | `VNEXTInternshipCRM.Plugins` (C#, .NET Framework 4.8) |
| Code component | `VNEXT.DealHealthPanel` (PCF, React + Fluent UI v9) |
| Code app | **Sales Rep Workbench** (React + TypeScript, hosted in Power Apps) |
| Base currency | US Dollar (LBP converted at 89,500 per USD); policy limits are in USD |
| Milestone | M3 complete. M4 built: Deal Health PCF, UX/policy updates and the Sales Rep Workbench code app; one Rep A1 test is pending. M5 built: four flows and deal approval; the rejection and late-answer tests are pending. M6–M8 planned. |

## How it fits together

```mermaid
flowchart LR
    U[Sales Rep / Manager / Admin] --> APP[VNEXT CRM<br/>model-driven app]
    APP <--> DV[(Dataverse)]
    U --> WB[Sales Rep Workbench<br/>code app]
    WB <--> DV
    WB -- Qualify --> API
    APP -- commands --> API[Custom APIs<br/>Qualify · Transition · Edit Line · Approval]
    API --> PL[C# plug-ins]
    PL <--> DV
    DV -- every write --> G[Guard plug-ins<br/>PL01 · PL02 · PL03]
    PL --> BPF[Opportunity Sales Process BPF]
    APP --> PCF[Deal Health Panel<br/>read-only PCF]
    DV --> FL[Power Automate<br/>WF00 · WF01 · WF02 · WF04]
    FL -- manager's decision --> API
```

- **Commands** (Qualify Lead, Advance / Won / Lost, Add / Remove Line, Submit / Cancel Approval) are Custom APIs. They validate, write and return a correlation id in one transaction.
- **Guards** run synchronously on every create, update, delete, assign and state change. They block anything that would bypass a command, such as creating an Opportunity by hand, editing the Total, or reopening a closed Lead.
- **Deal Health Panel** is a read-only PCF on the Opportunity form. It explains whether an open deal is Healthy, At Risk (with every reason), Closed or missing data (BR30). It never writes data.
- **Security roles** decide who can see what (Rep: own records, Manager: own business unit, Admin: everything). The plug-ins check the same rules again, so they can't be bypassed with an API call.

Details: [docs/architecture.md](docs/architecture.md), [docs/m3-server-logic.md](docs/m3-server-logic.md), [docs/m4-pcf-deal-health.md](docs/m4-pcf-deal-health.md), [docs/m4-ux-policy-updates.md](docs/m4-ux-policy-updates.md), [docs/m4-code-app-workbench.md](docs/m4-code-app-workbench.md) and [docs/m5-automation-approvals.md](docs/m5-automation-approvals.md).

## What's implemented

| Area | Components |
|---|---|
| Data model (M1) | Lead, Account, Contact, Product, Opportunity, Opportunity Line, Approval Request, Task / Phone Call / Email; choices, keys, money and date behaviors |
| Security (M2) | Sales Representative, Sales Manager and Sales Administrator roles; business units Sales A / Sales B |
| App and UX | VNEXT CRM app with a Welcome home page and tutorial, Rep Workspace and Manager Overview dashboards (manager-only), site map icons, header logo and theme, forms, the 13 SRS views, Do Not Contact banner on Contact, Lead **Disqualify** button (Deactivate/Activate hidden), Closed Amount hidden on Lost deals |
| Server logic (M3) | `vn_QualifyLead` (EXT10), `vn_TransitionOpportunity` (EXT11), `vn_EditOpportunityLine` (EXT12), guards PL01–PL03 (60 steps), automatic Mark Contacted after a completed Phone Call or sent Email, least-privilege internal writer for BPF and approval records |
| Policy | Environment variables `vn_ApprovalAmount`, `vn_ApprovalDiscount`, `vn_MaxDiscount`, `vn_StaleDays`, `vn_EscalationDays`; every money limit is compared in the base currency (USD) |
| Command buttons (M3) | Qualify, Advance Stage, Mark Won, Mark Lost, Add Line, Remove Line, with input dialogs (`src/WebResources/`) |
| Deal Health PCF (M4) | `VNEXT.DealHealthPanel` at the top of the Opportunity form: Healthy / At Risk / Closed / Data unavailable, with reasons and source dates (`src/PCF/`) |
| Sales Rep Workbench (M4) | Hosted code app with a Today screen (due Leads, Tasks, Calls, deals that need attention) and a Qualify screen that calls `vn_QualifyLead` (`src/CodeApps/`) |
| Automation (M5) | Flows WF00 Notify, WF01 follow-up Task, WF02 daily reminders and escalation, WF04 manager approval; in-app notifications |
| Deal approval (M5) | `vn_ManageDealApproval` (EXT13), **Submit for Approval** and **Cancel Approval** buttons, approval message on the Opportunity form |
| Planned | Copilot Studio (M6); Power BI (M7); release (M8) |

## Repository layout

```text
VNEXTInternshipCRM/
├── docs/                    Project documentation (start here)
├── src/
│   ├── Dataverse/           Unpacked solution (export + unpack)
│   ├── WebResources/vn_/    Command script, dialog page, Contact and Opportunity form scripts, Welcome page
│   ├── CodeApps/
│   │   └── SalesRepWorkbench/   Sales Rep Workbench code app (React, TypeScript)
│   ├── PCF/
│   │   └── DealHealthPanel/     Deal Health code component (React, Fluent UI v9)
│   └── Plugins/
│       └── VNEXTInternshipCRM.Plugins/
│           ├── Lead/            EXT10 Qualify Lead
│           ├── Opportunity/     EXT11 Transition, EXT12 Edit Line, EXT13 Approval
│           ├── Guards/          PL01 master data, PL02 sales, PL03 activities
│           ├── Common/          Constants, context, services, validation
│           └── Infrastructure/  CrmPluginBase (tracing, error contract)
└── exports/, data/, tests/  Solution exports, synthetic data, test assets
```

## Build and deploy (short version)

```powershell
dotnet build src/Plugins/VNEXTInternshipCRM.Plugins -c Release
pac auth create --environment https://moss.crm4.dynamics.com
# Update the existing assembly in place (keep AssemblyVersion 1.0.0.0):
#   Plug-in Registration Tool → Update → bin/Release/net48/VNEXTInternshipCRM.Plugins.dll
# Deal Health PCF (raise the manifest version first):
cd src/PCF/DealHealthPanel; npm run build; pac pcf push --publisher-prefix vn; cd ../../..
pac solution export --name VNEXTInternshipCRM --path exports/VNEXTInternshipCRM.zip --managed false --overwrite
pac solution unpack --zipfile exports/VNEXTInternshipCRM.zip --folder src/Dataverse/VNEXTInternshipCRM --packagetype Unmanaged --allowDelete true --allowWrite true
```

The full procedure, the step registrations and the deployment log are in [docs/deployment-guide.md](docs/deployment-guide.md).

## Documentation

| Document | What it covers |
|---|---|
| [architecture.md](docs/architecture.md) | Components, data flow, security model, design decisions |
| [m1-dataverse-foundation.md](docs/m1-dataverse-foundation.md) | Tables, columns, relationships (M1) |
| [m2-security-configuration.md](docs/m2-security-configuration.md) | Roles, business units, test users (M2) |
| [m3-server-logic.md](docs/m3-server-logic.md) | Custom APIs, guards, error codes, registrations, test results (M3) |
| [m4-pcf-deal-health.md](docs/m4-pcf-deal-health.md) | Deal Health PCF: rules, inputs, accessibility, build and deploy, problems solved (M4) |
| [m4-code-app-workbench.md](docs/m4-code-app-workbench.md) | Sales Rep Workbench: screens, code, security, publishing, test results (M4) |
| [m4-ux-policy-updates.md](docs/m4-ux-policy-updates.md) | Base currency USD, policy environment variables, BPF stages, views and dashboards, Welcome page, relationships, audit, internal writer, Disqualify command and guard fix (21–23 Dec) |
| [m5-automation-approvals.md](docs/m5-automation-approvals.md) | Flows, deal approval, accounts and connections, runbook, test results (M5) |
| [deployment-guide.md](docs/deployment-guide.md) | Build, deploy, post-deploy checks, deployment log |
| [environment-readiness.md](docs/environment-readiness.md) | Tooling and environment set-up |
| [synthetic-data-policy.md](docs/synthetic-data-policy.md) | Rules for test data |

## Security

- Never commit credentials, tokens or connection strings. The strong-name key (`.snk`) only signs the assembly; it is not a secret for Dataverse access.
- Use synthetic data only (see the policy). Test records are prefixed `TEST`.
- Plug-ins run as the calling user. Elevated access is limited to read-only configuration checks and to the **internal writer**, a least-privilege application user (role "VNEXT Internal Writer") used only for BPF and approval records. The flows run as a second application user, the **Automation Worker**, with its own role. See [architecture.md § Security](docs/architecture.md#4-security-model).

## Status

M3 server logic is deployed and tested in the development environment (December 2026). The test matrix and the known gaps are in [m3-server-logic.md](docs/m3-server-logic.md#test-results).

M4 Part 1, the Deal Health PCF, is deployed on the Opportunity form and checked on open and closed deals (20 December 2026).

On 21–23 December the base currency moved to USD, the policy values became environment variables, and the BPF, views, dashboards, navigation, relationships, audit and internal writer were aligned with the SRS. Leads got a Disqualify button, and a PL02 bug that blocked every disqualification was fixed; see [m4-ux-policy-updates.md](docs/m4-ux-policy-updates.md). The environment URL is now `moss.crm4.dynamics.com`. 

M4 Part 2, the Sales Rep Workbench, was published on 23 December 2026 and shared with Rep A1 and Rep A2. One rep test is still pending; see [m4-code-app-workbench.md](docs/m4-code-app-workbench.md#test-results-23-december-2026).

M5, the four flows and deal approval, was built on 24 December 2026. A real manager approval through to Won is tested. A real rejection, a late answer and the first scheduled WF02 run are pending; see [m5-automation-approvals.md](docs/m5-automation-approvals.md#test-results-24-december-2026).
