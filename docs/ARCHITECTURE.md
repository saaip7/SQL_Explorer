# Architecture

## Application stack

| Layer | Proposed technology |
|---|---|
| SQL parser | Microsoft.SqlServer.TransactSql.ScriptDom 170.128.0, `TSql160Parser` |
| Parser/analysis | C# / .NET 8 |
| Host / local API | ASP.NET Core, listen on loopback only |
| Web UI | React + TypeScript + Vite |
| Graph | React Flow (@xyflow/react) |
| Layout | ELK.js layered layout in a browser worker |
| SQL preview | Monaco Editor, read-only |
| Transport | Versioned JSON analysis response |
| Persistence | None for MVP |
| Tests | xUnit for .NET unit and integration tests |

The application ships as a self-contained Windows x64 folder with an ASP.NET Core loopback host and the compiled React viewer. The host returns source ranges and analysis evidence. The browser uses them for graph selection, the source preview, and Monaco highlighting.

## Pipeline

```mermaid
flowchart TD
    A[Local SQL text] --> B[ScriptDom parser]
    B --> C[AST + parse diagnostics]
    C --> D[Custom analysis engine]
    D --> E[Versioned analysis JSON]
    E --> F[Data-flow graph]
    E --> G[Statement order]
    E --> H[Clause and mapping inspector]
    E --> I[Source-code selection]
```

## Module boundaries

### src/parser
- Wrap ScriptDom and expose a parse result with source locations and diagnostics.
- Do not implement custom text parsing in place of available AST nodes.
- Parse the full input, including procedure and GO-separated batches.
- Preserve the original text and parse error locations.

### src/analysis
- Walk AST statements and expressions.
- Extract relations, aliases, read/write actions, joins, predicates, projection expressions, and control blocks.
- Maintain scopes for procedures, statements, subqueries and CTEs.
- Track producers and consumers of temporary tables and repeated write events.
- Construct a data dependency graph and separate ordered statement tree.
- Resolve field lineage conservatively: unknown schema, SELECT *, ambiguous unqualified fields and dynamic SQL may be unresolved.
- Emit diagnostics with source locations, not fabricated certainty.

### src/api
- Accept SQL text locally and return the analysis contract.
- Bind to 127.0.0.1 (loopback); never expose the service to a network by default.
- Do not connect to SQL Server or execute any SQL.
- Serve the bundled frontend and local assets. Use no telemetry or external calls.
- Enforce request size bounds and safe file handling.

### src/web
- Consume normalized contract; do not re-parse SQL to infer semantics.
- Render graph, node inspector, statement view, code viewer and diagnostics.
- Distinguish source tables, reference tables, temp tables, CTEs, targets and unresolved items.
- Use automatic layout. Handle cyclic references without inventing or removing them.

## Deployment

Development requires .NET 8 SDK, Node.js and npm. `Build-Portable.ps1` produces a Windows x64 folder with the executable, runtime, public examples, and bundled viewer assets. The browser loads the app at an OS-assigned loopback port. Corporate executable and loopback permissions still require corporate IT validation.

## Key risk

ScriptDom is a grammar parser, not a complete lineage engine. The analysis layer is the core engineering effort. Test parser coverage and semantic coverage separately. Static preview is not a SQL execution plan and cannot prove actual runtime behavior.
