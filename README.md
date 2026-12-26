# SQL Explorer

A standalone, offline-first preview application for SQL Server (T-SQL) scripts used in the ETL migration project.

## Purpose

Open a SQL script and inspect what it does: source and target tables, intermediate transformations, data dependencies, joins, conditions, field expressions, and statement order. The application must derive the view from the SQL itself, not from hardcoded object definitions or AI-generated business explanations.

SQL Explorer is **separate from BODS Explorer**. BODS can orchestrate stored procedures, but this tool focuses only on reading and analyzing their SQL.

## Project status

The local viewer opens T-SQL files, renders AST-derived table dependencies and statement order, and links the graph to read-only source, clauses, field expressions, and diagnostics.

## Use SQL Explorer on Windows

1. Open [the portable folder](artifacts/windows-x64/) and double-click `SQLExplorer.exe`. Keep the files in that folder together.
2. The app opens the local address in your browser. Use the address printed in the console if the browser needs to be opened manually.
3. Click **Open SQL** or drop a `.sql` file on the viewer. **Open example** reloads the bundled public sample.
4. Select a statement, table, or edge to inspect its evidence. Use **SQL source** to see the original script and **Diagnostics** for syntax and analysis messages.

The Windows x64 package bundles the .NET runtime, viewer, and fonts. Keep the app window open during use and press Ctrl+C there to stop it. The viewer reads files up to 2 MB using UTF-8, UTF-16 with a byte-order mark, or Windows-1252 fallback. The uploaded text is analyzed in memory by the loopback host.

If the portable folder has not been built, see [Build and verify](scripts/README.md).

## Start here

1. Review [AGENTS.md](AGENTS.md) for collaboration rules.
2. Read [Project context](docs/PROJECT_CONTEXT.md), [PRD](docs/PRD.md) and [Architecture](docs/ARCHITECTURE.md).
3. Use [Current tasks](docs/CURRENT_TASKS.md) to identify the next task.
4. Review [Decisions](docs/DECISIONS.md), [Analysis contract](contracts/ANALYSIS_CONTRACT.md) and [Test plan](docs/TEST_PLAN.md).

## Structure

- `src/parser/` — T-SQL parsing adapter (C# / ScriptDom).
- `src/analysis/` — deterministic semantic analysis and graph model.
- `src/api/` — local ASP.NET Core HTTP API and static frontend host.
- `src/web/` — React + TypeScript user interface.
- `contracts/` — shared JSON analysis contract.
- `tests/` — unit/integration tests and SQL fixtures.
- `scripts/` — development, build and packaging scripts.
- `artifacts/` — local outputs; not committed.
- `docs/` — project knowledge and progress records.

## Run the parser and analysis tests

From the project root with the .NET 8 SDK:

```powershell
dotnet restore SQLExplorer.sln
dotnet test SQLExplorer.sln --no-restore --logger 'console;verbosity=detailed'
```

The detailed logger shows test names, syntax diagnostics, and parser statement ranges. Restore uses NuGet. The parser and analyzer then inspect the SQL in memory using local dependencies. Node.js is used to build and test the viewer.

## Data handling

The private PTPPM11 SQL fixture is copied from the supplied baseline with no edits. Keep it inside the private workspace; do not commit it to a public or shared repository without authorization. Synthetic fixtures are provided for safe portable regression tests.
