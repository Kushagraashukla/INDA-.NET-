# Implementation status — Command Ledger

Status: 2026-12-11. UX, personnel and controlled-inventory upgrade (uncommitted working tree on top of `56faee1`).

## What changed in this phase
- **No profile switching.** An account acts with its own valid grants; there is no portal/profile picker or switch route.
- **Havildar removed.** New installations seed no Havildar profile; upgrades end Havildar grants, add Company NCO grants and
  deactivate the role (history kept). The military *rank* "Havildar" remains in the rank list.
- **Soldiers.** Register into company/platoon, verification chain, profile with holdings, custody and posting history, edit,
  transfer, deactivate. Hierarchy: Brigade > Battalion > Company > Platoon > Soldier.
- **Controlled items.** Authorisation reference required, always a second person, serial or lot tracking.
- **Catalogue pictures** (optional upload; placeholder otherwise; no external images are shipped).
- **Simulated higher formation** after Brigade authorisation, clearly marked SIMULATED.
- **Step list** (done / current / pending, responsible office) on demands, records and soldier records.
- **Dates** `dd MMM yyyy`, time `HH:mm` everywhere; tables wrap text and widen instead of clipping.

## Pending unit confirmation (all configurable)
| Item | Where |
|---|---|
| Soldier verification: Company JCO verifies, Company Commander authorises | Approval rules `PER.REGISTRATION` |
| Demand chain, onward distribution | Approval rules |
| Portal profile permissions (Company NCO now also records personnel) | Roles |
| Controlled-item safeguards `CONTROLLED_ITEM_SAFEGUARDS`; which items are controlled | Settings, catalogue |
| `EXTERNAL_FORMATION_SIMULATION` | Settings |
| `TECHNICAL_ACCEPTANCE_*` (no inspection type configured: serial/lot items received by dispatch stay blocked) | Settings |
| Equipment categories and models (demo records only) | Catalogue |
| Hindi wording | Official translator |

## Known limitations
- Wide tables scroll sideways at 1366 px (catalogue, personnel).
- Catalogue categories are seeded only in the demo, not by the installer.
- No picture is shipped for any item.
- Dashboards are the task list per account, not separate layouts per appointment.
- Controlled stores have no separate reconciliation screen; the general stock check and reports are used.

## Demo
`tools\demo\Seed-DemoData.ps1` on an empty database. Accounts: `admin`/`Demo-Admin-2026`, `store.clerk`/`Demo-Clerk-2026`,
`qm.officer`/`Demo-QM-2026`, `co.viewer`/`Demo-View-2026`; portal accounts (`bde.auth`, `bn.co`, `bn.2ic`, `bn.adjt`, `bn.sm`,
`armourer`, `coy.cdr`, `coy.jco`, `coy.nco`, `kote.co`, `kote.nco`) use `Demo-Portal-2026`.
