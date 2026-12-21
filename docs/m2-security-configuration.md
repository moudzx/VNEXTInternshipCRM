# M2: Security Configuration

## Security Roles

Three custom Dataverse security roles were created:

- Sales Representative
- Sales Manager
- Sales Administrator

All three roles were based on Basic User.

Their table privileges were configured according to SRS §6.1.

## Business Units

Three Business Units are configured:

- Root Business Unit
- Sales A
- Sales B

Sales A and Sales B are siblings under the Root Business Unit.

## Test Users

| User | Business Unit | Manager |
|---|---|---|
| Rep A1 | Sales A | Manager A |
| Rep A2 | Sales A | Manager A |
| Manager A | Sales A | — |
| Rep B1 | Sales B | Manager B |
| Manager B | Sales B | — |
| Sales Admin | Root | — |

All six users have Basic User and their corresponding custom sales role.

## Opportunity Business Process Flow

The generated `Opportunity Sales Process` table was found after activating the BPF.

Its privileges were configured for all three sales roles:

- Read: Organization
- Create, Write, Delete, Append, Append To, Assign, Share: None

## Hierarchy Security

Hierarchy Security remains disabled.

## M3 Changes (December 2026)

| Role | Change | Reason |
|---|---|---|
| Sales Representative | Contact: Create Basic, Read Organization, Write Basic, Append Basic, Append To Organization | Reps create Contacts during qualification and must see existing Contacts to reuse them |
| Sales Administrator | Approval Request: Read Organization | Admins review approvals across business units |

The Opportunity Sales Process (BPF) privileges stay read-only for all three roles. BPF records are written only by the internal writer user (see `docs/architecture.md` §4.2).

### Verified in M3

- Business unit isolation: Rep A2 (same BU, not owner) and Manager B (other BU) are both refused write access to Rep A1's Opportunity. Rep B1 can't qualify a Sales A Lead (CRM013).
- Runtime BPF access: Qualify creates exactly one BPF instance, and Advance moves it. Users can't create or edit BPF records directly.
- Reps can't create Products (platform privilege error); the Sales Admin can.

Limitation 2 below is now resolved. Limitation 3 is resolved for the BPF.

## Updates (21–22 December 2026)

| Change | Detail |
|---|---|
| Internal writer role | New role **VNEXT Internal Writer** for the application user "VNEXT CRM Internal Writer" (see [architecture.md § 4.2](architecture.md#42-which-identity-does-what)). Includes Append To on Process, which BPF writes need. |
| Manager Overview | Only managers and admins see it: the navigation item requires Assign on Opportunity (reps don't have it), and the dashboard is limited to Sales Manager, Sales Administrator and System Administrator. Data access is unchanged; lists always apply record security. |
| Account / Contact | Ownership no longer cascades from Account to its Contacts. |

## Known Limitations

1. Task and Phone Call tables were not available in the security-role editor. Activity Pointer privileges were configured instead. Task/Phone Call-specific privileges remain unverified.
2. Business Unit data isolation and record-level visibility have not been independently tested.
3. The generated BPF table privileges have been configured, but runtime BPF access has not been independently verified.

## App Access

VNEXT CRM was shared with all six test users.

All six users successfully opened the app and its pages using the direct app URL.

## Status

M2 security configuration documented. Remaining limitations must be considered during integration testing.