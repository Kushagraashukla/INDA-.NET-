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

## Update of 2026-12-28 (ammunition portal accounts)
Schema now up to migration 20261225185300_AddAmmunitionAccountsObjects. Four ammunition accounts were added (password **Test@1234**, demo only), each granted at the top unit including subunits:
`amm.custodian` (AMMO_CUSTODIAN), `amm.training` (TRAINING_OFFICER), `amm.recv` (AMM_RECEIVING_AUTHORITY), `amm.checker` (AMM_INDEPENDENT_CHECKER).
They are listed in the Development quick-login dropdown. All other accounts and data are unchanged.
