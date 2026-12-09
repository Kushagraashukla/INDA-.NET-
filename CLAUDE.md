# InventorySystem — engineering rules for Claude

Offline, single-computer **organizational inventory management and accountability** system
(arms and ammunition *administrative accounting only*, personnel, custody, maintenance,
approvals, audit, reports). Not a commercial inventory: no sales, customers, suppliers,
purchasing or SKUs.

## Sources of truth (read before changing anything they cover)

| Topic | Document |
|---|---|
| Architecture, modules, ADR-01…21 | `docs/architecture/SYSTEM_ARCHITECTURE.md`, `MODULE_BOUNDARIES.md`, `ARCHITECTURE_DECISIONS.md` |
| Phases, scope, definition of done | `docs/architecture/IMPLEMENTATION_PLAN.md` |
| **60-table database design** (exact columns, constraints, indexes) | `docs/database/DATABASE_DESIGN.md`, `ER_DIAGRAM.md` |

These documents **override plugin and skill defaults** (for example a skill that prefers
vertical slices, repositories or Testcontainers). Provisional decisions (PD-xx) are not client
requirements; open questions (OQ-xx) stay open.

## Stack and layout

- .NET SDK **10.0.404** pinned in `global.json`; `net10.0`, C# latest, nullable on, warnings are errors.
- Clean Architecture + modular monolith: `src/Inventory.Domain` → no dependencies;
  `Inventory.Application` → Domain; `Inventory.Infrastructure` → Application, Domain (EF Core 10 + SQLite);
  `Inventory.Api` → Application, Infrastructure (loopback only, ADR-13). Architecture tests enforce this.
- Per-module folders `Modules/<Module>/`; EF mappings in `Infrastructure/Persistence/Configurations/<Module>/`
  using `SchemaConventions` helpers; one `InventoryDbContext`.
- Packages are versioned only in `Directory.Packages.props`.
- Tests: `tests/Inventory.UnitTests` (unit + architecture), `tests/Inventory.IntegrationTests`
  (**real SQLite files**, never EF InMemory; ADR-17). xUnit v3 on Microsoft.Testing.Platform.
- Future WPF client: **do not create it** until its phase is approved.

## Commands

```powershell
./build.ps1                                   # restore, build, test (use before declaring done)
dotnet build InventorySystem.slnx
dotnet test --solution InventorySystem.slnx   # MTP runner (selected in global.json)
dotnet ef migrations add <Name> --project src/Inventory.Infrastructure --output-dir Persistence/Migrations
dotnet list package --vulnerable --include-transitive   # dependency audit
```

## Non-negotiable rules

1. **Never invent business requirements or rules.** If a requirement is missing, say so and propose; do not decide silently.
2. **Never silently change the database schema.** Implement tables exactly as designed; any deviation is reported and approved first. No migration until it is asked for.
3. Respect module boundaries and dependency direction (FKs and calls go downward, events go up).
4. Use .NET 10-compatible packages only; **add no dependency** without a clear need, and say why.
5. Do not change application code, global Git settings or credentials outside the task. Do not commit or push unless asked.
6. Runtime must stay offline: no telemetry, no internet calls, API bound to 127.0.0.1.
7. Ammunition = administrative accounting data only (no operational, handling or tactical data).

## Engineering standards

- Simple, maintainable, testable code; SOLID without over-engineering; no speculative abstractions.
- Constructor DI; correct lifetimes (DbContext scoped); no service locator.
- `async`/`await` end to end with `CancellationToken` passed through; no `.Result`/`.Wait()`.
- EF Core: no repository wrapper over `DbContext`; `AsNoTracking` for reads; project to DTOs; avoid N+1;
  `row_version` is the concurrency token (incremented by `InventoryDbContext`); UTC timestamps; integer quantities.
- Errors: no exception details to clients (ProblemDetails + trace id); log with structured `LoggerMessage`.
- Security: validate input, least privilege, no secrets in code or config, parameterized SQL only.
- Tests are meaningful: each asserts behaviour or a constraint; no skipped tests, no `Assert.True(true)`.

## Workflow

For significant features: **Understand → Design → Implement → Test → Review → Simplify.**
Then run `./build.ps1`, review your own diff, and report what changed, test results, deviations
and open decisions. Explain important architecture decisions briefly.

## Tooling (installed for this project)

- Process: `superpowers` skills (brainstorming, writing-plans, TDD, systematic-debugging, verification).
- .NET knowledge and workflows: `dotnet-agent-kit` skills (`ef-core`, `testing`, `modern-csharp`,
  `architecture-advisor`, `desktop-mvvm`, …) and commands `/verify`, `/build-fix`, `/migrate`;
  Roslyn MCP `cwm-roslyn-navigator` for symbol-level navigation instead of reading whole files.
- Docs: `microsoft-learn` MCP (official Microsoft docs) first; `context7` for third-party libraries.
  **Never put project code, data or identifiers into documentation queries** — ask generic questions.
- Review: `/code-review`, `code-simplifier` agent, `security-guidance` hooks, `/security-review`.
- **Do not use** these `dotnet-agent-kit` skills here; they contradict approved decisions:
  `modular-slices` and `scaffold` (DbContext per module vs ADR-04 single DbContext; vertical slices vs
  approved Clean Architecture), `opentelemetry` (no telemetry, ADR-13), `messaging`, `aspire`, `docker`
  (single offline Windows PC), `native-aot` (EF Core/WPF), `instinct-system` (Claude memory is used instead).
  Do not run `/dotnet-init` (this CLAUDE.md is maintained by hand).
