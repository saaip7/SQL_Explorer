# Product Requirements — MVP

## Product goal

Given a T-SQL file, show how data moves and how the stored procedure is structured. All displayed data must be traceable to the input script.

## Primary user flow

1. Open a local .sql file.
2. Parse the script and show syntax diagnostics.
3. Render data flow with source, intermediate and target nodes.
4. Select a node or relationship to inspect statements, inputs, outputs, expressions, joins, predicates and exact source locations.
5. Switch to a statement/execution-order view.
6. Open a modified or another SQL file and re-analyze without modifying application code.

## Requirements

| ID | Priority | Requirement | Acceptance |
|---|---|---|---|
| R01 | P0 | Open local SQL | Original SQL and filename available; no execution or network upload. |
| R02 | P0 | Parse Microsoft T-SQL | Parser returns AST and diagnostics for baseline and synthetic fixtures. |
| R03 | P0 | Detect reads and writes | Source, intermediate and target table references distinguish read/write operations. |
| R04 | P0 | Statement analysis | SELECT, SELECT INTO, INSERT SELECT, CTE, JOIN, APPLY and WHERE are represented. |
| R05 | P0 | Graph dependencies | Temp tables and CTEs connect based on real producer/consumer references; unresolved references are flagged. |
| R06 | P0 | Automatic graph changes | Add/remove source, join, filter, CTE or target in a fixture; resulting graph/details change accordingly. |
| R07 | P0 | Node inspection | Show original SQL fragments and line/column ranges; show relevant structured clauses. |
| R08 | P0 | Diagnostics | Show syntax errors and analysis coverage separately; unsupported nodes retain original SQL. |
| R09 | P0 | Statement order | Show procedural order and recognized control blocks; do not suggest conditional branches always execute. |
| R10 | P1 | Field-level mapping | Display target field/expression pairs when explicit; resolve upstream bindings when unambiguous. |
| R11 | P1 | Code/graph sync | Click a node to highlight source text, and select a statement from the editor. |
| R12 | P1 | Structured logic | Display CASE branches, constants, aggregate/window expressions, filters and lookup/join predicates without AI. |
| R13 | P1 | Offline deployment | Published Windows package opens local UI and works without internet or separately installed runtimes. |

## Out of scope for MVP

SQL execution, data sampling, query optimization/execution plans, editing SQL, embedded AI business explanations, multiple SQL dialects, remote collaboration, database metadata harvesting, FMD validation, version comparison, and BODS Explorer integration.

## UX concept

- Main canvas: pan/zoom, graph nodes and directional dependencies.
- Node detail inspector: sources, outputs, joins, predicates, mappings, source SQL.
- Statement order: ordered blocks, branches, TRY/CATCH and transaction boundaries where recognized.
- Diagnostics: parse errors, unsupported analysis, unresolved lineage.

The graph should use stable IDs and automatic layout across different scripts. Do not hide unavailable information by inventing labels.
