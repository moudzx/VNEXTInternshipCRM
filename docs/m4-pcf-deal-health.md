# M4 Part 1: Deal Health Panel (PCF01)

The Deal Health Panel is a read-only code component (PCF) at the top of the Opportunity form. It tells a Sales Representative at a glance whether an open deal needs attention, and why. It implements **BR30** and the **PCF01** requirement in SRS §8.5.

| | |
|---|---|
| Control | `VNEXT.DealHealthPanel` (custom control `vn_VNEXT.DealHealthPanel`), version 0.0.1 |
| Type | Virtual (React) control, using the platform's React 16.14.0 and Fluent UI v9 |
| Source | `src/PCF/DealHealthPanel/` |
| Placed on | Opportunity main form **Information** → tab **General** → section **Deal Health** (first section), bound to **Last Progress On** (`vn_lastprogresson`) |
| Form factors | Web, tablet and phone |
| Writes data | No. `getOutputs()` returns nothing, so the control never changes a saved field. |

![Healthy deal](images/m4-deal-health-healthy.jpg)

![Closed deal](images/m4-deal-health-closed.jpg)

## 1. What it shows

| Result | When | What the user sees |
|---|---|---|
| **Healthy** | Deal is open, all three dates are filled in and no risk rule applies | Green badge, "No risk rules are triggered." |
| **At Risk** | Deal is open and at least one risk rule applies | Red badge and a list of **every** reason that applies, each with its source date |
| **Closed** | Status is not Open (Won or Lost) | Grey badge, "The deal is closed, so no risk is shown." |
| **Data unavailable** | Status, or any of the three dates, is empty | Yellow badge and a list of the missing fields. Missing data is never shown as Healthy. |

The risk rules (BR30) are:

1. **Expected Close Date** is before today (UTC).
2. **Next Follow-up Date** is before today (UTC).
3. **Last Progress On** is more than 14 days before now (UTC).

Below the result the panel always shows the facts it used: Stage, Next Step, Expected Close, Next Follow-up and Last Progress (with "UTC"), plus a small "Checked …" time.

## 2. Inputs (manifest)

The manifest inputs match SRS §8.5 exactly:

| Property | Type | Bound to |
|---|---|---|
| `lastProgressOn` (the column the control sits on) | `DateAndTime.DateAndTime` | `vn_lastprogresson` |
| `expectedCloseDate` | `DateAndTime.DateOnly` | `vn_expectedclosedate` |
| `nextFollowupDate` | `DateAndTime.DateOnly` | `vn_nextfollowupdate` |
| `stage` | `OptionSet` | `vn_stage` |
| `stateCode` | `OptionSet` | `statecode` (Open = 0, Closed = 1) |
| `nextStep` | `SingleLine.Text` | `vn_nextstep` |

Bind `stateCode` to **Status** (`statecode`), not **Status Reason** (`statuscode`). As a safety net, `index.ts` also accepts Status Reason and treats only "Open" (1) as open. Without this, every deal showed Closed while it was bound to Status Reason.

`external-service-usage` is off. The control makes no Web API calls and loads nothing from a CDN; it only reads the values the form gives it.

## 3. How the code is organised

| File | Job |
|---|---|
| `DealHealthPanel/ControlManifest.Input.xml` | Inputs, version, platform libraries (React 16.14.0, Fluent 9.46.2) |
| `DealHealthPanel/health.ts` | The BR30 rules only (`evaluateHealth`). No screen code, so it is easy to test. |
| `DealHealthPanel/index.ts` | The PCF class. `updateView` turns the form values into plain facts and renders the view. |
| `DealHealthPanel/DealHealthView.tsx` | The React/Fluent UI view: badge, reasons, facts, colored edge |
| `stubs/react-icons/` | Empty stand-in for `@fluentui/react-icons` (see §5) |

### Lifecycle

- **Recalculates** whenever a bound value changes (`updateView`), and on a timer **once per minute**, so a deal turns At Risk at midnight UTC without a reload.
- The timer is created in a React effect and **cleared when the control is removed**, so nothing keeps running after `destroy`.
- **Dates:** date-only fields are compared by their own calendar day; "today" and the 14-day check use UTC. All shown times say "UTC".

### Accessibility

- Status is written as text in the badge and summary, not shown by color alone.
- The panel is a labelled region (`aria-label="Deal health"`). The result line is a live region (`role="status"`, `aria-live="polite"`), so screen readers announce changes.
- The panel can be reached with **Tab** and shows a visible focus outline.
- The facts use a definition list (`dl`/`dt`/`dd`), so each value is read with its label.
- Layout is responsive: the facts grid wraps from 5 columns down to 1 on a phone.

## 4. Build, test and deploy

```powershell
cd src/PCF/DealHealthPanel
npm install            # first time only
npm run build          # must end with "[build] Succeeded"
npm start watch        # test harness in the browser (optional)
```

To deploy a change:

1. Raise `version` in `ControlManifest.Input.xml` (for example 0.0.1 → 0.0.2). Dataverse ignores a push with the same version.
2. Sign in once: `pac auth create --environment https://orgf853e839.crm4.dynamics.com`.
3. Push: `pac pcf push --publisher-prefix vn`.
4. The control is already in the `VNEXTInternshipCRM` solution and on the form, so nothing else changes. Refresh the record with **Ctrl+F5**.
5. Export and unpack the solution (see [deployment-guide.md § 7](deployment-guide.md#7-keep-the-repository-in-sync)).

### Tested

| Test | Result |
|---|---|
| Test harness: Healthy, At Risk (all three reasons), Closed, Data unavailable | Pass |
| Production build, no lint warnings | Pass |
| Real form, open deal "Cypress – store inventory" | Healthy, with correct dates |
| Real form, closed deal "Maple – cold-chain tracking" | Closed |
| Still to do | Rep A / Rep B journeys (own vs. another rep's deal), phone layout screenshot, keyboard and screen-reader check |

## 5. Problems we hit (and the fixes)

| Problem | Cause | Fix |
|---|---|---|
| `npm install` timed out on `@fluentui/react-icons` (EIDLETIMEOUT) | The icon package is huge and the network was slow | `overrides` in `package.json` points it at an empty local stub (`stubs/react-icons`). We don't use icons. Keep the `stubs` folder in Git, or `npm install` breaks. |
| Import failed: "platform library fluent_9_68_0 … not supported" | The template writes Fluent 9.68.0; Power Apps only accepts 9.4.0–9.46.2 in the manifest | Manifest declares `9.46.2`. Power Apps still loads its own newer Fluent at runtime. |
| `pac pcf push` crashed: `SolutionPackager.log` locked | A leftover build server held the log file | `dotnet build-server shutdown`, delete `obj\PowerAppsToolsTemp_vn`, push again |
| `npm.ps1 cannot be loaded` | PowerShell execution policy | `Set-ExecutionPolicy -Scope CurrentUser RemoteSigned` |
| Every deal showed **Closed** | Form bound `stateCode` to Status Reason | Bound to `statecode`; code accepts both (§2) |
| Two "Information" forms | Form saved with **Save as** | Layout moved to the original form (`fe5d64c8-…`), the copy deleted |
| Field duplicated, narrow panel with a lock icon | Last Progress On was on the form twice; the field was read-only | Removed the duplicate; panel field not locked (the control is read-only anyway, and PL02 blocks edits on the server) |
