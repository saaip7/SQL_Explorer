# Decision Log

Date format: YYYY-MM-DD. Never silently replace an accepted decision; supersede it with a new entry.

| ID | Date | Status | Decision | Rationale |
|---|---|---|---|---|
| D001 | 2026-12-26 | Accepted | Develop SQL Explorer separately from BODS Explorer. | Independent scope and development. |
| D002 | 2026-12-26 | Accepted | No runtime AI for the MVP; use deterministic structural extraction. | Offline use, reproducibility and verifiable output. |
| D003 | 2026-12-26 | Accepted | Dynamic analysis, no object-specific hardcoding. | SQL varies between ETL objects and versions. |
| D004 | 2026-12-26 | Accepted direction | T-SQL first; use ScriptDom, C#/.NET, React/TypeScript and React Flow. | SQL Server grammar support plus interactive graph UI. Exact versions and coverage require a spike. |
| D005 | 2026-12-26 | Accepted | Use PTPPM11 as first real regression fixture, plus unrelated synthetic fixtures. | Verify complex script handling and generalization. |
| D006 | 2026-12-26 | Proposed | ASP.NET Core loopback host, self-contained Windows distribution. | Corporate laptop lacks Node/Python; confirm executable and local host policy. |
| D007 | 2026-12-26 | Accepted | Analysis and preview only; no SQL execution or database connection in MVP. | Avoid side effects and dependencies. |
| D008 | 2026-12-26 | Proposed | Versioned JSON contract; separate statement tree from data-dependency graph. | Separation of semantic analysis from presentation. |
| D009 | 2026-12-26 | Accepted for Phase 1 | Target .NET 8, pin Microsoft ScriptDom 170.128.0, use `TSql160Parser` with quoted identifiers initially enabled, and run tests with xUnit. | The local SDK is available and this grammar parsed all supplied fixtures. [ScriptDom package](https://www.nuget.org/packages/Microsoft.SqlServer.TransactSql.ScriptDom/170.128.0) · [T-SQL 160 parser](https://learn.microsoft.com/en-us/dotnet/api/microsoft.sqlserver.transactsql.scriptdom.tsql160parser) |
| D010 | 2026-12-26 | Accepted for Phase 1 | Keep original source and the ScriptDom AST in the typed parser result. Use a source-ordered statement inventory with UTF-16 ranges for validation. | The analysis layer can traverse the AST and point back to exact source slices. |
| D011 | 2026-12-26 | Accepted for Phase 2 | Keep ordered statement blocks and data dependencies in distinct C# structures. Key dependencies to individual read and write events. | An operation can contribute to multiple outputs, and a temp-table read can have multiple possible prior producers. |
| D012 | 2026-12-26 | Accepted for Phase 2 | Match identifiers case-insensitively within syntactic scopes. Scope CTEs to their statement, local temp producers to the module or script session, and permanent names to their written qualification and context. | The analyzer can connect local producers using AST evidence while leaving catalog and runtime bindings unresolved. |
| D013 | 2026-12-26 | Accepted for local MVP | Serve the viewer and JSON contract 0.1 from one IPv4 loopback origin. Publish a self-contained Windows x64 folder and bundle all static assets. | The packaged app can be used on the development laptop through its browser with no separately installed .NET runtime. Corporate rollout depends on local IT approval. |
| D014 | 2026-12-26 | Accepted for local MVP | Link clauses and projections by ScriptDom source spans. Resolve direct qualified table inputs and preserve unresolved field references. | The source view can show exact evidence without requiring a database catalog. |

## Open decisions

- Corporate permission to run self-contained Windows executable and localhost server.
- Contract additions for broader write coverage and multi-hop column lineage.
- Future support for UPDATE, DELETE, MERGE and dynamic SQL beyond initial coverage.
