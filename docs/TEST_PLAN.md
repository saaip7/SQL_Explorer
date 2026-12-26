# Test Plan

## Objectives

Prove the tool derives analysis from input SQL, not a hardcoded graph. Test syntactic parsing, semantic extraction and UI rendering separately.

## Private baseline: PTPPM11_FLTASKL

File: `tests/fixtures/private/PTPPM11/01_PTPPM11_FLTASKL_TRANSFORM.sql`

Expected facts from manual inspection for the semantic-analysis tests:

- Procedure: `TRNSFRM.USP_PTPPM11_FLTASKL_TRANSFORM`.
- Reads nine distinct STAGING relations: TAPL, PLKO, MPOS, CRHD, PLAS, PLPO, ESLL, PLMZ, STPO.
- Reads two distinct REFEREN relations: PM_WORK_CENTER_MAP, PM_PLANNER_GROUP_MAP.
- Fourteen distinct temporary relations: nine source-preparation tables plus #Header, #Operation, #Packages, #Service, #Component.
- #Header reads #TAPL, #PLKO, #MPOS, #CRHD plus two reference relations.
- #Operation reads #Header, #PLAS, #PLPO.
- #Packages is produced by recursive CTE Packages using #Operation and #ESLL.
- #Service reads #Operation, #Packages, #ESLL; a second statement inserts issue rows into the same #Service relation.
- #Component reads #Operation, #PLMZ and #STPO. It must not be shown as depending on #Service.
- Four permanent writes: TRNSFRM.PTPPM11_FLTASKL_MASTER, _OPERATION, _SERVICE, _COMPONENT.
- Logging EXEC calls are procedure calls, not table reads.
- Final INSERT statements are sequential inside an explicit transaction; TRY/CATCH encloses relevant statements. START logging precedes TRY.
- Runtime behavior and database validity are not asserted by static inspection.

## Public synthetic fixtures

| Fixture | Expected transformation |
|---|---|
| simple-v1.sql | dbo.Material and dbo.PlantMaterial feed #Work; #Work is inserted into dbo.Result. |
| simple-v2.sql | Adds dbo.MaterialText, a LEFT JOIN, a CASE result and filter; mapping and dependencies change. |

Check parsing, exact source locations, read/write dependencies, JOIN types/conditions, predicates and output expressions. Compare versions to detect the extra source and different expressions without modifying the analysis engine.

## Phase 1 Parser Validation results

On 2026-12-26, all seven xUnit tests passed on .NET SDK 8.0.428 with ScriptDom 170.128.0 and `TSql160Parser`. Each supplied fixture produced one AST batch, a `GO` token, and zero syntax diagnostics. Statement totals include the procedure and nested blocks.

| Fixture | Statement nodes | Selected source ranges (line:column, end exclusive) |
|---|---:|---|
| `simple-v1.sql` | 4 | Procedure `1:1–11:5`, SELECT `4:5–7:70`, INSERT `9:5–10:45` |
| `simple-v2.sql` | 4 | Procedure `1:1–15:5`, SELECT `4:5–11:29`, INSERT `13:5–14:58` |
| Private PTPPM11 baseline | 39 | Procedure `1:1–318:5`, TRY/CATCH `13:5–317:15`, SELECT with recursive CTE `164:6–173:91` |

The synthetic fixtures produced `CreateOrAlterProcedureStatement`, `BeginEndBlockStatement`, `SelectStatement`, and `InsertStatement`. The v2 AST contains the added `LEFT JOIN`, `CASE`, `WHERE`, and third INSERT column. The private AST includes 14 `SelectStatement` nodes, five `InsertStatement` nodes, and additional control, transaction, and procedure-call nodes. Its feature checks cover `CROSS APPLY`, `OUTER APPLY`, window `OVER`, a `UNION ALL` CTE with a reference to itself, and `TRY/CATCH`. A SHA-256 comparison before and after validation confirmed the private input file remained byte-for-byte identical.

The unit tests verify ranges with LF and CRLF and a supplementary Unicode character, preservation of comments and original source, multiple batches, and a syntax diagnostic at line 2, column 13. Detailed statements and offsets can be reproduced from the solution root after restore:

```powershell
dotnet test SQLExplorer.sln --no-restore --disable-build-servers -m:1 --logger 'console;verbosity=detailed'
```

Phase 1 verified syntax, AST shape, and source locations.

## Phase 2 statement tree and table dependency results

All 17 tests passed on .NET SDK 8.0.428. The suite reran the seven Phase 1 checks and added ten analysis cases. The private fixture was present and both its parser and analysis tests ran.

| Fixture | Verified table and statement structure |
|---|---|
| `simple-v1.sql` | `dbo.Material` and `dbo.PlantMaterial` feed the `#Work` write. A later INSERT reads that output and writes `dbo.Result`. |
| `simple-v2.sql` | `dbo.MaterialText` adds a third dependency to `#Work`. The `#Work` producer still feeds the final INSERT. |
| Private PTPPM11 baseline | Eleven permanent input tables, fourteen temporary relations, four permanent targets, and one recursive CTE. Both `#Service` writes can feed the final Service INSERT. `#Component` draws from `#Operation`, `#PLMZ`, and `#STPO`. The four permanent writes appear in order between the transaction markers in the TRY block. Three EXEC calls are reported as opaque execution. |

The additional analysis tests cover changing a temp name and target in memory, a predicate subquery and mutually exclusive branches, independent CTE scopes, a qualified name that shares a CTE's base name, temporary-table scope across `GO` and procedures, `OUTPUT INTO`, temp-table lifecycle, opaque SQL, and syntax errors. The tests inspect source ranges, event IDs, and dependency kinds in the C# result.

Structured JOIN/APPLY/WHERE details, field mappings, catalog binding, and runtime behavior remain outside this validation.

## Portable MVP validation

On 2026-12-26, the Windows x64 portable package built successfully, 19 xUnit tests passed, and the packaged Chromium test passed. The additional xUnit assertions cover exact join and predicate text, CASE and window evidence, explicit INSERT columns, qualified direct inputs, and unresolved wildcard and derived-alias bindings.

The browser test starts the published executable with .NET multi-level lookup disabled and runtime paths pointed at an unavailable folder. It verifies the bundled v2 example, uploads v1 and PTPPM11, checks the graph and the two Service writes, and checks syntax diagnostics and source highlighting with a malformed UTF-16 file. The test blocks and reports page requests outside the loopback origin and checks the narrow viewport for horizontal overflow. The current package serves only the public samples. The private fixture remains in its original test location and its SHA-256 is unchanged.

Run `npm.cmd --prefix src/web run test:viewer` after building the package. The test uses a local Chromium browser. Corporate workstation policies and execution in SQL Server are outside the validation.

## Additional regression tests to add

1. Multiple statements writing the same temp table.
2. Nested CTEs/subqueries with reused aliases and name shadowing.
3. Recursive CTE self-dependency, no infinite graph recursion.
4. Schema-qualified names, bracketed names, comments and semicolons.
5. UNION and multiple result/target branches.
6. Syntax errors with locations; unsupported analysis preserves raw SQL.
7. SELECT * with unknown schema, ambiguous unqualified field, and dynamic SQL: unresolved rather than guessed.
8. Renamed temp tables and permanent target: graph changes automatically.
9. Mutations of JOIN condition, WHERE, CASE branches and target projections.
10. Different object and stream with different structure.
11. Read-only/offline operation: no network or DB changes.
12. UI node selection and code synchronization.

## Verification policy

Report test counts and failures. A parser acceptance test is not a semantic-correctness or runtime-execution test. Do not run the SQL against a database.
