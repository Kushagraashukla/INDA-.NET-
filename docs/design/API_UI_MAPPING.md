# API ↔ UI mapping

Status: v1.0 — 2026-12-09. Client contracts: `src/Inventory.Desktop/Api/ApiContracts.cs`; typed routes:
`InventoryApi.cs`. Contract tests run the client against the real API (`ApiContractTests`).

## 1. Transport and cross-cutting behaviour

| Concern | API (verified in source) | Client |
|---|---|---|
| Address | Kestrel on 127.0.0.1, port `Api:Port` (5080) | `Api:BaseAddress` must be loopback (startup refuses otherwise); proxy use disabled |
| Session | `POST /api/session` → `{userId, mustChangePassword, token}` (Bearer transport); `DELETE /api/session` | token kept in memory only; `Authorization: Bearer` per request |
| Expiry | idle timeout (setting, default 30 min) → 401 | 401 on an authenticated call ends the local session and returns to sign-in with an explanation |
| Must change password | 400 `idn.password.change_required` on any guarded call | mandatory change-password screen before the shell |
| Errors | RFC 9457 problem details: `title`, `status`, `code` (400), `traceId` | `ApiException` (Network/Unauthorized/Forbidden/Rule/NotFound/Conflict/Server) → `UserMessage` (what / why / next / reference) |
| Duplicate submits | `Idempotency-Key` header (per user, method, path; 10 min) | one key per submission attempt and step; reused on retry |
| Paging | `skip`, `take` (≤ 200), `sort`, `desc`, `unitId`, `status`, `kind`, `search`, `from`, `to`, `userId` | `ListQuery` / `PagedList` with pager |
| Health | `GET /api/health` | connection check at start; full-screen "service not available" state |

## 2. Screen → routes

| Screen | Read | Write |
|---|---|---|
| Sign-in / setup / password | `GET /api/setup`, `GET /api/health` | `POST /api/setup`, `POST /api/session`, `DELETE /api/session`, `POST /api/session/password` |
| Shell / capabilities | `GET organization/units`; probes: `documents`, `approvals`, `personnel`, `reconciliation/discrepancies`, `reports` (unit), `maintenance/defects`, `users`, `roles`, `admin/settings`, `admin/audit`, `admin/backups` (`take=1`); `users/{me}/grants` + `roles` when readable | — |
| Reference data | `catalogue/item-types`, `catalogue/categories`, `lookups`, `organization/locations`, `organization/stores`, `personnel`, `organization/appointments`, `users` (when readable) | — |
| My workspace | `approvals?status=PENDING`, `documents?status=SUBMITTED|DRAFT`, `assignments?status=ACTIVE`, `reconciliation/discrepancies?status=OPEN|UNDER_INVESTIGATION`, `maintenance/defects?status=OPEN`, `stock/units/{id}/position`, `documents?sort=createdAt` | — |
| Current stock | `stock/stores/{id}/position`, `stock/stores/{id}/holdings`, `stock/units/{id}/position` | — |
| Receive stock | reference data | `catalogue/serialized-items`, `catalogue/lots`, `documents`, `documents/{id}/submit` |
| Issue equipment | `stock/stores/{id}/holdings` | `assignments`, `documents/{id}/submit` |
| Return / Replace | `assignments?status=ACTIVE`, `documents/{issueId}`, `stock/stores/{id}/holdings` (serial numbers) | `assignments/{id}/returns`, `documents/{id}/submit` |
| All records / detail | `documents`, `documents/{id}`, holdings (serial/lot numbers) | `documents/{id}/submit`, `/revise`, `/cancel` |
| Item catalogue | `catalogue/categories`, `catalogue/item-types` | — |
| Personnel | `personnel`, `assignments` | — |
| Who holds what | `assignments` | — |
| Waiting for approval | `approvals`, `documents/{subjectId}`, `approvals/{id}/eligible-approvers` | `approvals/{id}/decision` |
| Items that need checking | `reconciliation/discrepancies`, `reconciliation/verifications` | `discrepancies/{id}/notes`, `discrepancies/{id}/resolution` |
| Defects and repairs | `maintenance/defects`, `maintenance/cases`, `maintenance/inspections` | `maintenance/cases`, `cases/{id}/entries`, `/return-to-service`, `/close-not-rectifiable` |
| Report a defect | holdings of unit stores (serials) | `maintenance/defects` |
| Reports | `reports`, `reports/{id}`, `reports/{id}/file` | `reports`, `reports/{id}/regenerate` |
| Audit records | `admin/audit`, `admin/security-events` | — |
| Organization | `organization/level-types`, `units`, `locations`, `stores` | `organization/units`, `locations`, `stores` |
| User accounts | `users`, `users/{id}/grants` | `users`, `users/{id}/password-reset`, `users/{id}/status` |
| Roles and permissions | `roles`, `permissions`, `users` | `roles`, `roles/{id}/permissions` (POST/DELETE), `role-grants` |
| Settings and lists | `admin/settings`, `lookups` | `admin/settings/{key}`, `admin/lookup-values`, `admin/lookup-values/{id}/active` |
| Backup and restore | `admin/backups`, `admin/ledger-integrity` | `admin/backups`, `admin/backups/{file}/verify`, `admin/backups/restore` |

## 3. API routes not yet used by a screen

`organization/level-types` (POST), `organization/level-rules`, `units/{id}/move`, `units/{id}/level`,
`organization/appointments` (POST), personnel writes (`personnel` POST, postings, appointment holdings, teams,
flags), `catalogue/categories` (POST/move), `catalogue/item-types` (POST), identifiers, authorizations,
`documents/reversals`, `documents/{id}/lines` (PUT), periods, `approvals/rules`, maintenance configuration
(inspection types, templates, checklist items, schedules), inspections (create/record/submit), verification
writes (start, members, counts, complete), responsible person, `admin/terms`, `ledger-integrity/rebuild`.
These are available to administrators through the API and the demo script; screens are listed as next work in
IMPLEMENTATION_STATUS.md.

## 4. Gaps — capabilities the UI needs that the API does not provide

Documented, **not faked**. Each is a proposal; none was implemented in the backend (no backend change was authorised).

| ID | Gap | Effect today | Proposed API addition |
|---|---|---|---|
| G-01 | No "who am I" route (display name, own grants/permissions). | Capabilities discovered by probing; write permissions exact only for role managers. | `GET /api/session/me` → user, display name, active grants with permission codes and scope units. |
| G-02 | User names not readable without `idn.user.manage`. | Makers/requesters shown as "You" or "Another user (#ref)". | Include maker display name in document and approval list items, or a read-only `GET /api/users/names?ids=`. |
| G-03 | No serialized-item / lot lookup by id. | Serial numbers resolved from store holdings of the working unit only. | `GET /api/catalogue/serialized-items/{id}` and a search route. |
| G-04 | No teams list. | Issue to a team not offered. | `GET /api/personnel/teams?unitId=`. |
| G-05 | No outstanding quantity per issue line. | Return shows issued quantity; the API rejects over-returns. | Return `quantityOutstanding` on assignment lines. |
| G-06 | No list of inspection types, templates or schedules; no "due" query. | Upcoming/overdue inspections cannot be shown; inspections cannot be recorded from the client. | `GET` routes for types, templates (with items) and schedules with next-due dates. |
| G-07 | No approval request detail (steps, decisions, remarks). | Decided requests show status only. | `GET /api/approvals/{id}` with steps. |
| G-08 | No discrepancy / case detail (notes, entries, history). | Only list fields shown. | `GET` detail routes. |
| G-09 | No notifications route although `idn_notification` exists. | No notification bell. | `GET /api/notifications`. |
| G-10 | Approver-role vs `apr.decide`: users with `apr.decide` may still be ineligible. | Explained on screen via eligible-approvers. | Configuration guidance (B-02). |
