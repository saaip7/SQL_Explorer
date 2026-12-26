# Changelog

## 0.1.0-planning — 2026-12-26

- Initialized standalone SQL Explorer project layout.
- Added agent instructions, project context, requirements, architecture, decision log, task backlog, test plan and draft analysis contract.
- Added the original private PTPPM11 fixture and two independent synthetic versions.
- Scope is documentation/scaffolding only; parser, API, UI and packaging are not implemented.

## Phase 1 Parser Validation — 2026-12-26

- Added the .NET 8 solution and a ScriptDom T-SQL 160 adapter with original source, AST, diagnostics, and statement source spans.
- Added xUnit checks for both public SQL versions, the private PTPPM11 fixture, malformed SQL, and UTF-16 source locations. All seven tests passed.

## Phase 2 Statement Tree and Table Dependencies — 2026-12-26

- Added an AST-derived statement tree with source ranges and explicit control blocks.
- Added named-table access events for `SELECT` and `INSERT`, temporary-table producer tracking, and scoped CTE dependencies.
- Verified all three supplied fixtures, in-memory name changes, and unrelated SQL shapes. All 17 parser and analysis tests passed.

## 0.1.0 Local Viewer — 2026-12-26

- Added AST clause evidence and field expressions with scope-aware bindings for direct named inputs.
- Added the loopback JSON API, React Flow graph, statement tree, inspector, diagnostics, and read-only Monaco source viewer.
- Published a self-contained Windows x64 folder and verified the packaged application in Chromium with the three supplied fixtures and a malformed UTF-16 file.
