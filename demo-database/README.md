# Demo database (fictitious data only)

SQLite file with the demonstration data from tools/demo/Seed-DemoData.ps1 (schema up to migration 20261211083058_ExternalStageAndItemImage).
It is committed with `git add -f` although *.db is ignored. Demo accounts only; never use real data or reuse these passwords.
To use it: copy it, set `Database__Path` to the copy, and start the API.
