# VNEXT Internship CRM: Deployment Guide

## 1. What gets deployed

| Item | Value |
|---|---|
| Solution | `VNEXTInternshipCRM` (unmanaged, development), publisher prefix `vn` |
| Environment | `https://orgf853e839.crm4.dynamics.com` |
| App | VNEXT CRM |
| Plug-in assembly | `VNEXTInternshipCRM.Plugins`, AssemblyVersion **1.0.0.0**, signed, sandbox |
| Custom APIs | `vn_QualifyLead`, `vn_TransitionOpportunity`, `vn_EditOpportunityLine` |
| Steps | 49 synchronous guard steps (`VNEXT PL01/PL02/PL03 …`), listed in [m3-server-logic.md](m3-server-logic.md#registrations) |
| Environment variable | `vn_InternalWriterUserId` |
| Web resources | `vn_/scripts/commands.js`, `vn_/pages/command-dialog.html` (source in `src/WebResources/`) |
| Command buttons | 7 `appaction` records in the VNEXT CRM app; see [m3-server-logic.md](m3-server-logic.md#command-buttons-in-the-app) |
| Code component (PCF) | `vn_VNEXT.DealHealthPanel` on the Opportunity form **Information** (source `src/PCF/DealHealthPanel/`); see [m4-pcf-deal-health.md](m4-pcf-deal-health.md) |
| BPF | Opportunity Sales Process (`vn_opportunitysalesprocess`): Qualify → Develop → Propose → Close |

## 2. Prerequisites

- Windows with Visual Studio 2022 or the .NET SDK, plus the .NET Framework 4.8 Developer Pack
- Power Platform CLI (`pac`) 2.x
- Node.js LTS and npm (for the PCF)
- Plug-in Registration Tool (`pac tool prt`)
- A System Administrator or System Customizer account in the environment

## 3. Build

```powershell
cd src/Plugins/VNEXTInternshipCRM.Plugins
dotnet build -c Release
# Output: bin/Release/net48/VNEXTInternshipCRM.Plugins.dll
```

Keep `AssemblyVersion` at **1.0.0.0**. Dataverse updates an assembly in place only while the major and minor version stay the same. Raise `FileVersion` (currently 1.0.2.0) for each release instead.

## 4. Deploy a new build of the assembly

1. `pac tool prt`, then connect to the environment.
2. Select **(Assembly) VNEXTInternshipCRM.Plugins**, then **Update**.
3. Browse to `bin/Release/net48/VNEXTInternshipCRM.Plugins.dll`, tick all plug-in types, then **Update Selected Plugins**.
4. If you added a new plug-in class, register its type, and then its steps or its Custom API link.

The steps and Custom APIs refer to plug-in types by name, so they keep working after an update.

## 5. First-time set-up in a new environment

Importing the solution brings everything except the environment variable's value.

1. Import the solution (`pac solution import --path exports/VNEXTInternshipCRM.zip`), or move it with a pipeline.
2. Create the **internal writer**:
   - an application user (or a dedicated licensed user)
   - a custom role with Create, Read and Write (Organization) on Opportunity Sales Process and Approval Request, plus Read on Opportunity and Lead
3. Set `vn_InternalWriterUserId` to that user's `systemuserid`.
4. Set the fiscal year to start on 1 January with quarterly periods (System Settings → Fiscal Year). The "Closed Deals This Quarter" view depends on this.
5. Share the VNEXT CRM app with the sales roles.
6. Run the smoke test below.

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

Edit the files under `src/WebResources/vn_/`, upload them over the existing web resources (maker portal → Solutions → VNEXTInternshipCRM → Web resources, or `pac` tooling), then **Publish all customizations**. If a button change doesn't show, open the app with `&flags=DisableCommandBarCache=true` once.

### Updating the Deal Health PCF

```powershell
cd src/PCF/DealHealthPanel
npm run build                         # must end with "[build] Succeeded"
pac pcf push --publisher-prefix vn    # after raising version in ControlManifest.Input.xml
```

If the push fails with `SolutionPackager.log ... being used by another process`, run `dotnet build-server shutdown`, delete `obj\PowerAppsToolsTemp_vn`, and push again. The control is already in the solution and on the form, so a push is enough; then export and unpack (§7).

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
