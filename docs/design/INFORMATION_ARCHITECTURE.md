# Information architecture

Status: v1.0 — 2026-12-09. Implemented in `ViewModels/Infrastructure/Navigator.cs` (`NavigationCatalog`).

## 1. Navigation model

Seven task groups in a fixed order (WCAG 3.2.3). A page is listed when the account can use it in the
working unit (see ROLE_WORKFLOW_MATRIX.md); a group with no usable page is not shown.

| Group (screen label) | Page | Shown when the account can… | Shortcut |
|---|---|---|---|
| **My workspace** | My workspace | always | Ctrl+Home |
| **Stock and stores** | Current stock | read stock (`inv.stock.view`) | Ctrl+Shift+S |
| | Receive stock | record stock (§3) | Ctrl+Shift+R |
| | Issue equipment | record stock | Ctrl+Shift+I |
| | Return equipment | record stock | Ctrl+Shift+T |
| | Replace equipment | record stock | Ctrl+Shift+P |
| | All records (+ record detail) | read stock | — |
| | Item catalogue | always (reference data) | — |
| **Personnel and assignments** | Personnel | `per.manage` or `asg.manage` | — |
| | Who holds what | read stock, or personnel | — |
| **Maintenance and condition** | Defects and repairs | `mnt.record` / `mnt.manage` | — |
| | Report a defect | same | — |
| **Approvals and checking** | Waiting for approval | `apr.decide` | Ctrl+Shift+A |
| | Items that need checking | `rec.record` or stock read | — |
| **Reports and records** | Reports | `rpt.generate` | — |
| | Audit records | `aud.view` | — |
| **Administration** | Organization | user, role or settings management | — |
| | User accounts | `idn.user.manage` | — |
| | Roles and permissions | `idn.role.manage` | — |
| | Settings and lists | `adm.settings.manage` | — |
| | Backup and restore | `adm.backup.restore` | — |
| (top bar) | Display and language | always | — |

Global: F5 refresh · Alt+Left back · Ctrl+Shift+U change working unit.

## 2. Context and wayfinding

- **Working unit**: top-left of the top bar ("Working in Battalion › A Coy"); picker lists the hierarchy
  indented, searchable, current unit ticked. The last unit is remembered per username.
- **Breadcrumb**: *Group › Page*, hidden when it would repeat the title.
- **Back**: arrow beside the title (history of this session), Alt+Left.
- **Active page**: brass bar + tinted row in the rail.
- **Connection**: "Connected" chip in the top bar; a dedicated full-screen state when the service is not answering.

## 3. "Can record stock"

Recording requires `trx.document.create` (and, to post without approval, `trx.document.post`). The API has no
route that tells a user their own permissions (gap G-01). The client therefore:
1. requires stock read access on the unit;
2. when the account can read roles (`idn.role.manage`), reads its own grants and roles and requires a role
   that includes `trx.document.create`;
3. otherwise assumes it, and the API's 403 is shown in plain language if it is refused.

## 4. Screen hierarchy

```
Sign-in ─┬─ First-time setup (only while the API reports setup pending)
         ├─ Change password (mandatory after an administrator reset)
         └─ Shell
             ├─ My workspace ─► (tasks, figures → filtered lists, latest records → record detail)
             ├─ Current stock ─► holding facets
             ├─ Receive / Issue / Return / Replace ─► Check and confirm ─► Recorded ─► record detail
             ├─ All records ─► record detail (send / correct / cancel draft)
             ├─ Waiting for approval ─► request detail (+ full record) ─► approve / reject (confirmation)
             ├─ Items that need checking ─► difference detail ─► note / propose resolution
             ├─ Defects and repairs ─► start case / progress note / back in service / not repairable
             ├─ Reports ─► produce ─► history ─► save and open / check if current / produce again
             └─ Administration pages
```

## 5. Terminology (screen word ↔ backend concept)

| Screen | Backend |
|---|---|
| Record, record number | transaction document, document number |
| Recorded | `POSTED` |
| Waiting for approval | `SUBMITTED` / `PENDING` / `AWAITING_APPROVAL` |
| Who holds what / assignment | assignment |
| Items that need checking / difference | reconciliation discrepancy |
| Stock check | verification |
| Repair case | maintenance case |
| Kept at | store (physical location facet) |
| Owned by | owner unit facet |
| Custodian | custodian appointment/person facet |
| Given to | assigned person/team facet |
| Working unit | organizational scope of the request (`unitId`) |
