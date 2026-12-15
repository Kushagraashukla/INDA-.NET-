# Kote SOP — Phase 0 gap report

Status: 2026-12-12 · branch `kote-sop-gap-fill` (from `main` @ `8f6c2ea`) · method: **code reading only** (no runtime test of
each screen). Where a status says "Partial" the evidence column names what exists; anything not named was not found.
Legend: **Exists** = requirement met · **Partial** = some of it · **Missing** = nothing found.

## 1. Stack detected (the repo wins over the prompt)

| Aspect | Found |
|---|---|
| Runtime / language | .NET 10 (`global.json` 10.0.404), C# latest, nullable on, warnings are errors |
| Architecture | Clean Architecture modular monolith: `Domain` → `Application` → `Infrastructure` → `Api`; WPF `Desktop` client; architecture tests enforce dependency direction |
| UI | WPF, MVVM, view-model-per-page (`PageRegistry`), `DataTemplate` per page, theme dictionaries (`Theme/*.xaml`), `Loc` + `Strings.en/hi.json`, light/dark, English + Hindi |
| Backend | ASP.NET Core minimal API, bound to `127.0.0.1:5080` only (ADR-13), bearer sessions, RFC 9457 errors, idempotency middleware |
| Data | SQLite + EF Core 10, one `InventoryDbContext`, **65 tables**, migrations with hand-written `SchemaObjects` (triggers), `row_version` concurrency |
| Auth | PBKDF2 passwords, role **grants** (user + role + unit scope + validity), permissions per role, lockout, idle timeout |
| Tests | xUnit v3 on Microsoft.Testing.Platform: UnitTests (incl. architecture), IntegrationTests (real SQLite files), Desktop.Tests — **495 passing** |
| Deployment shape | **One offline Windows PC**: desktop client ↔ loopback API ↔ one SQLite file. There is **no multi-dashboard / multi-device sync** |

Template screens to clone for new work: list → `RegisterViewModels.cs` + `RegisterPages.xaml`; workflow with steps →
`DemandViewModels.cs` + `PortalPages.xaml`; approve → `ApprovalsViewModel.cs`; checklist → `InspectionViewModels.cs`.

### Repo rules that constrain this work (`CLAUDE.md`)
1. "Never invent business requirements"; "never silently change the schema … any deviation is reported and approved first."
2. Ammunition = administrative accounting only (this agrees with the SOP's out-of-scope list).
3. Runtime stays offline; API stays on loopback.
4. Add no dependency without a clear need.

## 2. Strong foundations already present (do not rebuild)
- **Append-only ledger**: `trx_ledger_entry`, `aud_entry`, `aud_security_event`, `mnt_case_entry`, `rec_discrepancy_note`, `dmd_demand_event`
  are protected by `BEFORE UPDATE/DELETE` triggers; `trx_document` is frozen once `POSTED`/`CANCELLED`. Corrections use `REVERSAL`
  and `IDENTIFIER_CORRECTION` documents. → REQ-05-01 largely met.
- **Maker-checker** in `ApprovalService` (`apr.maker_checker`) and `DemandService`. → REQ-03-01 partly met.
- **Approval rules** per action (configurable), full audit trail, back-date limit (`BACKDATE_MAX_DAYS`).
- Serialized items with serial/identifier history, lots, holdings projection, stock checks (verifications) producing discrepancies,
  defects → repair cases → return to service (with approval), inspections with checklists and schedules, 18 report types (PDF/XLSX),
  backups, demand → approval → dispatch → incoming-receipt chain (new), soldier registration with verification chain (new).

## 3. Portal matrix (11 required)
Phase 1 added portal codes `ADJUTANT`, `INSPECTION_AUDIT`, `AMMUNITION`, `PRIVATE_ARMS`, `SOLDIER`, so roles can now be grouped into all the SOP portals; their screens come in Phase 2 onward. The repo originally had **6 role "portals"** (`PortalCodes`: Brigade, BattalionCommand, Quartermaster, KoteOperations, Armourer, Company). They
group role profiles; the screens are shared, with the task list varying per account. "Dashboards are the task list per account, not
separate layouts per appointment" (`IMPLEMENTATION_STATUS.md`).

| # | Portal | Status | Mapped to / gap |
|---|---|---|---|
| P1 Command | **Partial** | `BattalionCommand` profiles (CO, 2IC, Adjutant, SM): Approvals, Reports, Workspace. Missing: 12 control-points panel, monthly dashboard, Annex E minutes, "matters for CO" queue, order investigation/board |
| P2 Adjutant | **Partial** | `BN_ADJUTANT` role only; Organization page has appointments + holders. Missing: Reg 21 authorisation record, Kote orders file, proceedings/loss files |
| P3 Inspection & audit | **Partial** | Inspections, Stock count, Audit log pages exist but sit under other portals. Missing: 8 inspection types, §7.1 checklist, Annex C, certificates, Board of Survey, audit pack, automated audit checks |
| P4 QM | **Partial** | `QUARTERMASTER` profile: stock position, approvals, periods, reports. Missing: primary-vs-subsidiary accounts, bin cards, condemnation file, annual statement, repair demands |
| P5 Kote daily ops | **Partial** | `KOTE_*` profiles: Receive/Issue/Return/Replace, Transactions, Assignments, Dispatch. Missing: BOD/EOD checklists, daily summary, Annex B, handover |
| P6 Ammunition | **Missing** | No ammunition concept; lot-tracked consumables share the arms ledger |
| P7 Technical | **Partial** | `ARMOURER` profile: Maintenance, Report defect, Inspections. Missing: classification list, technical acceptance by authority, pre/post-training inspection |
| P8 Private arms | **Missing** | Nothing found |
| P9 Company / sub-unit | **Partial** | `COMPANY` profiles: Demands, Personnel, soldier registration. Missing: return chasing, sub-unit verification, weekly review |
| P10 Soldier self-service | **Partial (Phase 2)** | "Items on my charge" built: any account linked to a person record sees their own soldier page (holdings, custody history) with no permission needed; needs the soldier's account to be linked to a person. Still missing: acknowledge-on-device, report defect / loss / private-arms request (come with Phases 4, 6, 8) |
| P11 Admin / configuration | **Partial** | Users, Roles, Settings & lists, Backups, Organization, Approval rules, Periods. Missing: register nomenclature mapping, SOP library, interval settings for the calendar |

## 4. Role matrix (23 required)

| # | Role | Status | Mapped to |
|---|---|---|---|
| 1 | Higher HQ | Partial | `BDE_AUTHORITY` (Brigade authorising officer) + simulated external formation; no authority record |
| 2 | Technical authority / repair agency | Exists (Phase 1) | `TECH_AUTHORITY` |
| 3 | CO | Exists | `BN_CO`, `KOTE_CO` |
| 4 | 2IC | Exists | `BN_2IC` |
| 5 | Adjutant | Exists | `BN_ADJUTANT` |
| 6 | QM | Exists | `QUARTERMASTER` |
| 7 | Board / inspecting officer | Exists (Phase 1) | `BOARD_OFFICER` |
| 8 | Company Commander | Exists | `COY_COMMANDER` |
| 9 | Company 2IC | Exists (Phase 1) | `COY_2IC` |
| 10 | Orderly Officer | Exists (Phase 1) | `ORDERLY_OFFICER` (view/report only) |
| 11 | Training officer | Exists (Phase 1) | `TRAINING_OFFICER` |
| 12 | Subedar Major | Exists | `BN_SUB_MAJOR` |
| 13 | Company JCO | Exists | `COY_JCO` |
| 14 | Kote JCO | Exists | `KOTE_JCO` |
| 15 | Duty JCO | Exists (Phase 1) | `DUTY_JCO` (view/report only) |
| 16 | Ammunition custodian | Exists (Phase 1), permissions grow with Phase 5 | `AMMO_CUSTODIAN` |
| 17 | Private arms custodian | Exists (Phase 1), permissions grow with Phase 8 | `PRIVATE_ARMS_CUSTODIAN` |
| 18 | Kote NCO | Exists | `KOTE_NCO` |
| 19 | Armourer | Exists | `ARMOURER` |
| 20 | Storeman / QM staff | Exists (Phase 1) | `STOREMAN` |
| 21 | Duty NCO | Exists (Phase 1) | `DUTY_NCO` (view only) |
| 22 | Sub-unit Havildar | Exists (Phase 1) as new role `SUBUNIT_HAVILDAR` (the owner's retired `COY_HAVILDAR` stays retired; the prompt asks for the SOP role) | |
| 23 | Individual soldier | Partial (Phase 1) | `SOLDIER` role exists (no permissions until Phase 2 builds the portal); soldiers still have no login by default |
| — | (repo-only) Company NCO | not in SOP list | `COY_NCO` |

All existing role permissions are labelled **"Provisional profile (pending unit confirmation)"**; I have not verified each against
SOP §2. Permissions attach to **role grants for a user**, not to an **appointment** (see REQ-03-00).

## 5. Register matrix (24 + 14)

**Main registers:** Exists **2** (6 Demand file, 11 Inspection register) · Partial **11** (1, 2, 4, 7, 8, 9, 10, 12, 13, 16, 21) ·
Missing **11** (3 Handover, 5 Ammo account, 14/15 Private arms, 17 Condemnation, 18 Loss/damage, 19 Ammo expenditure, 20 Ammo ledger,
22 Kote orders file, 23 Observation tracker, 24 Supporting vouchers — vouchers are only a free-text `source_reference`).
**Additional 14:** Exists 1 (technical defect tracker = Defects list) · Partial 5 (bin/stock card ≈ holdings by store/lot; temporary
transfer; annual statement ≈ weekly/unit holdings report; pending issues ≈ overdue assignments + in-transit; stock verification) ·
Missing 8 (connected stores register, repair demand tracker, warranty file, Board of Survey, investigation file, ammo return docs,
training expenditure docs, appointment handover file).
Existing reports (18 codes) cover parade state, in/out, holdings, unit holdings, serial, assignment, maintenance, inspection, defects,
discrepancy, approval history, audit trail, security events, weekly return, demand, dispatch, in-transit, acceptance-pending.

## 6. Workflow matrix (22)
Partial **11**: W-01 receipt, W-02 issue, W-03 return, W-04 defect/repair, W-05 inspection, W-10 discrepancy (stock-check driven,
types differ from SOP), W-13 inspection, W-14 stock verification, W-16 transfer (dispatch/receipt), W-17 daily (parade state, tasks),
W-21 appointment holder change. Missing **11**: W-06 condemnation, W-07 training firing, W-08 ammunition, W-09 explosives,
W-11 ammo mismatch, W-12 loss/damage, W-15 sub-unit verification, W-18 weekly/monthly review, W-19 handover, W-20 private arms,
W-22 SOP revision. Step-level gaps are in `TRACEABILITY.md`.

## 7. Compliance defects / risks found in existing behaviour
| ID | Finding | SOP clause | Severity |
|---|---|---|---|
| D-01 **FIXED (Phase 1)** | `AuthorityReference` and `SourceReference` are **optional** on transactions (mandatory only for controlled items). SOP: no save without authority + voucher reference | #46, #54, §4.2 | High |
| D-02 **FIXED (Phase 1)** | **No acknowledgement** by the soldier on issue/return, or by the receiving authority, except dispatch receipts. A posted issue needs no acknowledgement | #52, #58, #64 | High |
| D-03 **FIXED (Phase 1)** | Serviceability is set through `mnt.record`, which the demo Storekeeper, Quartermaster and CO roles also hold, so non-armourers can change serviceability. SOP: armourer / technical authority only | #137, REQ-03-05 | High (to confirm by test) |
| D-04 **DEFERRED to Phase 7** (derivable from the two stored timestamps; becomes automated audit check #1) | Entry time vs transaction time are both stored (`CreatedAt`, `EffectiveAt`) and back-dating up to 7 days is allowed, but late entries are **not flagged** | #86, #162 | Medium |
| D-05 **FIXED (account level)** | Ammunition-like stock (lot-tracked consumables) shares the arms ledger and register; no separate account | #68, #178 | High |
| D-06 | Discrepancy types differ from SOP §8.1 (7 types vs 6 + `OTHER`); no preserve/lock of related vouchers; no Annex D fields; no CO order → board step | #99–112 | Medium |
| D-07 **PARTLY FIXED** (access moves with the appointment on handover; no in-session switcher) | Permissions follow the user's role grant, not the appointment; relieving a holder does not automatically move access | §2 rule | High |
| D-08 | No delete/edit path found on posted records (**good**). `DRAFT` documents can be cancelled and edited, which is acceptable pre-posting | §8 | None |

## 7a. Status after the local build (2026-12-12)
Built and tested (519 tests pass, 73 tables, 13 migrations, nothing committed or pushed): record controls, roles and portal codes, soldier self-service,
supporting vouchers register, condemnation, training firing with pre/post inspections, loss and damage reporting, handover, private arms,
document library and SOP revision, automated audit checks and audit pack, daily summary, ammunition account, training register.
**Since then:** pending tracker, calendar, control points, monthly dashboard and authorisation register reports; write-off needs an approved
condemnation or closed loss report (`REQUIRE_WRITEOFF_BASIS`); ammunition mismatch raises a discrepancy at once (W-11); a document with an open
discrepancy cannot be reversed (REQ-05-09); registers can be renamed or switched off through terms (REQ-08-01); the loss-inquiry limit is the
setting `LOSS_INQUIRY_DAYS`; desktop lists for private arms and handovers.
**Still open:** separate ammunition ledger (D-05 stays report-level; a second ledger would need a design decision on the single-ledger posting
engine); Annex D export and Annex E minutes; desktop actions for firings and for linking a verification to a handover; W-15 is served by the
ordinary verification on a sub-unit (no separate record); appointment-based permissions and switcher (D-07); TRACEABILITY.md not yet at 100%.

## 8. Decisions needed from the product owner (they change what I build)
1. **Schema approval.** `CLAUDE.md` forbids schema changes without approval. This SOP needs roughly 25–35 new tables (ammunition,
   private arms, handover, observations, authorities, orders, audit checks, calendar…). Approve in principle, or approve per phase?
2. **Appointment switcher vs the repo's "no profile switching" decision** (documented in `IMPLEMENTATION_STATUS.md`). REQ-03-00 asks for
   a switcher; the repo owner removed one deliberately. Which wins?
3. **Sub-unit Havildar** (SOP role 22) was removed by the repo owner. Re-add it as a role?
4. **Offline "multi-dashboard sync" (REQ-05-12, T-140)** does not match this app's shape (one PC, one SQLite file). Skip, or is a
   multi-PC mode planned?
5. **Soldier self-service (P10)** needs soldiers to have logins. Give each soldier an account, or run it as a kiosk where the Kote
   NCO signs in and the soldier confirms by PIN?
6. **Scope/phasing.** The prompt is ~12 phases of work. Do you want me to go phase by phase, stopping for review after each? I
   recommend starting with Phase 1 (D-01, D-02, D-03, D-04 fixes and role/permission corrections).
