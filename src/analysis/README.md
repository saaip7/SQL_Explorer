# analysis

Call the analyzer with the parser result.

```csharp
var result = TSqlAnalyzer.Analyze(TSqlScriptParser.Parse(sql));
```

`Batches` contains ordered statements and their source spans. Statement blocks identify body, then, else, try, and catch regions. `Relations` and `Accesses` identify named tables and the statements that read or write them. Use `Dependencies` to follow inputs to outputs, possible temporary-table producers, and CTE definitions and recursive references. The original SQL and syntax diagnostics are available in `result.Parse`.

Supported data statements include `SELECT`, `SELECT INTO`, named-table `INSERT`, and `INSERT ... OUTPUT INTO`. Table references in joins, APPLY inputs, derived tables, and predicate subqueries are included. The analyzer models temporary-table creation, truncation, and drop for producer tracking. For supported table sources, each access retains a source span and its explicit alias when present.

Temporary relations are scoped to the stored module or the top-level script session. `GO` preserves the top-level session's temporary-table producer history. Successive inserts accumulate distinct possible producers. Branches are analyzed separately and their possible writers are combined at an `IF` join. Temporary-table state on entry to `CATCH` and producers from earlier loop iterations are unresolved. Transactions, batch repetition, and control transfers remain AST evidence.

The analyzer uses case-insensitive identifiers and retains the original spelling in source ranges. Permanent names are grouped within the current module or `USE` context by their written multipart identifiers. Catalog resolution and producer matching for permanent tables are outside this pass. Table variables, table-valued functions, `UPDATE`, `DELETE`, `MERGE`, and opaque execution produce analysis diagnostics where encountered.

`Clauses` points to JOIN and APPLY inputs, ON and WHERE conditions, CTEs, and selected SQL expressions such as CASE, aggregate calls, and window clauses. `Mappings` retains SELECT output expressions and pairs INSERT expressions with explicit target columns where arity is known. A qualified column binds to a direct named-table read in its own query scope when the qualifier is unique. Unqualified fields, wildcards, derived aliases, and subquery bindings stay unresolved. A resolved qualifier identifies an immediate input relation and does not verify that a column exists in a catalog.
