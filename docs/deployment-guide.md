# VNEXT Internship CRM: Deployment Guide

## 1. What gets deployed

| Item | Value |
|---|---|
| Solution | `VNEXTInternshipCRM` (unmanaged, development), publisher prefix `vn` |
| Environment | `https://moss.crm4.dynamics.com` (renamed from `orgf853e839` on 22 Dec 2026) |
| Base currency | US Dollar; LBP at 89,500 per USD |
| App | VNEXT CRM |
| Plug-in assembly | `VNEXTInternshipCRM.Plugins`, AssemblyVersion **1.0.0.0**, signed, sandbox |
| Custom APIs | `vn_QualifyLead`, `vn_TransitionOpportunity`, `vn_EditOpportunityLine`, `vn_ManageDealApproval` |
| Flows | WF00-Notify, WF01-Post-qualification follow-up, WF02-Daily reminders, WF04-Commercial approval; see [m5-automation-approvals.md](m5-automation-approvals.md) |
| Connection references | `vn_VNEXTDataverseWorker` (Dataverse, service principal), `vn_VNEXTApprovals` (Approvals) |
| Steps | 60 synchronous guard steps (`VNEXT PL01/PL02/PL03 …`), listed in [m3-server-logic.md](m3-server-logic.md#registrations) |
| Environment variables | `vn_InternalWriterUserId`, `vn_AutomationWorkerId`, `vn_ApprovalAmount` (50000), `vn_ApprovalDiscount` (10), `vn_MaxDiscount` (30), `vn_StaleDays` (14), `vn_EscalationDays` (7) |
| Web resources | `vn_/scripts/commands.js`, `vn_/pages/command-dialog.html`, `vn_/scripts/contact-form.js`, `vn_/scripts/opportunity-form.js`, `vn_/pages/welcome.html` (source in `src/WebResources/`); icons `vn_/icons/*.svg` |
| Command buttons | 11 `appaction` records in the VNEXT CRM app; see [m3-server-logic.md](m3-server-logic.md#command-buttons-in-the-app) |
| Code component (PCF) | `vn_VNEXT.DealHealthPanel` on the Opportunity form **Information** (source `src/PCF/DealHealthPanel/`); see [m4-pcf-deal-health.md](m4-pcf-deal-health.md) |
| Code app | Sales Rep Workbench (source `src/CodeApps/SalesRepWorkbench/`); see [m4-code-app-workbench.md](m4-code-app-workbench.md) |
| BPF | Opportunity Sales Process (`vn_opportunitysalesprocess`): Qualify → Develop → Propose → Close |
| Security roles | VNEXT Internal Writer and VNEXT Automation Worker (one application user each) |

## 2. Prerequisites

- Windows with Visual Studio 2022 or the .NET SDK, plus the .NET Framework 4.8 Developer Pack
- Power Platform CLI (`pac`) 2.x
- Node.js LTS and npm (for the PCF and the code app)
- Power Apps CLI `pa` for the code app (`npm install -g @microsoft/power-apps-cli`)
- Plug-in Registration Tool (`pac tool prt`)
- A System Administrator or System Customizer account in the environment

## 3. Build

```powershell
cd src/Plugins/VNEXTInternshipCRM.Plugins
dotnet build -c Release
# Output: bin/Release/net48/VNEXTInternshipCRM.Plugins.dll
```

Keep `AssemblyVersion` at **1.0.0.0**. Dataverse updates an assembly in place only while the major and minor version stay the same. Raise `FileVersion` (currently 1.0.7.0) for each release instead.

## 4. Deploy a new build of the assembly

Quickest way (keeps the registered types and steps):

```powershell
pac plugin push --pluginId bbc736dd-e57c-47a6-aa28-747a24c6a9e9 --pluginFile src/Plugins/VNEXTInternshipCRM.Plugins/bin/Release/net48/VNEXTInternshipCRM.Plugins.dll
```

Or with the Plug-in Registration Tool:

1. `pac tool prt`, then connect to the environment.
2. Select **(Assembly) VNEXTInternshipCRM.Plugins**, then **Update**.
3. Browse to `bin/Release/net48/VNEXTInternshipCRM.Plugins.dll`, tick all plug-in types, then **Update Selected Plugins**.
4. If you added a new plug-in class, register its type, and then its steps or its Custom API link.

The steps and Custom APIs refer to plug-in types by name, so they keep working after an update.

## 5. First-time set-up in a new environment

Importing the solution brings everything except the two user ids in the environment variables, the connections and the application users.

1. Import the solution (`pac solution import --path exports/VNEXTInternshipCRM.zip`), or move it with a pipeline.
2. Create the **internal writer**:
   - an Entra app registration (no secret needed) and, in the admin centre, an **application user** for it in the root business unit
   - give it only the **VNEXT Internal Writer** role (imported with the solution); see [architecture.md § 4.2](architecture.md#42-which-identity-does-what)
3. Set the current value of `vn_InternalWriterUserId` to that user's `systemuserid` (`/api/data/v9.2/systemusers?$filter=applicationid eq <client-id>&$select=systemuserid`).
4. Check the policy environment variables (defaults: 50000 / 10 / 30 / 14 / 7). Set the base currency to USD (new environment) or run the Base Currency Conversion app; limits are compared in the base currency.
5. Set the fiscal year to start on 1 January with quarterly periods (System Settings → Fiscal Year). The "Closed Deals This Quarter" view depends on this.
6. Share the VNEXT CRM app with the sales roles, and Sales Rep Workbench with the sales users.
7. Set up the flows: [m5-automation-approvals.md § Set up in a new environment](m5-automation-approvals.md#set-up-in-a-new-environment).
8. Run the smoke test below.

## 6. Post-deployment smoke test

Use synthetic data (see [synthetic-data-policy.md](synthetic-data-policy.md)). As a Sales Representative:

| Check | Expected |
|---|---|
| Create a Lead with email, follow-up date and last name | Saved as New |
| Mark it Contacted with a Next Step | Saved |
| Click **Qualify** | Account, Contact and Opportunity created; Lead is Qualified |
| Try to create an Opportunity directly | CRM005 |
| Add a line with the **Add Line** button | Total updated |
| Advance to Develop with a Decision-Maker | Stage Develop, BPF on Develop |
| Mark it Lost with a reason | Closed as Lost |

If anything fails, copy the correlation id from the error message and look it up under **Plug-in Trace Log**. To capture a trace, set *System Settings → Customization → Enable logging to plug-in trace log* to **All**, and switch it back to **Off** afterwards.

### Updating the web resources

Edit the files under `src/WebResources/vn_/`, upload them over the existing web resources (maker portal → Solutions → VNEXTInternshipCRM → Web resources, or `pac` tooling), then **Publish all customizations**. If a button change doesn't show, open the app with `&flags=DisableCommandBarCache=true` once. A change to a button's order alone does not refresh the browser's copy: also change something on the table's form (for example its description), publish, and reload twice.

### Updating the Deal Health PCF

```powershell
cd src/PCF/DealHealthPanel
npm run build                         # must end with "[build] Succeeded"
pac pcf push --publisher-prefix vn    # after raising version in ControlManifest.Input.xml
```

If the push fails with `SolutionPackager.log ... being used by another process`, run `dotnet build-server shutdown`, delete `obj\PowerAppsToolsTemp_vn`, and push again. The control is already in the solution and on the form, so a push is enough; then export and unpack (§7).

### Updating the Sales Rep Workbench

```powershell
cd src/CodeApps/SalesRepWorkbench
npm run build
pa app push --solution-id bbfe73ff-ece7-f111-84e7-7ced8d420da8
```

The app ID in `power.config.json` makes the push update the existing app. Then export and unpack (§7).

## 7. Keep the repository in sync

After any change made in the maker portal:

```powershell
pac solution export --name VNEXTInternshipCRM --path exports/VNEXTInternshipCRM.zip --managed false --overwrite
pac solution unpack --zipfile exports/VNEXTInternshipCRM.zip --folder src/Dataverse/VNEXTInternshipCRM --packagetype Unmanaged --allowDelete true --allowWrite true
git add src/Dataverse; git commit -m "Sync solution"   # exports/ is git-ignored
```

## 8. Rollback

- **Assembly:** update it again with the previous DLL from git (`git checkout <tag> -- src/Plugins`, then rebuild). There is no database migration.
- **Steps:** disable a step in the Plug-in Registration Tool instead of deleting it.
- **PCF:** push the previous source from git (`git checkout <tag> -- src/PCF`) with a **higher** version number, because Dataverse ignores a lower one. To hide the panel quickly, remove the Deal Health section from the Opportunity form and publish.
- **Form layouts:** the layouts from before M3 are saved in web resources `vn_/backup/form-layouts-2026-12-17.xml` and `-b.xml`.

## 9. Deployment log

| Date | Change | By |
|---|---|---|
| 2026-12-17 | Site map icons (`vn_/icons/*.svg`), app icon, header logo, "VNEXT" theme | Claude, approved by M. Mostafa |
| 2026-12-17 | Form layouts redone; backups stored as web resources | Claude |
| 2026-12-17 | Column metadata aligned with the SRS: required levels, lengths, money ranges, Date Only; New buttons hidden where creation goes through a command | Claude |
| 2026-12-17 | Assembly 1.0.0.0 (file 1.0.1.0): rewritten EXT10/EXT11, new EXT12, guards PL01–PL03; `Plugin1` removed | Claude |
| 2026-12-17 | Custom APIs `vn_QualifyLead`, `vn_EditOpportunityLine` created; EXT11 execute privilege set | Claude |
| 2026-12-17 | 49 guard steps registered | Claude |
| 2026-12-17 | Environment variable `vn_InternalWriterUserId` (development value) | Claude |
| 2026-12-17 | Role changes (Rep: Contact; Admin: read Approval Request); view uses `this-fiscal-period`; approval result "Cancelled" = 100000005 | Claude |
| 2026-12-17 | Fixes from testing: empty-Guid parameters, access-fault mapping, disqualify stamp | Claude |
| 2026-12-17 | Command buttons: web resources `vn_/scripts/commands.js` and `vn_/pages/command-dialog.html`; 7 commands (Qualify, Advance Stage, Mark Won, Mark Lost, Add Line ×2, Remove Line); Delete/Deactivate hidden where the server always rejects them | Claude |
| 2026-12-17 | "Active Opportunity Lines" view: product, quantity, price, discount and net columns | Claude |
| 2026-12-17 | Assembly file version 1.0.2.0: Qualify adopts a BPF instance that Dataverse started automatically (fix for CRM005 when an admin qualifies) | Claude |
| 2026-12-20 | Deal Health PCF `vn_VNEXT.DealHealthPanel` 0.0.1 pushed and added to the solution (React virtual control, Fluent 9.46.2 in the manifest) | M. Mostafa |
| 2026-12-20 | Opportunity form **Information**: new first section "Deal Health" with the PCF; `stateCode` bound to `statecode`; duplicate Last Progress On removed; "Save as" copy of the form deleted | Claude |
| 2026-12-20 | Deal Health bundle updated: full-width layout, colored status edge, Status Reason handled as Open/Closed | Claude |
| 2026-12-21 | Managed Environment enabled; Power Apps Premium trial; manual environment backup | M. Mostafa, Claude |
| 2026-12-21 | Opportunity form: 14 empty tab/section labels filled | Claude |
| 2026-12-21 | Base currency LBP → USD (Base Currency Conversion app, LBP 89,500/USD); money column limits raised | Claude |
| 2026-12-21 | Assembly file 1.0.3.0: `CurrencyService` (limits in USD, line price conversion), `PolicySettings` (environment variables), PL01 Account delete guard + new PreValidation step | Claude |
| 2026-12-21 | Policy environment variables created; Won dialog text in USD | Claude |
| 2026-12-21 | Relationships: Opportunity → Approval Request and Opportunity → Lead set to Restrict; Account → Contact ownership cascades off | Claude |
| 2026-12-21 | BPF stage fields per BR12; views V01/V02/V05/V06/V08/V10/V11 fixed; C01 renamed; C03 on V05; DM14 column audit | Claude |
| 2026-12-21 | Site map Dashboards group; Account/Contact forms limited; Do Not Contact banner (`vn_/scripts/contact-form.js`) | Claude |
| 2026-12-22 | Internal writer moved to application user "VNEXT CRM Internal Writer" with role "VNEXT Internal Writer" (+ Append To Process) | M. Mostafa, Claude |
| 2026-12-22 | Dashboards: charts first, icons, Manager Overview restricted to managers/admins; Welcome home page (`vn_/pages/welcome.html`) | Claude |
| 2026-12-22 | Environment URL renamed to `moss.crm4.dynamics.com`; `pac` profile re-created | M. Mostafa, Claude |
| 2026-12-22 | Lead **Disqualify** button and dialog (BR07); Deactivate/Activate hidden on Lead form and grid; all VNEXT form commands pass PrimaryControl; Advance Stage and Mark Lost icons restored | Claude |
| 2026-12-23 | Assembly file 1.0.4.0: PL02 Disqualify stamp fix (`IsPlatformColumn`, EntityMoniker in `ProtectedOperationScope`) | M. Mostafa, Claude |
| 2026-12-23 | Opportunity form script `vn_/scripts/opportunity-form.js`: Closed Amount hidden on Lost deals | Claude |
| 2026-12-23 | Site map: built-in Home, Recent and Pinned links off; Welcome page header buttons removed | Claude |
| 2026-12-23 | Qualify dialog: existing Account chosen from a dropdown | Claude |
| 2026-12-23 | Multi-line fields set to 4 rows on six forms (Lead, Opportunity, Approval Request, Product, Task and Phone Call quick create) | Claude |
| 2026-12-23 | Table icons on the five VNEXT tables | Claude |
| 2026-12-23 | Assembly file 1.0.6.0: Email in PL03, automatic Mark Contacted, Do Not Contact check, Lead as participant; 10 new steps; Mark as Sent button; Call To optional on the form | M. Mostafa, Claude |
| 2026-12-23 | Sales Rep Workbench code app published to the solution and shared with Rep A1 and Rep A2 (play access) | M. Mostafa, Claude |
| 2026-12-24 | EXT13 `vn_ManageDealApproval`, assembly file 1.0.7.0, Submit and Cancel buttons; Won checks the responder | M. Mostafa, Claude |
| 2026-12-24 | Automation Worker (application user, role, connection reference); in-app notifications on; role changes for notifications and the internal writer | M. Mostafa, Claude |
| 2026-12-24 | Flows WF00, WF01, WF02 and WF04 created and turned on; connection reference `vn_VNEXTApprovals` | Claude |
| 2026-12-24 | Approval message on the Opportunity form; Submit and Cancel moved after the save buttons; Welcome page: approval text and Open Workbench button | M. Mostafa, Claude |
