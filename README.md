# VNEXT Internship CRM

A sales CRM built on Microsoft Power Platform for the **VNEXT Internship 2026**. Sales representatives work Leads, qualify them into Opportunities, build quotes from Products, and move each deal through a four-stage sales process. All business rules are enforced on the server, so they hold no matter how a record is changed: the app, the Web API, Excel import or a flow.

| | |
|---|---|
| Environment | `orgf853e839.crm4.dynamics.com` (development) |
| Solution | `VNEXTInternshipCRM` (unmanaged), publisher prefix `vn` |
| App | **VNEXT CRM** (model-driven) |
| Server logic | `VNEXTInternshipCRM.Plugins` (C#, .NET Framework 4.8) |
| Milestone | M3 complete (server logic). M4–M5 planned. |

## How it fits together

```mermaid
flowchart LR
    U[Sales Rep / Manager / Admin] --> APP[VNEXT CRM<br/>model-driven app]
    APP <--> DV[(Dataverse)]
    APP -- commands --> API[Custom APIs<br/>Qualify · Transition · Edit Line]
    API --> PL[C# plug-ins]
    PL <--> DV
    DV -- every write --> G[Guard plug-ins<br/>PL01 · PL02 · PL03]
    PL --> BPF[Opportunity Sales Process BPF]
```

- **Commands** (Qualify Lead, Advance / Won / Lost, Add / Remove Line) are Custom APIs. They validate, write and return a correlation id in one transaction.
- **Guards** run synchronously on every create, update, delete, assign and state change. They block anything that would bypass a command, such as creating an Opportunity by hand, editing the Total, or reopening a closed Lead.
- **Security roles** decide who can see what (Rep: own records, Manager: own business unit, Admin: everything). The plug-ins check the same rules again, so they can't be bypassed with an API call.

Details: [docs/architecture.md](docs/architecture.md) and [docs/m3-server-logic.md](docs/m3-server-logic.md).

## What's implemented

| Area | Components |
|---|---|
| Data model (M1) | Lead, Account, Contact, Product, Opportunity, Opportunity Line, Approval Request, Task / Phone Call; choices, keys, money and date behaviors |
| Security (M2) | Sales Representative, Sales Manager and Sales Administrator roles; business units Sales A / Sales B |
| App and UX | VNEXT CRM app, site map icons, header logo and theme, forms, views ("Closed Deals This Quarter", etc.) |
| Server logic (M3) | `vn_QualifyLead` (EXT10), `vn_TransitionOpportunity` (EXT11), `vn_EditOpportunityLine` (EXT12), guards PL01–PL03, internal writer for BPF records |
| Command buttons (M3) | Qualify, Advance Stage, Mark Won, Mark Lost, Add Line, Remove Line, with input dialogs (`src/WebResources/`) |
| Planned | Deal approval `vn_ManageDealApproval` (EXT13, M5), Power Automate, Copilot Studio, Power BI, PCF |

## Repository layout

```text
VNEXTInternshipCRM/
├── docs/                    Project documentation (start here)
├── src/
│   ├── Dataverse/           Unpacked solution (export + unpack)
│   ├── WebResources/vn_/    Command script and dialog page
│   └── Plugins/
│       └── VNEXTInternshipCRM.Plugins/
│           ├── Lead/            EXT10 Qualify Lead
│           ├── Opportunity/     EXT11 Transition, EXT12 Edit Line
│           ├── Guards/          PL01 master data, PL02 sales, PL03 activities
│           ├── Common/          Constants, context, services, validation
│           └── Infrastructure/  CrmPluginBase (tracing, error contract)
└── exports/, data/, tests/  Solution exports, synthetic data, test assets
```

## Build and deploy (short version)

```powershell
dotnet build src/Plugins/VNEXTInternshipCRM.Plugins -c Release
pac auth create --environment https://orgf853e839.crm4.dynamics.com
# Update the existing assembly in place (keep AssemblyVersion 1.0.0.0):
#   Plug-in Registration Tool → Update → bin/Release/net48/VNEXTInternshipCRM.Plugins.dll
pac solution export --name VNEXTInternshipCRM --path exports/VNEXTInternshipCRM.zip --managed false --overwrite
pac solution unpack --zipfile exports/VNEXTInternshipCRM.zip --folder src/Dataverse/VNEXTInternshipCRM --packagetype Unmanaged --allowDelete true --allowWrite true
```

The full procedure, the step registrations and the deployment log are in [docs/DEPLOYMENTS.md](docs/DEPLOYMENTS.md).

## Documentation

| Document | What it covers |
|---|---|
| [architecture.md](docs/architecture.md) | Components, data flow, security model, design decisions |
| [m1-dataverse-foundation.md](docs/m1-dataverse-foundation.md) | Tables, columns, relationships (M1) |
| [m2-security-configuration.md](docs/m2-security-configuration.md) | Roles, business units, test users (M2) |
| [m3-server-logic.md](docs/m3-server-logic.md) | Custom APIs, guards, error codes, registrations, test results (M3) |
| [DEPLOYMENTS.md](docs/DEPLOYMENTS.md) | Build, deploy, post-deploy checks, deployment log |
| [environment-readiness.md](docs/environment-readiness.md) | Tooling and environment set-up |
| [synthetic-data-policy.md](docs/synthetic-data-policy.md) | Rules for test data |

## Security

- Never commit credentials, tokens or connection strings. The strong-name key (`.snk`) only signs the assembly; it is not a secret for Dataverse access.
- Use synthetic data only (see the policy). Test records are prefixed `TEST`.
- Plug-ins run as the calling user. Elevated access is limited to read-only configuration checks and to a dedicated **internal writer** user for BPF records. See [architecture.md § Security](docs/architecture.md#security-model).
- Before production, replace the development value of `vn_InternalWriterUserId` with a dedicated least-privilege application user.

## Status

M3 server logic is deployed and tested in the development environment (December 2026). The test matrix and the known gaps are in [m3-server-logic.md](docs/m3-server-logic.md#test-results).
