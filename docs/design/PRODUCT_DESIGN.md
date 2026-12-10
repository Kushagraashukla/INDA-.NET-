# Product design — Command Ledger desktop client

Status: v1.0 — 2026-12-09.

## 1. What it is

A Windows desktop client (WPF, .NET 10) for the existing InventorySystem API. It records receipts, issues,
returns and replacements, shows who holds what, routes controlled actions to a second person for approval,
surfaces items that need checking and equipment needing repair, produces the official reports, and gives
administrators the configuration screens. **All data and every rule come from the API**; the client contains
no business logic of its own and never opens the database (enforced by an architecture test).

Product name used on screen: **Command Ledger** — *Inventory and Accountability System*.

## 2. Design principles (in priority order)

1. **Task words, not system words.** "Receive stock", "Who holds what", "Items that need checking",
   "Waiting for approval". Backend codes are translated (`POSTED` → *Recorded*, `SUBMITTED` → *Waiting for approval*).
2. **The working unit is always visible** (top bar, "Working in …") and everything on screen applies to it.
3. **Nothing is claimed that the API did not confirm.** Figures that cannot be read show "—", never 0;
   a submitted record shows *Waiting for approval*, never *Recorded*; demo data is labelled "(Demo)".
4. **Check before it counts.** Consequential actions go through *Enter details → Check and confirm →
   Recorded*, or a confirmation dialog that lists the affected record and the consequence.
5. **Accountability facts stay separate:** owned by (unit), kept at (store), custodian (appointment/person),
   given to (assignee) — shown side by side, never merged into one "location".
6. **Maker and checker are different people.** The approval screen explains why a user may not decide
   instead of showing a button that would fail.
7. **Recognition over recall; one primary action per region; nothing essential on hover.**
8. **Calm, institutional, precise.** Military character from structure, rules, typography and restraint.

## 3. Key decisions and rationale

| # | Decision | Alternatives considered | Why |
|---|---|---|---|
| D1 | **WPF client calls the local API** (ADR-14 option A), per the brief. | In-process Application host (option B). | Single security boundary; client cannot bypass authorization; the API is the tested contract. |
| D2 | **Capabilities read from `GET /api/session/me`** (own grants, permissions, scope; added in the integration phase). | Probing guarded list routes (phase 1 approach, retired). | One request; exact write permissions. Used only to show or hide screens — the API still decides every action. |
| D3 | **Navigation hides pages the account cannot read**, and the workspace lists "What you can do here". | Show disabled items with locks. | Less clutter for operators; the access panel removes the confusion of missing items. |
| D4 | **One efficient form + review step** for stock workflows (not a multi-page wizard). | Wizard per field group. | Repeated daily tasks must be fast; review step gives error prevention (GOV.UK *check answers*). |
| D5 | **Idempotency key per submission attempt**, reused on retry; steps already completed in an attempt (registered serials, created draft) are reused. | New key per click. | Prevents duplicates from double clicks or lost responses, using the API's `Idempotency-Key` support. |
| D6 | **Replacement = return + separate issue**, guided ("Issue the replacement" after the return is recorded). | Single combined "swap". | This is how the backend models it; nothing is moved automatically. |
| D7 | **Persistent notification strip** for outcomes (not a disappearing toast). | Toasts. | Users with limited experience need time to read the reference number. |
| D8 | **JSON string tables** (en/hi) with live switching; key parity enforced by tests. | .resx satellites. | Simple for translators, no satellite deployment; tests guarantee no missing Hindi key. |
| D9 | **Light institutional theme primary**, restrained dark theme optional; text size 100/115/130 %. | Dark default. | Readability in offices/stores; accessibility. |
| D10 | **Exact "can record stock" only when roles are readable**; otherwise assumed and decided by the API. | Always assume. | The setup administrator (no `trx.document.create`) is no longer offered tasks they cannot perform. |

## 4. Screens implemented

Sign-in · first-time setup · mandatory/voluntary password change · service-unavailable state · application
shell (command rail, top bar, working-unit picker, account menu, notification strip, breadcrumbs) · My
workspace (tasks, needs-attention figures, stock split, latest records, access, session activity) · Current
stock (by store / by owner, facet detail) · Receive stock · Issue equipment · Return equipment · Replace
equipment · All records + record detail (send / correct and resend / cancel draft / edit draft lines / reverse) · Item catalogue (with category and item-type maintenance) ·
Personnel (with registration and posting) · Who holds what · Defects and repairs · Report a defect · Inspections (due list, record, checklist, submit) · Stock check (book vs counted, complete) ·
Waiting for approval · Items that need checking · Reports · Audit records · Organization · User accounts ·
Roles and permissions · Accounting periods · Approval rules · Settings and lists · Backup and restore (incl. records check) · Display and language (Hindi marked as a working translation awaiting official review).

Screenshots of the running application (1366 × 768, demonstration data): `docs/design/screenshots/`.

## 5. What the product deliberately does not do

- No offline entry or synchronisation (the client works only while the local API answers; it says so).
- No invented figures, schedules, approval transitions or automatic transfers.
- No business rule duplicated in the client beyond input checks that save a round trip (required fields,
  whole positive numbers, date not in the future); the API re-validates everything.
- No Hindi PDF/Excel output claim — reports are produced in English (stated on the Reports screen).
