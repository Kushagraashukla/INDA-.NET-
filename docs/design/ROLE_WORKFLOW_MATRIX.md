# Role and workflow matrix

Status: v1.0 — 2026-12-09.

**Important:** the backend has **no fixed operational roles**. It seeds only `SYSTEM_ADMINISTRATOR` (setup) and
`APPROVER` (holds `apr.decide`; named by every seeded approval rule). Everything else is configured by an
administrator. The personas below are *design personas*; the demo roles (`STOREKEEPER`, `QUARTERMASTER`,
`COMMANDING_OFFICER`) are **demonstration configuration only** (tools/demo/Seed-DemoData.ps1), not proposed policy.

## 1. Permission catalogue → what the client shows

| Permission | Meaning (backend) | Client capability / screens |
|---|---|---|
| `inv.stock.view` (unit) | view stock positions | StockView → Current stock, All records, Who holds what, workspace figures |
| `trx.document.create` (unit) | create documents | RecordStock → Receive/Issue/Return/Replace (exact only when roles readable, §INFORMATION_ARCHITECTURE 3) |
| `trx.document.post` (unit) | post documents | not probed; needed when no approval applies — API refuses otherwise |
| `asg.manage` (unit) | issue on assignment, returns | needed by Issue/Return (API decides); also grants personnel read |
| `per.manage` (unit) | personnel records | PersonnelView → Personnel, person pickers |
| `apr.decide` (unit) | decide approval steps | ApprovalDecide → Waiting for approval |
| `mnt.record` / `mnt.manage` (installation-wide for lists) | maintenance | MaintenanceView → Defects and repairs, Report a defect |
| `rec.record` (unit) | stock checks, discrepancies | ReconciliationView → Items that need checking (stock read also allowed) |
| `rpt.generate` (unit) | reports | Reports |
| `aud.view` (installation-wide) | audit trail | Audit records, audit/security reports |
| `idn.user.manage` | accounts | User accounts |
| `idn.role.manage` | roles and grants | Roles and permissions |
| `adm.settings.manage` | settings, lookups, terms | Settings and lists |
| `adm.backup.restore` | backup/restore | Backup and restore |
| `org.manage` | organization | Organization actions (API decides; page shown to administrators) |
| `inv.catalogue.manage` | catalogue, serials, lots | **also required to register new serial numbers and lots during a receipt** (see decision B-03) |
| `inv.authorization.manage`, `trx.period.manage`, `trx.integrity.manage`, `apr.rule.manage` | — | no dedicated screen yet (records check is on Backup and restore) |

## 2. Personas → first screen and everyday tasks

| Persona (design) | Typical permissions | Sees first | Everyday tasks | Must not |
|---|---|---|---|---|
| **NCO / data-entry clerk** | stock view, document create, assignment, personnel | Workspace: four task buttons | Receive, Issue, Return, Replace; Who holds what | approve own entries (API: `apr.maker_checker`) |
| **Store personnel / storekeeper** | as above + maintenance record, stock checks | Workspace tasks + "Sent for approval", "Drafts not sent" | Receive with serials (needs catalogue permission, B-03), report defects | — |
| **Armourer** | maintenance record, stock view | Defects and repairs | Report defect, start repair case, progress notes, propose back-in-service | close own approval |
| **JCO / verifier** | `apr.decide` + `APPROVER` role, stock view | "Waiting for a decision" figure | Check submitted records, approve/reject with reason | decide own requests |
| **Quartermaster** | approver, stock view, reports, stock checks | Workspace attention figures | Approvals, items that need checking, reports | — |
| **Commanding officer** | approver, stock view, reports, audit view | Attention figures, stock split | Oversight, approvals, reports, audit | — |
| **Administrator** | setup administrator permissions | Administration group | Accounts, roles, grants, settings, backups | record stock (setup admin has no `trx.document.create`) |

## 3. Workflows → API routes

| Workflow | Steps in the client | API |
|---|---|---|
| Receive stock | form → check → `POST serialized-items`/`lots` (if new) → `POST documents` (RECEIPT draft) → `POST documents/{id}/submit` | posts at once or creates approval request |
| Issue equipment | form (person, store, available stock) → check → `POST assignments` (assignment + ISSUE draft) → submit | |
| Return equipment | choose active assignment → lines + condition → check → `POST assignments/{id}/returns` → submit | API rejects over-returns |
| Replace equipment | return as above → "Issue the replacement" → Issue pre-filled with the same person | two records |
| Approve / reject | queue → detail (`GET documents/{id}`) → eligibility (`GET approvals/{id}/eligible-approvers`) → confirm → `POST approvals/{id}/decision` | maker cannot decide |
| Correct a rejected record | record detail → *Correct and resend* (`revise`, back to draft) → send. Editing the lines of a draft is not yet offered by the client (the API supports it: `PUT documents/{id}/lines`) — next work | |
| Cancel a draft | record detail → reason → `POST documents/{id}/cancel` | |
| Report defect | choose serial held in unit stores → description → `POST maintenance/defects` | |
| Repair case | defect → start case → progress notes → back in service (approval) / not repairable | |
| Difference | note / propose resolution (`RECOVERED`, `ADJUSTED`, `WRITTEN_OFF`, `EXPLAINED`) → approval | adjusted/written-off need a posted document (API message) |
| Reports | choose → as-at / range / store / format → produce → save and open; check if current; produce again | |

## 4. Configuration finding (from the demonstration)

The seeded approval rules name the **`APPROVER` role** as the checker. A user with `apr.decide` in a custom role
but **without the `APPROVER` role** sees the queue but is not eligible (403 on decision). The client handles
this by asking the API for eligible approvers and saying "Your account is not one of the approvers for this
step". Administrators must grant `APPROVER` (or change the rules) — see decision B-02.
