# W3 Revision 5 — Changelog and Final Verification

17 Dec 2026. Documentation only.

## Changes to `W3_POLICY_DECISIONS.md`
1. Header: revision 5, status "NOT READY FOR IMPLEMENTATION", pointer to the sheet and this log.
2. Section 6D, T1-P1 rewritten: `return_document_id` and new `return_document_line_id` on the line; request-level `assignment_id`, `return_document_id`, `soldier_acknowledgement_id` removed (summary `soldier_acknowledged_at` kept); line statuses exactly EXPECTED, RECEIVED, POSTED, CANCELLED; lookup columns as value-id FKs; full FK/CHECK/index list; partial unique index; concurrency paragraph; CHECK-widening note updated from "requires verification" to the verified precedent.
3. Section 6: new register rows R-A to R-E, all PENDING.
4. New section 6F: R-A to R-E with options, consequences, dependencies, approving authority (left for the authority to name) and evidence fields.
5. New section 7A: classification into P1 mandatory, P1 release, P2/P3/P5/P6 future and optional connected-stores; D4, D5, D6, D8 confirmed not to block P1. Section 7 row updated to add R-C.
6. Not changed: sections 4, 6C and 8A still show older wording (for example the section 4 status list); the header says 6D/6F win. Amending them is a follow-up.

## New files
`W3_P1_AUTHORITY_APPROVAL_SHEET.md` (every item PENDING, name/reference/date blank); this file.

## Verification
| Check | Result |
|---|---|
| No authority decision invented | Every decision field is blank or listed as options; "proposed interpretation" is labelled engineering advice |
| No approval marked approved | All rows and sheet items read PENDING (0 of 14 mandatory recorded) |
| No migration, schema, permission or source change | Only three `.md` files were written or edited this task; no tool touched `src`, `tests`, migrations or seeders |
| W1/W2 untouched | No file under W1/W2 code or reports edited |
| No commit/push | None made; directory is not a git repository |
| Services/ports/demo data | Not touched |

Note: R-C was added to the mandatory list by engineering classification (the brief names accounting, approval and posting but not their order); the authority may reclassify it.

**Verdict: NOT READY FOR IMPLEMENTATION** until the mandatory approvals are recorded by the authority.
