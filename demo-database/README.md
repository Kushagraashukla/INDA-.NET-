# Demo database (fictitious data only)

SQLite file with the demonstration data from tools/demo/Seed-DemoData.ps1 (schema up to migration 20261211083058_ExternalStageAndItemImage).
It is committed with `git add -f` although *.db is ignored. Demo accounts only; never use real data or reuse these passwords.
To use it: copy it, set `Database__Path` to the copy, and start the API.

## Snapshot of 2026-12-22 (workflow test state)
Contains the W1 (permanent issue) and W2 (daily duty) test runs. All the test accounts below use the password **Test@1234**
(demo only): `admin`, `w1.hav`, `w1.coyjco`, `w1.cdr`, `w1.kjco`, `w1.qm`, `w1.sm`, `w1.2ic`, `w1.co`, `w1.knco`,
`w1.armourer`, `w1.approver`, `w1.adjt`, `w1.dual`, `w1.delegate`, `w1.bhav`.
Free for a new duty test: binocular `BN-7X50-507`. Step-by-step guides: see the W1 and W2 walkthrough pages.
This snapshot was taken before the W4 repair migrations (up to 20261211083058); the API applies the newer migrations to your copy automatically on start.

## Snapshot of 2026-12-29 (`inventory-demo-aniket.db`)
Fictitious data only. Fully migrated (includes the weapon Asset IDs: 109 weapons such as `RFL/WPR/000001`, `OPT/OPB/000001`) and has the W1-W8/W11 test users.
Passwords: **Test@1234** (the `w8.*` accounts: `Test@5678`); `coy.nco` / `coy.jco` for the Daily weapon issue and phone scanner.
Use it as above: copy it, set `Database__Path` to the copy, start the API, then print barcodes from Current stock -> Print barcodes and scan with the EkBharat scanner (`scanner/README.md`).

## Single battalion / single company (`inventory-demo-aniket.db`)
The demo now has exactly one brigade, one battalion (`DEMO-BN`) and one company (`DEMO-A`, Alpha Company); no other companies or platoons exist in the data
(the organisation feature itself is unchanged, so more units can be created later). Postings, approvals and roles that pointed at the removed units were moved to `DEMO-A`.
