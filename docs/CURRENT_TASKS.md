# Current Tasks

**Updated:** 2026-12-26  
**Phase:** Local MVP available  
**Implementation status:** Self-contained Windows x64 viewer with parser, AST analysis, and a loopback host.

## Completed

- [x] Define primary purpose and standalone scope.
- [x] Agree on deterministic, offline-first approach.
- [x] Select initial stack direction and define architecture.
- [x] Create project structure, documentation and analysis contract draft.
- [x] Preserve original PTPPM11 SQL fixture and add synthetic versioned SQL examples.

## Phase 1 — Parser Validation

- [x] Verify .NET SDK 8.0.428 and Node.js 22.17.0 on the development laptop.
- [x] Initialize the .NET solution, parser library, and xUnit test project.
- [x] Restore and pin Microsoft ScriptDom 170.128.0 with `TSql160Parser`.
- [x] Parse both synthetic fixtures and the private PTPPM11 script. All three have zero syntax diagnostics.
- [x] Verify statement types, source ranges, `CREATE OR ALTER`, `GO`, `APPLY`, recursive CTE syntax, window functions, and `TRY/CATCH`.
- [x] Define typed syntax input for the analysis layer and fixture expectations. See the [analysis contract](../contracts/ANALYSIS_CONTRACT.md#phase-1-parser-model) and [validation results](TEST_PLAN.md#phase-1-parser-validation-results).

## Phase 2 — Generic analysis engine

- [x] Extract named-table reads and writes with aliases and source spans for `SELECT` and `INSERT`.
- [x] Build ordered batch and statement trees with source spans and explicit control blocks.
- [x] Track temp-table producers, repeated writes, scoped CTEs, and recursive references.
- [x] Emit diagnostics for unsupported syntax, opaque execution, and unresolved temp-table producers.
- [x] Verify dependency structure on all three fixtures, an in-memory rename, and unrelated scripts.
- [x] Extract structured JOIN/APPLY/WHERE details and source evidence for CASE expressions, aggregate calls, and window clauses.
- [x] Map explicit target fields and resolve unambiguous direct named-table qualifiers.

## Phase 3 — Viewer

- [x] Implement React/Vite viewer and the local ASP.NET Core API with contract 0.1.
- [x] Render access events with React Flow and worker-based ELK layout.
- [x] Add the statement tree, source-linked inspector, and read-only Monaco source tab.
- [x] File picker and drag-and-drop support with source-preserving reanalysis.
- [x] Display parser errors separately from analysis diagnostics.

## Phase 4 — Local package

- [x] Bundle the application, fonts, editor assets, and public examples locally.
- [x] Publish a self-contained Windows x64 build to `artifacts/windows-x64/`.
- [x] Test the portable executable with global .NET lookup disabled and browser requests restricted to loopback.
- [ ] Confirm corporate machine permissions for executables and loopback listeners before corporate rollout.

The [Windows launch instructions](../README.md#use-sql-explorer-on-windows) and [validation results](TEST_PLAN.md#portable-mvp-validation) describe the verified local build.

## Blockers and verification

- `UPDATE`, `DELETE`, `MERGE`, permanent-table producer matching, and runtime resolution are outside the verified data-access coverage.
- Field bindings resolve direct qualified inputs. Catalog lookup and multi-hop column lineage are future work.
- Corporate executable and localhost permissions not verified.
