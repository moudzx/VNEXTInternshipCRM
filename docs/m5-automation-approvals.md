# M5: Automation and deal approval

Four Power Automate flows and one Custom API. The flows move information; the plug-ins still decide every business rule.

| Part | What it does |
|---|---|
| **WF00-Notify** | Child flow. Sends one in-app notification (the bell) and returns `sent` and `detail` |
| **WF01-Post-qualification follow-up** | Creates one follow-up Task when a Lead is qualified and tells the owner |
| **WF02-Daily reminders** | Reminds owners of due work and tells the manager about long-overdue work |
| **WF04-Commercial approval** | Sends an approval request to the manager and records the answer |
| **`vn_ManageDealApproval`** (EXT13) | Submit, RecordDecision and Cancel for deal approvals |

There is no WF03: the SRS defines exactly these four flows.

**Notifications are in-app, not email.** The environment has no Exchange mailboxes. Only WF00 would change if email is added later.

## Deal approval, step by step

1. A deal needs approval when its Total is at least `vn_ApprovalAmount` (50,000 USD) or a line discount is above `vn_ApprovalDiscount` (10%). A message at the top of the Opportunity form says so.
2. At Propose or Close, the rep clicks **Submit for Approval**. The server finds the deal owner's manager, saves a Pending request with the current Total and discount, and links it to the deal.
3. WF04 creates an approval for that manager and notifies them. They answer under **Approvals** in Power Automate.
4. WF04 passes the answer to `RecordDecision`. The plug-in checks it and saves Approved or Rejected. WF04 tells the owner.
5. After approval, the deal can be marked Won from Close.

Submitting is a button, not automatic, because prices can still change after a deal passes a limit. Each line change would otherwise cancel one request and send another.

| Result | Meaning | Next step |
|---|---|---|
| Pending | Waiting for the manager | Wait, or a Sales Administrator cancels it |
| Approved | Current approval | Mark Won. A line change cancels the approval |
| Rejected | Final; the comment is kept | Add or remove a line, then submit again |
| Superseded | A line changed after submitting | Submit again |
| Cancelled | A Sales Administrator cancelled it | Submit again |

## `vn_ManageDealApproval` (EXT13)

Bound to **Opportunity**. Class `ManageDealApprovalPlugin`.

| Request | Type | Submit | RecordDecision | Cancel |
|---|---|---|---|---|
| `Operation` | String | `Submit` | `RecordDecision` | `Cancel` |
| `ExpectedRowVersion` | String | ✓ | – | ✓ |
| `RequestId` | Guid | not allowed | ✓ | ✓ |
| `ResponderEntraId` | String | – | ✓ | – |
| `Outcome` | String | – | `Approve` or `Reject` | – |
| `Comments` | String | – | required for Reject, max 2,000 | – |

Response: `RequestId`, `Result`, `Accepted`, `Reason`, `CorrelationId`.

- **Submit:** the deal owner, or a Sales Manager in the same business unit. A Sales Administrator cannot submit. Nobody can choose the approver.
- **RecordDecision:** only the flow account in `vn_AutomationWorkerId`. The parameters alone are not trusted: the plug-in also looks for the manager's own response in the Approvals tables, linked to this request (`ApprovalConnectorService`). **WF04 must keep the request id in the approval's Item link**, because that is how the response is matched.
- **Cancel:** only a Sales Administrator, only the current Pending request.
- A late or outdated answer returns `Accepted = false` with a reason and changes nothing. Repeating a saved decision is safe.
- Won needs a current Approved request whose responder is the assigned manager.

## Flows

| Flow | Starts when | Main safety rule |
|---|---|---|
| WF00 | Called by another flow | Never retries a send; a failure is returned, not hidden |
| WF01 | A Lead becomes Qualified | The Task key `postqual:<lead id>` is unique, so a second run cannot create a second Task |
| WF02 | Every day at 09:00 UTC | One message per owner per day; owners without a manager make the run end as Failed |
| WF04 | An Approval Request is created | Stops unless the request is Pending and current; the approval is created without retries |

**WF02** lists open Leads whose follow-up is due and open Tasks and Phone Calls due today or earlier. Work that is `vn_EscalationDays` (7) or more days overdue also goes to the owner's manager.

**WF04** waits up to 28 days for an answer.

## Accounts, connections and settings

| Item | Purpose |
|---|---|
| Connection reference `vn_VNEXTDataverseWorker` | Dataverse for all flows, as the application user "Automation Worker" (service principal) |
| Connection reference `vn_VNEXTApprovals` | Approvals connector, WF04 only |
| Role **VNEXT Automation Worker** | The only role of the Automation Worker |
| `vn_AutomationWorkerId` | `systemuserid` of the Automation Worker |
| `vn_ApprovalAmount`, `vn_ApprovalDiscount` | Approval limits: 50000 USD and 10% |
| `vn_EscalationDays` | Days overdue before the manager is told: 7 |

The Worker's client secret is stored only in the connection. It is not in the solution or in this repository.

Role changes: the sales roles can read and dismiss their own notifications; **VNEXT Internal Writer** also reads currencies and links users and currencies to approval requests.

## If something fails (runbook)

Open the flow in Power Automate, select the failed run under **28-day run history**, and look at the step marked red. The plug-in message carries a CRM code and a correlation id.

| Situation | What to do |
|---|---|
| WF04 failed, or the answer was not saved | The deal stays Pending and cannot be Won. A **Sales Administrator** clicks **Cancel Approval**; the rep submits again. Never edit the request by hand (the server refuses it) |
| Manager rejected without a comment | Same as above. The plug-in refuses a rejection without a comment, and the Approvals page does not enforce it |
| Submit says the owner has no manager | Set **Manager** on the owner's user record, then submit again |
| WF02 failed with `REMINDERS` | Read the message. Usually an owner with overdue work has no manager. The other messages were still sent |
| WF01 failed before the Task was created | Resubmit the run. The Task key prevents a duplicate |
| WF01 failed after the Task was created | No resubmit needed; only the message is missing |
| A flow stopped starting | Check that it is **On** and that its connections show **Connected** |
| The Worker's secret expired | Create a new secret in Entra and update the "VNEXT Dataverse Worker" connection. Do not put it in chat, files or git |

Do not resubmit a WF04 run to "try again": it could create a second approval. Cancel and submit again instead.

## Set up in a new environment

1. Import the solution. Create an application user for the flows and give it only **VNEXT Automation Worker**.
2. Set `vn_AutomationWorkerId` to its `systemuserid`.
3. Create the two connections and select them for the connection references.
4. Turn on WF00 first, then WF01, WF02 and WF04.
5. Set **Manager** on every sales user, and turn on in-app notifications for the app.

## Test results (24 December 2026)

| Test | Result |
|---|---|
| WF00: message sent; unknown recipient reported as not sent | Passed |
| WF01: one Task with the right key, date and owner, plus the message | Passed |
| WF02: manual run sent two reminders and one escalation, and reported the owner without a manager | Passed |
| Submit at the wrong stage, below the limits, by another rep, another BU's manager or the Worker | Refused (CRM007, CRM022, CRM013) |
| Two Submits at the same moment; Submit while Pending | One request only; CRM012 |
| Old row version | CRM021 |
| Decision sent by a rep, a manager or an administrator, or by the Worker without a real answer | Refused (CRM013) |
| Direct edit of a request | Refused |
| Cancel by a rep or manager; Cancel by a Sales Administrator | Refused; accepted |
| Line change while Pending | Request Superseded and unlinked |
| Won without approval | CRM012 |
| **Real approval:** Manager A approved a 60,060 USD deal; the request became Approved, Rep A1 was told, and the deal was marked Won | Passed |
| Submit because of a 15% discount on a small deal | Passed |
| **Real rejection** with a comment ("TEST approval reject-me") | **Pending**: waiting for Manager A |
| **Late answer** ("TEST approval late-answer", already Superseded) | **Pending**: waiting for Manager A |
| Submit again after a rejection and a line change | **Pending** |
| WF02 scheduled run | **Pending**: first run 25 December, 09:00 UTC |

Still to add: screenshots of the approval, the notifications and the flow runs.
