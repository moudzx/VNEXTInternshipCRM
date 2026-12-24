# M3: Server Logic

This milestone moves every sales rule to the server. Users change data through three **commands** (Custom APIs). **Guard** plug-ins reject anything that tries to go around them.

- Assembly: `VNEXTInternshipCRM.Plugins`, version 1.0.0.0 (file version 1.0.1.0), sandbox isolation, signed with `VNEXTInternshipCRM.Plugins.snk`
- Plug-in types: `QualifyLeadPlugin`, `TransitionOpportunityPlugin`, `EditOpportunityLinePlugin`, `SalesGuardPlugin`, `MasterDataValidationPlugin`, `ActivityHistoryPlugin`
- Removed: the template `Plugin1` class and type, and the unused `DataverseRepository`

---

## Status values

The SRS gives different numbers for the custom status reasons. **The code follows the environment.** The values below are in `Common/Constants/CrmConstants.cs`, which is the only place they are defined.

| Table | Status reason | State | Environment value | SRS value |
|---|---|---|---|---|
| Lead | New | Active (0) | 1 | – |
| Lead | Contacted | Active (0) | **127440001** | 100000001 |
| Lead | Qualified | Inactive (1) | 2 | – |
| Lead | Disqualified | Inactive (1) | **127440002** | 100000003 |
| Opportunity | Open | Active (0) | 1 | – |
| Opportunity | Won | Inactive (1) | 2 | – |
| Opportunity | Lost | Inactive (1) | **127440001** | 100000002 |

Opportunity stage (`vn_stage`): Qualify 100000000 (10%), Develop 100000001 (30%), Propose 100000002 (60%), Close 100000003 (90%).

Approval result (`vn_approvalrequestresult`): Pending 100000000, Approved 100000001, Rejected 100000002, Superseded 100000003, **Cancelled 100000005**. The unused value 100000004 was deleted in M3.

If these choice columns are ever recreated with the SRS numbers, update `LeadStatus` and `OpportunityStatus` in `CrmConstants.cs` and rebuild. No other code changes are needed.

---

## Commands (Custom APIs)

All three are bound to a record, are synchronous, are not functions, and return `CorrelationId`. The execute privilege is Read on the bound table. The real authorization happens inside the plug-in.

### `vn_QualifyLead` (EXT10)

Bound to **Lead**. Converts a Contacted Lead into Account, Contact and Opportunity in one transaction.

| Request | Type | Required | Notes |
|---|---|---|---|
| `ExpectedRowVersion` | String | First call: yes | Lead `versionnumber`. Optional on a retry after success. |
| `OpportunityName` | String | Yes | |
| `ExpectedCloseDate` | DateTime | Yes | Today (UTC) or later |
| `ExistingAccountId` | Guid | No | Reuse an Account instead of creating one |
| `ExistingContactId` | Guid | No | Only together with `ExistingAccountId`, and the Contact must belong to it |

| Response | Type |
|---|---|
| `AccountId`, `ContactId`, `OpportunityId` | Guid |
| `WasAlreadyQualified` | Boolean: true when the Lead was already qualified; the original ids are returned |
| `CorrelationId` | String |

**Rules:**
1. The caller owns the Lead (Rep), is in its business unit (Manager), or is a Sales Administrator.
2. The Lead is Contacted.
3. Company, last name, need, next step, next follow-up date and email or phone (valid format) are filled in.
4. Budget is not negative.

**Result:**
- The Opportunity starts at Qualify (10%), with Total 0, Max Discount 0, and need, next step, follow-up and budget copied from the Lead.
- One BPF instance is created through the internal writer.
- The Lead is closed as Qualified and linked to the Account, Contact and Opportunity.

Note: Dataverse delivers an omitted optional Guid as `Guid.Empty`. The plug-in treats an empty Guid as "not supplied".

### `vn_TransitionOpportunity` (EXT11)

Bound to **Opportunity**.

| Request | Type | Used by |
|---|---|---|
| `Command` | String | all: `Advance`, `Won`, `Lost` |
| `ExpectedRowVersion` | String | all |
| `TargetStage` | Choice | Advance: exactly the next stage |
| `Comments` | String | Won, Lost |
| `ActualCloseDate` | DateTime | Won, Lost |
| `LossReason` | Choice | Lost: Price, Timing, Competitor, No Budget, No Decision, Other |

Response: `Stage`, `StatusReason`, `CommandSequence`, `CorrelationId`.

**Readiness by target stage:**

| Target | Requires |
|---|---|
| Develop | Active Account and Primary Contact (Contact belongs to Account), Need, Decision-Maker |
| Propose | The above plus Proposal Summary, at least one positive Line, positive Total |
| Close | The above plus Expected Close Date |
| Won | Current stage is Close; positive Total; a current **Approved** request when Total in USD ≥ `vn_ApprovalAmount` (50,000) or Max Discount > `vn_ApprovalDiscount` (10%) |
| Lost | Loss Reason and comments; any open stage |

> `Command` and `ExpectedRowVersion` are marked optional in the API metadata, because Dataverse doesn't allow changing that flag after creation. The plug-in rejects a call without them (CRM006 / CRM021), so the effect is the same.

### `vn_EditOpportunityLine` (EXT12)

Bound to **Opportunity**. The only way to add or remove quote lines.

| Request | Type | Add | Remove |
|---|---|---|---|
| `Operation` | String | `Add` | `Remove` |
| `ExpectedRowVersion` | String | ✓ | ✓ |
| `LineId` | Guid | new id generated by the client | id of the line |
| `ProductId` | Guid | ✓ | – |
| `Quantity` | Decimal | > 0, ≤ 10,000, 3 dp | – |
| `DiscountPercent` | Decimal | 0 – `vn_MaxDiscount` (30), 2 dp | – |

Response: `LineId`, `Total`, `WasAlreadyApplied`, `CorrelationId`.

**Calculation:**
- Gross = round2(qty × unit price)
- Discount = round2(gross × % / 100)
- Net = gross − discount

Rounding is midpoint away from zero. Example: 3 × 100.005 at 10% gives gross 300.02, discount 30.00, net 270.02.

**Currency:** a product priced in another currency is converted to the deal's currency (price ÷ product rate × deal rate, rounded to 2 dp). The product price cap (1,000,000) and the Total cap (1,000,000,000) are checked in USD.

**Effects:**
- The Opportunity Total and Max Discount are recalculated, and Last Progress is updated.
- A Pending or Approved approval request is marked Superseded and unlinked, because the deal changed.

**Repeat safety:**
- Adding a LineId that already exists on the same Opportunity, or removing one that's already gone, returns `WasAlreadyApplied = true`.
- A LineId that belongs to another Opportunity is refused (CRM008).

---

## Command buttons in the app

Users run the commands from the command bar. The buttons are modern commands (`appaction` records in the solution), and they call `vn_/scripts/commands.js`. Commands that need input open the dialog `vn_/pages/command-dialog.html`.

| Where | Button | What it does |
|---|---|---|
| Lead form | **Qualify** | Opens a dialog with the Opportunity name, the expected close date, and a choice between a new customer or an existing Account (with an Account search and its Contacts), then calls `vn_QualifyLead` |
| Opportunity form | **Advance Stage** | Asks for confirmation, then calls `vn_TransitionOpportunity` with `Advance` to the next stage |
| Opportunity form | **Mark Won** | Close stage only. Dialog asks for the close date and comments. |
| Opportunity form | **Mark Lost** | Dialog asks for the loss reason, close date and comments |
| Opportunity form | **Submit for Approval**, **Cancel Approval** | Call `vn_ManageDealApproval`; see [m5-automation-approvals.md](m5-automation-approvals.md) |
| Opportunity form, Lines grid | **Add Line** | Dialog asks for the product, quantity and discount, and shows a live gross / discount / net preview |
| Lines grid | **Remove Line** | Removes the selected lines after confirmation |

Behavior:
- The buttons refuse to run while the form has unsaved changes.
- They read the record's current row version just before calling the API.
- Server errors (CRMxxx) are shown in the dialog or in an alert.
- The form and the Lines grid refresh after each command.
- Standard buttons that the server always rejects are hidden: New Opportunity, New Line, Delete on the Lead and Opportunity forms and grids, and Deactivate on the Opportunity form.
- Deactivate stays on the Lead form, because users disqualify a Lead with it.

> Your System Administrator account has no sales role, so the server answers CRM013 when you click these buttons. To try them, sign in as a test user (Rep A1, Manager A, Sales Admin), or give your own user the **Sales Administrator** role.

The "Active Opportunity Lines" view, which the Lines grid uses, now shows Product, Quantity, Unit Price, Discount %, Discount and Net Amount.

---

## Guards

Registered as synchronous PreOperation steps, except where PostOperation is noted. Each one first checks whether the write comes from a command (see [architecture.md §2](architecture.md#2-two-kinds-of-server-logic)).

### PL02 `SalesGuardPlugin`

| Table | Rule | Code |
|---|---|---|
| Lead | Can't be deleted | CRM017 |
| Lead | New Leads start Active / New | CRM001 |
| Lead | Last name, email or phone (valid format), follow-up date required; budget ≥ 0 | CRM001 |
| Lead | Contacted needs Next Step and Next Follow-up Date | CRM001 |
| Lead | Disqualified needs a reason and comments; Duplicate needs "Duplicate Of" | CRM001 |
| Lead | Qualified only through `vn_QualifyLead`; can't go back to New | CRM005 / CRM001 |
| Lead | Closed Leads can't be edited or reopened; result fields are system-only | CRM005 |
| Lead | Disqualified On is stamped with server UTC time (in the Update, and by the status-change PostOperation if still empty) | – |
| Opportunity | Created only by `vn_QualifyLead` | CRM005 |
| Opportunity | Can't be deleted or reassigned | CRM017 / CRM018 |
| Opportunity | Stage, Total, probability, status etc. change only through commands; only the editable fields listed below can be changed directly | CRM006 |
| Opportunity | Required-by-stage fields can't be cleared | CRM007 |
| Opportunity | Closed Opportunities can't be edited | CRM006 |
| Opportunity Line | Created or deleted only by `vn_EditOpportunityLine` | CRM010 |
| Approval Request | Changed only by EXT12 / EXT13; can't be deleted | CRM013 / CRM017 |
| Opportunity Sales Process | Created by EXT10, updated by EXT11, never deleted | CRM013 |

Editable Opportunity fields: Decision-Maker, Need, Next Step, Proposal Summary, Next Follow-up Date, Expected Close Date, Budget, Buying Target Date. Editing any of them sets Last Progress On.

### PL01 `MasterDataValidationPlugin`

| Table | Rule |
|---|---|
| Contact | Last name and Account required; email or phone with valid format; the preferred contact method's field must be filled in; Account can't change later; can't deactivate while used by an open Opportunity |
| Account | Primary Contact must belong to the Account; can't deactivate while used by an open Opportunity; can't be deleted while it has Contacts (CRM017, PreValidation) |
| Product | SKU trimmed and uppercased, `A–Z 0–9 -` only, max 50; unit price > 0, ≤ 1,000,000 USD (converted from the product's currency), 4 dp; description required; SKU can't change once used; can't delete when referenced |

### PL03 `ActivityHistoryPlugin`

Task, Phone Call and Email (Email since 23 Dec 2026):
- Completed or cancelled activities are frozen (CRM015).
- Regarding must be a Lead, Opportunity, Account or Contact (CRM016).
- Start date must be on or before the due date.
- A Phone Call needs a due date, a From and a To. If one side is empty and the call is about a Lead, the Phone Number on the call, or else the Lead's phone, is filled in (`LeadPartyService`).
- Email: saving, completing or sending an outgoing email with a Do Not Contact Contact in To, Cc or Bcc is refused, also when the address is typed (CRM020, `DoNotContactService`). It needs a recipient before it is sent (CRM016); an email about a Lead gets the Lead's address when To is empty. Platform delivery updates on a queued or sent email are allowed.
- **Automatic Mark Contacted** (`LeadContactService`, an extension of BR02): completing a Phone Call or marking an outgoing Email as Sent moves the regarding New Lead to Contacted in the same transaction, as the acting user. PreOperation refuses the completion with CRM001 when Next Step or Next Follow-up Date is missing. Tasks, received emails and queued emails (Pending Send) don't count. If the user can't edit the Lead, the activity completes and the Lead stays New.
- The automation key of a generated Task is protected.

---

## Error codes

| Code | Meaning |
|---|---|
| CRM000 | Unexpected platform error (details in the trace log only) |
| CRM001 | Lead data or Lead status rule |
| CRM002 | Qualification readiness, date in the past, invalid stage |
| CRM003 | Qualification input (Account/Contact reuse) |
| CRM004 | Contact and Account relationship |
| CRM005 | Lead closed, or a system-only field or action |
| CRM006 | Opportunity closed, invalid command, or stage rule |
| CRM007 | Stage readiness, required field cleared |
| CRM008 | Line or Product input |
| CRM009 | Amount limits (line or Total) |
| CRM010 | Line changed outside EXT12, or on a closed Opportunity |
| CRM012 | Approval required for Won |
| CRM013 | Not permitted (role, ownership, business unit) |
| CRM014 | Closing rule (Won/Lost) |
| CRM015 | Activity history is frozen |
| CRM016 | Activity data rule |
| CRM017 | Delete not allowed |
| CRM018 | Ownership change not allowed |
| CRM021 | Record changed since it was read: refresh and retry |
| CRM022 | Deal does not need approval |

Every message ends with `(Correlation: <guid>)`. Search the plug-in trace log for that id.

---

## Registrations

### Steps (60, all synchronous, named `VNEXT PL0x …`)

| Plug-in | Table | Messages | Stage |
|---|---|---|---|
| SalesGuardPlugin | vn_lead | Create, Update, Delete, SetState, SetStateDynamicEntity | PreOperation |
| SalesGuardPlugin | vn_lead | SetState, SetStateDynamicEntity | PostOperation |
| SalesGuardPlugin | vn_opportunity, vn_opportunityline, vn_approvalrequest | Create, Update, Delete, Assign, SetState, SetStateDynamicEntity | PreOperation |
| SalesGuardPlugin | vn_opportunitysalesprocess | Create, Update, Delete | PreOperation |
| MasterDataValidationPlugin | account, contact | Create, Update, SetState, SetStateDynamicEntity | PreOperation |
| MasterDataValidationPlugin | account | Delete | PreValidation |
| MasterDataValidationPlugin | vn_product | Create, Update, Delete | PreOperation |
| ActivityHistoryPlugin | task, phonecall, email | Create, Update, Delete, SetState, SetStateDynamicEntity | PreOperation |
| ActivityHistoryPlugin | email | Send | PreOperation |
| ActivityHistoryPlugin | phonecall, email | SetState, SetStateDynamicEntity | PostOperation |

Custom API plug-ins are attached through the API's Plugin Type, not through steps.

### Environment variable

| Schema name | Type | Value |
|---|---|---|
| `vn_InternalWriterUserId` | Text | systemuserid of the internal writer: application user "VNEXT CRM Internal Writer" (since 22 Dec 2026) |
| `vn_ApprovalAmount` | Number | 50000 (USD) |
| `vn_ApprovalDiscount` | Number | 10 |
| `vn_MaxDiscount` | Number | 30 |
| `vn_StaleDays` | Number | 14 |
| `vn_EscalationDays` | Number | 7 (WF02) |
| `vn_AutomationWorkerId` | Text | systemuserid of the Automation Worker (M5) |

The policy values are read by `PolicySettings`; a missing or invalid value fails with CRM009.

### Other configuration changed in M3

- Roles: see [m2-security-configuration.md § M3 Changes](m2-security-configuration.md#m3-changes-december-2026).
- View "Closed Deals This Quarter" uses `this-fiscal-period` (the fiscal year is the calendar year, split into quarters).
- Lead form: the header Status Reason is editable, so users can mark a Lead Contacted. Disqualify uses the **Disqualify** button (since 23 Dec; see [m4-ux-policy-updates.md](m4-ux-policy-updates.md)), because Inactive status reasons can't be picked in an Active record's Status Reason field.
- Required levels, lengths, money ranges and Date Only behaviors were aligned with the SRS. Form layouts were redone. Backups of the old layouts: web resources `vn_/backup/form-layouts-2026-12-17*.xml`, kept outside the solution.

---

## Test results

Run on 17 December 2026 against the development environment, using the M2 test users. All data is synthetic and prefixed `TEST`.

| # | Scenario | Expected | Result |
|---|---|---|---|
| 1 | Rep A1 creates a Lead with valid data | Created as New | ✅ |
| 2 | Lead with a bad email / no email or phone | CRM001 | ✅ |
| 3 | Set a qualification result field directly | CRM005 | ✅ |
| 4 | Mark Contacted without Next Step, then with it | CRM001, then OK | ✅ |
| 5 | Qualify reusing a Contact without its Account | CRM003 | ✅ |
| 6 | Qualify with a stale row version | CRM021 | ✅ |
| 7 | Rep B1 qualifies a Sales A Lead | CRM013 | ✅ (after the access-fault mapping fix) |
| 8 | Qualify with a past close date | CRM002 | ✅ |
| 9 | Valid qualify | Account, Contact, Opportunity at Qualify/10%, 1 BPF, Lead Qualified and linked | ✅ |
| 10 | Qualify again | `WasAlreadyQualified = true`, same ids | ✅ |
| 11 | Create an Opportunity directly | CRM005 | ✅ |
| 12 | Edit Stage / Total directly | CRM006 | ✅ |
| 13 | Edit Decision-Maker and Budget | OK | ✅ |
| 14 | Rep A2 / Manager B edit Rep A1's Opportunity | No write access | ✅ |
| 15 | Admin creates Product `  test-otl-01 ` at 100.005 | SKU `TEST-OTL-01` | ✅ |
| 16 | Product with SKU `BAD SKU!` / Rep creates Product | CRM008 / no privilege | ✅ |
| 17 | Add Line 3 × 100.005 at 10% | 300.02 / 30.00 / 270.02, Total 270.02 | ✅ |
| 18 | Repeat the same Add | `WasAlreadyApplied = true` | ✅ |
| 19 | Discount 31%, quantity 0, stale version | CRM008, CRM008, CRM021 | ✅ |
| 20 | Create a Line directly | CRM010 | ✅ |
| 21 | Remove, remove again, add 2.5 × 100.005 at 5% | Total 0, then repeat flag, then 237.51 | ✅ |
| 22 | Advance Qualify → Propose (skip) | CRM006 | ✅ |
| 23 | Won from Qualify | CRM014 | ✅ |
| 24 | Advance to Develop without Decision-Maker, then with it | CRM007, then Develop/30%, BPF on Develop | ✅ |
| 25 | Lost without reason, then valid | CRM014, then Lost | ✅ |
| 26 | Lost again / edit closed / remove a line from closed | CRM006 / CRM006 / CRM010 | ✅ |
| 27 | Create a Task on the closed Opportunity, complete it, edit it | OK, OK, refused | ✅ |
| 28 | Contact without an Account | CRM004 | ✅ |
| 29 | Delete a Lead | CRM017 | ✅ |
| 30 | Disqualify without a reason, then with one in the same save | CRM001, then Disqualified, comments trimmed, Disqualified On stamped | ✅ (after the stamp fix) |
| 31 | Set a Lead to Qualified directly | CRM005 | ✅ |
| 32 | Full path: qualify, add lines, Develop, Propose without Proposal Summary, then with it, Close | CRM007 for the missing summary, then each stage OK | ✅ |
| 33 | Won with Total 60,383 (≥ 50,000) and no approval | CRM012 | ✅ |
| 34 | Remove the big line, then Won with Total 380.02 | Won, probability 100, Closed Amount 380.02, BPF finished | ✅ |
| 35 | App: Qualify, Add Line, Remove Line buttons and dialogs open; product preview matches the server (300.02 / 30.00 / 270.02); errors shown in the dialog; Cancel closes it | As described | ✅ |

**Bugs found and fixed during testing:**
1. Omitted optional Guid parameters arrived as `Guid.Empty`, so every qualify call failed with CRM003.
2. Access-denied faults inside a plug-in came back as CRM000 with the raw platform text. They now map to CRM013, and the raw text stays in the trace log.
3. Disqualifying in one save (status plus reason) failed with CRM005. The platform runs SetState as a child of the Update, and the PostOperation stamp was refused. The stamp now happens in the Update itself.
4. *(23 Dec)* Disqualifying still failed with CRM005 by every route. The stamp update carries the platform column `timezoneruleversionnumber`, and the status-change root passes the Lead as `EntityMoniker`, so the stamp exemption never matched. Both are handled now (assembly file 1.0.4.0), and the stamp is written only when Disqualified On is empty.
4. Qualifying as a user who has Create rights on the BPF (for example a System Administrator) failed with CRM005 "BPF instance already exists". Dataverse starts the BPF automatically for such users, and the code then tried to create a second one. The code now adopts the automatically created instance when it's active and at Qualify. Verified as both a System Administrator and Rep A1: exactly one BPF instance each time.

**Not yet covered:**
- ~~Won **with** an approved request.~~ Tested on 24 December 2026; see [m5-automation-approvals.md](m5-automation-approvals.md#test-results-24-december-2026).
- A successful command run from the app's buttons by a sales user. The server path is tested through the Web API, and the button and dialog path was tested up to the server's answer. See the note under Command buttons.
- Automated tests. The scenarios above were run by hand.

---

## Known follow-ups

1. ~~Replace the internal writer placeholder with a dedicated least-privilege application user.~~ Done 22 Dec 2026.
2. ~~Export and unpack the solution.~~ Done.
3. ~~Implement EXT13 `vn_ManageDealApproval` with Submit/Cancel commands and test Won with an approval.~~ Done in M5.
4. Sign in as Rep A1 and click through Qualify → Add Line → Advance Stage → Mark Won once, to confirm the buttons end to end.
