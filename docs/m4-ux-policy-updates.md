# M4: UX, Policy and Platform Updates (21–22 December 2026)

Changes made after M4 Part 1, mostly to close gaps found in a review against the BRD/SRS. Each item says what changed, why, and how it was checked.

## 1. Environment

| Change | Detail |
|---|---|
| New URL | The environment URL is now **`https://moss.crm4.dynamics.com`** (was `orgf853e839.crm4.dynamics.com`). The old URL does not redirect. Environment ID, organization ID, app ID and all record IDs are unchanged. The root business unit keeps its original name `orgf853e839`. |
| App link by name | `https://moss.crm4.dynamics.com/main.aspx?appname=vn_VNEXTCRM` |
| Managed Environment | Enabled 21 Dec 2026 with a Power Apps Premium trial (ends 19 Jan 2027; extend in mid-January). |
| Backups | Manual backup "Before base currency conversion LBP to USD 2026-12-21" in the admin centre, plus the record/config export in `exports/backup-2026-12-20/` (git-ignored). |

## 2. Base currency: LBP → USD

The SRS states money limits "in base currency" and the agreed policy values are in US dollars.

| Step | Detail |
|---|---|
| Conversion tool | Microsoft **Base Currency Conversion** app (Marketplace), installed 21 Dec. USD created, set as the new base; LBP rate **89,500 per USD**; historical rate record LBP→USD for 2026-01-01 – 2027-12-31. |
| Result | Job completed: 9 of 9 tables, 0 failures. Every record keeps its own currency and amount (for example "Lebanese University – Papers" stays 5,000,000 LBP); only the `_base` columns are now in USD (that deal: $55.87). Modified On dates did not change, so no plug-ins ran. |
| Defaults | No user has a personal currency, so new records default to USD. |
| Column limits | `vn_product.vn_unitprice`, `vn_opportunityline.vn_unitprice`, `vn_opportunity.vn_total` and `vn_opportunity.vn_closedamount` had raw maximums (1,000,000 / 1,000,000,000) that applied in any currency and blocked LBP prices above about $11. They are now at the platform maximum; the business caps are enforced in USD by the plug-ins. |

## 3. Policy values: environment variables and base-currency checks

**Environment variables** (SRS §1, created in the solution):

| Schema name | Value | Used by |
|---|---|---|
| `vn_ApprovalAmount` | 50000 (USD) | EXT11 Won approval check |
| `vn_ApprovalDiscount` | 10 | EXT11 Won approval check |
| `vn_MaxDiscount` | 30 | EXT12 Add Line discount check |
| `vn_StaleDays` | 14 | Welcome page text; M5 stale-deal flow |
| `vn_EscalationDays` | 7 | M5 approval escalation |

`vn_MaxDiscount` also has a current value record of 30 (left after a live test). Values are read by `Common/Services/PolicySettings.cs` with the invariant culture. A missing or invalid value fails safely with **CRM009** instead of silently using another number.

**Base-currency checks** (`Common/Services/CurrencyService.cs`): every money limit converts the record's amount to USD first (`base = amount / exchange rate`).

| Rule | Plug-in | Check |
|---|---|---|
| Approval needed before Won | `TransitionOpportunityPlugin` | Total in USD ≥ `vn_ApprovalAmount`, or Max Discount > `vn_ApprovalDiscount` |
| Product price cap | `MasterDataValidationPlugin` | Unit price in USD ≤ 1,000,000 |
| Line price and deal total caps | `EditOpportunityLinePlugin` | Product price in USD ≤ 1,000,000; Total in USD ≤ 1,000,000,000 |
| Line price currency | `EditOpportunityLinePlugin` | A product in another currency is converted to the deal's currency (`price / productRate × dealRate`, rounded to 2 dp). Same currency: copied exactly. |

The Won dialog text now says "50,000 USD or more (converted from the deal's currency)".

**Tested:** a USD product at $2,000,000 and an LBP product at 100,000,000,000 LBP are both refused with the USD message; with `vn_MaxDiscount` set to 25, a 28% discount is refused with "between 0 and 25" (value then set back to 30).

## 4. Business process flow stages

Fields per stage now follow BR12 (what must be saved before entering the next stage):

| Stage | Fields |
|---|---|
| Qualify | Deal Name, Need, Decision Maker, Primary Contact, Next Step |
| Develop | Proposal Summary |
| Propose | Expected Close Date, Next Step |
| Close | Close Comments |

Stage IDs are unchanged (they are hard-coded in `BusinessProcessFlowService`). Open deals' process records were not affected.

## 5. Views, charts and dashboards

| Item | Change |
|---|---|
| V02 My Leads Due | Next Follow-up ≤ today (was "older than 1 day", which missed today) |
| V11 My Overdue Activities | Scheduled End before now (was a fixed date, 25 Nov 2026) |
| V08 Team At-risk Deals | Already OR; date conditions now also include yesterday |
| Sort orders | V01 by Follow-up; V05 and V06 by Expected Close; V10 by Scheduled End |
| C01 | Renamed "Leads by Source" |
| Rep Workspace | C03 Pipeline by Stage uses V05 My Open Opportunities (was Active Opportunities) |
| Both dashboards | Charts first (top row), then the four lists |
| Manager Overview | Visible only to managers and admins: the navigation item requires Assign on Opportunity, and the dashboard is limited to the Sales Manager, Sales Administrator and System Administrator roles |

## 6. App navigation and forms

| Item | Change |
|---|---|
| Home page | New web resource `vn_/pages/welcome.html` (source `src/WebResources/vn_/pages/welcome.html`): personal header with role badges, live counts from V02/V10/V11/V05, quick actions, a six-step tutorial, tips, error code help and a manager-only section. Policy numbers are read live from the environment variables. Read-only. |
| Site map | New groups **Home** (Welcome) and **Dashboards** (Rep Workspace, Manager Overview) at the top; icons `vn_/icons/home.svg`, `rep-workspace.svg`, `manager-overview.svg`. |
| Account / Contact forms | The app now lists only the **Account** and **Contact** main forms (the ones with `vn_accounttype` / `vn_preferredmethod`), their card forms and the embedded quick view. Portal and other forms are no longer offered. Quick Create is not included (Contact Quick Create lacks the required preferred method). |
| Do Not Contact banner | New script `vn_/scripts/contact-form.js` on the Contact form: a warning banner while `vn_donotcontact` is Yes, updated on change. Presentation only. |
| Opportunity form labels | The 14 tab and section labels were empty in the form XML (the designer showed "[Label blank]"); filled with the names the app already showed. |

## 7. Relationships

| Relationship | Change |
|---|---|
| Opportunity → Approval Request | Delete: Remove Link → **Restrict** (SRS: restrict history delete) |
| Opportunity → Lead (resulting opportunity link) | Delete: Remove Link → **Restrict** |
| Account → Contact (native `contact_customer_accounts`) | Assign, Share, Unshare, Reparent: Cascade → **None**. The platform locks the delete behavior on this system relationship, so **PL01 now blocks deleting an Account that has Contacts** (new step "VNEXT PL01 MasterData: Delete of account (PreValidation)", CRM017). Tested with a synthetic Account/Contact. |

## 8. Auditing (DM14)

Column audit turned on for `vn_opportunity.vn_currentapproval`, `vn_account`, `vn_primarycontact`, `vn_originatinglead`; `vn_approvalrequest.vn_dealowner`, `vn_opportunity`; `vn_opportunityline.vn_opportunity`; `vn_lead.vn_duplicateof`. A sweep of all DM14 columns (about 70) found no other gaps; `vn_commandsequence` is deliberately not audited.

## 9. Internal writer (SR03)

| Item | Detail |
|---|---|
| Identity | Application user **VNEXT CRM Internal Writer** (Entra app registration, no secret), root business unit. `vn_InternalWriterUserId` now points to it (previously the developer's account). |
| Role | **VNEXT Internal Writer**, organization level: Approval Request create/read/write/append/append to/assign; Opportunity Sales Process create/read/write/append/append to; Opportunity read/write/append/append to; read Process and User; **Append To Process** (needed because each BPF record links to the process definition). No delete, share, import or customization rights. The platform adds plug-in metadata read and SharePoint document rights to every new role. |
| Rollback | Set `vn_InternalWriterUserId` back to `5cc4a99a-a9c9-f111-a05a-e4fb1ef5e0d3`. |

The missing Append To Process privilege first caused CRM013 on Advance Stage; it was found by repeating the writer's update with impersonation.

## 10. Other

- `src/Plugins` can also be built without NuGet using Roslyn and Mono reference assemblies (used from a Linux workspace); the normal build is `dotnet build -c Release` on Windows.
- An empty command component library **VNEXTCRM_DefaultCommandLibrary** was created by the command designer when Power Fx was enabled. It holds no formulas. Modern commands that run JavaScript can't use Power Fx visibility, so the seven commands stay always visible and the server keeps refusing wrong-time actions.

## 11. Lead Disqualify command (BR07)

A Disqualify button replaces the clumsy route "fill the Outcome tab, save, then Deactivate".

| Item | Detail |
|---|---|
| Button | **Disqualify** (`vn_DisqualifyLead`) on the Lead main form, next to Qualify. It calls `VN.Commands.disqualifyLead` with the form (PrimaryControl) and works only for New or Contacted Leads. |
| Dialog | `command-dialog.html`, mode `disqualify`. It asks for the Disqualification Reason (read from the column's metadata), Comments and, for Duplicate, the other Lead (search by topic or last name, never the Lead itself). |
| Save | One ordinary update: statecode 1, statuscode Disqualified (127440002), reason, comments, and Duplicate Of when needed. There's no Custom API; the SRS calls Disqualify an ordinary change. The PL02 guard validates it, trims the comments and stamps Disqualified On. |
| Hidden built-in buttons | Deactivate and Activate on the Lead form and the Leads grid. Deactivate offered "Qualified", which is always rejected, and Activate on a closed Lead is always rejected. Hiding them only changes the screen: the guard still applies to any API, import or flow. |
| Command parameters | Qualify, Disqualify, Advance Stage, Mark Won, Mark Lost, Add Line (form) and Add Line (Lines grid) now pass the form (PrimaryControl) instead of the table name, so the script no longer depends on the old `Xrm.Page`. Remove Lines keeps its selected-rows parameters. Advance Stage and Mark Lost got their icons back (Forward, Cancel). |
| Grid Delete button | Left as it is. It's a legacy button the command designer can't hide, and a hide entry doesn't affect it. It only appears for users with Delete permission on Leads, which no sales role has, so only System Administrators see it. PL02 still rejects deleting a Lead. |

**Guard fix (PL02, assembly file 1.0.4.0):** disqualifying never worked by any route, Deactivate included. The guard's own follow-up update that stamps Disqualified On was rejected as an edit to a closed Lead (CRM005), for two reasons. The platform adds `timezoneruleversionnumber` to that update, and the status-change root passes the Lead as `EntityMoniker`, which `ProtectedOperationScope` didn't read. Both are fixed, and the stamp is now written only when Disqualified On is still empty. Tested on "Test - disqualify": it closed as Disqualified, Disqualified On was set, and both a later edit and reopening were rejected with CRM005.

**Publishing note:** buttons created through the Web API (`appactions`) don't show up in the app until the command bar is saved and published in the command designer, which also publishes the command library. Expect a few minutes of caching after that.

## 12. Closed Amount hidden on Lost deals

A Lost Opportunity always stores Closed Amount 0.00. That's correct for reporting, but on the form it only adds noise. New web resource `vn_/scripts/opportunity-form.js` (`VNEXT.OpportunityForm.onLoad`, registered on the Opportunity "Information" form's OnLoad) hides the Closed Amount field when Status Reason is Lost. It runs again after every data load, so the field also disappears right after Mark Lost refreshes the form. Won deals still show the amount. This only changes the form: the value is stored as before and still appears in views such as V09 and in reports.

## 13. Open items

| Item | Notes |
|---|---|
| Approval Submit / Cancel commands | Missing from the Opportunity form. The SRS wants them visible but disabled with an "available in M5" message until EXT13 exists. |
| Test records | Account "TEST – delete guard check" and Contact "Test DeleteGuard" from the delete-guard test can be deleted (Contact first). |
| Rep journey | Sign in as Rep A1 to confirm Manager Overview and the manager section of the Welcome page are hidden. |
| Approval supersede by the new writer | Can only be tested once EXT13 creates approval requests (M5). |
| Mark Contacted button | Optional: the same pattern as Disqualify for New → Contacted (Next Step required). |
