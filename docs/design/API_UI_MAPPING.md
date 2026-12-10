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
| Shell / capabilities | `GET /api/session/me` (identity, display name, active grants with permission codes and scope units), `GET organization/units` | — |
| Reference data | `catalogue/item-types`, `catalogue/categories`, `lookups`, `organization/locations`, `organization/stores`, `personnel`, `organization/appointments`, `users` (when readable) | — |
| My workspace | `approvals?status=PENDING`, `documents?status=SUBMITTED|DRAFT`, `assignments?status=ACTIVE`, `reconciliation/discrepancies?status=OPEN|UNDER_INVESTIGATION`, `maintenance/defects?status=OPEN`, `stock/units/{id}/position`, `documents?sort=createdAt` | — |
| Current stock | `stock/stores/{id}/position`, `stock/stores/{id}/holdings`, `stock/units/{id}/position` | — |
| Receive stock | reference data | `catalogue/serialized-items` and `catalogue/lots` with `receivingUnitId`, `documents`, `documents/{id}/submit` |
| Issue equipment | `stock/stores/{id}/holdings`, `personnel/teams?unitId=` (issue to a team) | `assignments`, `documents/{id}/submit` |
| Return / Replace | `assignments?status=ACTIVE`, `assignments/{id}/lines` (outstanding per line), `stock/stores/{id}/holdings` | `assignments/{id}/returns`, `documents/{id}/submit` |
| All records / detail | `documents`, `documents/{id}` (with maker name), holdings (serial/lot numbers) | `documents/{id}/submit`, `/revise`, `/cancel`, `documents/{id}/lines` (PUT, draft edit), `documents/reversals` |
| Item catalogue | `catalogue/categories`, `catalogue/item-types` | `catalogue/categories` (POST), `catalogue/item-types` (POST) — `inv.catalogue.manage` only |
| Personnel | `personnel`, `assignments` | `personnel` (POST), `personnel/{id}/postings` (POST) |
| Who holds what | `assignments` | — |
| Waiting for approval | `approvals` (with requester name), `approvals/{id}` (steps and decisions), `documents/{subjectId}`, `approvals/{id}/eligible-approvers` | `approvals/{id}/decision` |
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

| Inspections | `maintenance/schedules?unitId=` (due list), `maintenance/inspections`, `maintenance/inspections/{id}`, `maintenance/inspection-types`, `maintenance/templates` | `maintenance/inspections` (POST), `inspections/{id}/items`, `inspections/{id}/submit` |
| Stock check | `reconciliation/verifications/{id}` (book vs counted lines), holdings (lots) | `reconciliation/verifications` (start), `verifications/{id}/counts`, `verifications/{id}/complete` |
| Accounting periods | `periods?unitId=` | `periods/next`, `periods/{id}/close`, `periods/{id}/reopen-request` |
| Approval rules | `approvals/rules`, `roles` | `approvals/rules` (POST) |

## 3. API routes not yet used by a screen

`organization/level-types` (POST), `organization/level-rules`, `units/{id}/move`, `units/{id}/level`,
`organization/appointments` (POST), personnel appointment holdings, team maintenance and flags, category move,
identifiers, item authorizations, maintenance configuration writes (inspection types, templates, checklist
items, schedules), verification members, responsible person, `admin/terms`, `ledger-integrity/rebuild`.
These remain available to administrators through the API and the demo script.

## 4. Gaps — capabilities the UI needs that the API does not provide

Closed in the integration phase (backend additions, each covered by integration tests in
`tests/Inventory.IntegrationTests/Api/DesktopSupportEndpointsTests.cs`):

| ID | Gap | Resolution |
|---|---|---|
| G-01 | No "who am I" route. | `GET /api/session/me`: own identity, display name, active grants with permission codes and scope. The client no longer probes. |
| G-02 | Requester names not readable without `idn.user.manage`. | `makerName` on document and approval list items and on document detail (only for records the caller may already read). |
| G-03 | Serials of new receipts needed catalogue-manager rights. | `receivingUnitId` on serial/lot registration: allowed with `trx.document.create` on that unit; uniqueness and tracking mode still enforced. Lookup by id remains via holdings. |
| G-04 | No teams list. | `GET /api/personnel/teams?unitId=`. |
| G-05 | No outstanding quantity per issue line. | `GET /api/assignments/{id}/lines` with issued, returned and outstanding. |
| G-06 | No inspection types, templates, schedules or inspection detail. | `GET maintenance/inspection-types`, `templates`, `schedules?unitId=`, `inspections/{id}`. |
| G-07 | No approval request detail. | `GET /api/approvals/{id}` with steps, decider names and remarks (maker or eligible approver only). |
| —    | No stock-check detail; no rule list. | `GET reconciliation/verifications/{id}`, `GET approvals/rules`. |

Still open (documented, not faked):

| ID | Gap | Effect today | Proposed API addition |
|---|---|---|---|
| G-08 | No discrepancy / case detail (notes, entries, history). | Only list fields shown. | `GET` detail routes. |
| G-09 | No notifications route although `idn_notification` exists. | No notification bell. | `GET /api/notifications`. |
| G-10 | Users with `apr.decide` are eligible only if an approval rule names their role. | Explained on screen via eligible-approvers. | Configuration: grant `APPROVER` (default) or name roles in Approval rules. |
