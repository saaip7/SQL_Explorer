# Analysis Contract — Draft v0.1

This document records the parser and analysis model and the current viewer API. The illustrative fragment below describes the original proposal. The implemented wire fields appear in [Viewer HTTP contract 0.1](#viewer-http-contract-01).

## Response concepts

| Field | Purpose |
|---|---|
| schemaVersion | Contract version |
| dialect | T-SQL parser dialect/version |
| source | Original filename and text (local only) |
| diagnostics | Parse or analysis issues including source location |
| statements | Ordered statements plus control-block nesting |
| relations | Stable, scoped table/CTE/temp-table identities |
| events | Statement read/write events, produced versions where applicable |
| edges | Explicit dependency references between producer/consumer events or relations |
| mappings | Explicit target field expressions with resolved or unresolved source references |
| coverage | Which syntax/analysis features are handled versus unsupported |

## Principles

- IDs must not be globally derived from short relation names alone; scope matters.
- Use statement-specific events to distinguish multiple writes to one relation.
- Source ranges use a consistent convention: zero-based UTF-16 offsets with end exclusive, and one-based line/column for display. Confirm this convention against ScriptDom token offsets.
- An edge has a type and evidence: read, write, data dependency, recursive dependency, or unresolved reference.
- Execution order is a statement/control-block tree. No dependency graph edge implies a concurrent or guaranteed execution.
- Each field mapping includes the raw expression and resolution result.
- Unknown fields, SELECT *, dynamic SQL, unsupported statements and ambiguous references remain explicit, not guessed.
- Relation classification should follow AST role and schema where unambiguous; STAGING/REFEREN/TRNSFRM are project conventions, not hardcoded parser requirements.

## Illustrative fragment

```json
{
  "schemaVersion": "0.1",
  "dialect": "tsql",
  "relations": [
    {"id": "rel:1", "name": "dbo.Source", "kind": "table"},
    {"id": "rel:2", "name": "#Work", "kind": "tempTable"}
  ],
  "statements": [
    {
      "id": "stmt:1",
      "kind": "selectInto",
      "sql": "SELECT s.Id INTO #Work FROM dbo.Source s;",
      "reads": ["rel:1"],
      "writes": ["rel:2"],
      "resolution": "resolved"
    }
  ],
  "edges": [
    {"from": "rel:1", "to": "stmt:1", "kind": "read"},
    {"from": "stmt:1", "to": "rel:2", "kind": "write"}
  ],
  "diagnostics": []
}
```

## Phase 1 parser model

The C# parser returns a `ParseResult` with the original source, the ScriptDom `TSqlScript` when available, syntax diagnostics, and a per-batch inventory. Each `StatementSyntax` carries the ScriptDom statement type and an optional `SourceSpan`. `SourcePosition` has a zero-based UTF-16 offset and one-based line and column. A span's end is exclusive. `SyntaxDiagnostic` carries the ScriptDom error number, message, and point location.

## Phase 2 C# analysis model

`AnalysisResult` retains the `ParseResult` and contains batches, relations, accesses, dependencies, clauses, mappings, and analysis diagnostics. If syntax parsing fails, its syntax diagnostics are available and the semantic collections are empty.

| Type | Evidence and scope |
|---|---|
| `StatementNode` | ScriptDom statement type, source span, statement ID, and ordered child blocks. A block can be a body, then, else, try, or catch. The tree shows lexical order and nesting. |
| `Relation` | Script-local ID, source spelling, kind (`Table`, `TemporaryTable`, or `Cte`), and scope ID. Named tables are keyed by folded multipart identifiers. CTE IDs identify their individual definitions. |
| `RelationAccess` | One syntactic read or write occurrence with an access ID, statement ID, relation ID, source span, and explicit alias when present. A CTE definition is a logical write event. |
| `AnalysisDiagnostic` | Category, statement ID, source span, and message for unresolved bindings, opaque execution, unsupported syntax, or limited control-flow coverage. |

Each `DataDependency` connects two access IDs. `InputToOutput` connects a read to a write it feeds. `PossibleProducer` connects a temporary-table write to a later read with compatible static paths. Multiple inserts can contribute to the same read. `CteDefinition` connects a definition to a read of that CTE, and `RecursiveReference` marks a read that refers to its own definition. A recursive reference can form a cycle in the data graph.

Source spans use the parser's UTF-16 conventions. Statement, relation, and access IDs are deterministic for the same input. SQL Server catalog bindings, transactions and runtime branches are unresolved.

## Viewer HTTP contract 0.1

Send `POST /api/analyze` with JSON `{ "name": "example.sql", "sql": "SELECT Id FROM dbo.Example;" }` to the local host. An accepted analysis request returns JSON with `schemaVersion`, `dialect`, `source` (`name` and original `text`), `syntaxDiagnostics`, `analysisDiagnostics`, `batches`, `relations`, `accesses`, `dependencies`, `clauses`, and `mappings`. Enums are camel-case strings. The API exposes a projection of the C# model with source evidence and leaves the ScriptDom AST in process.

Each clause includes its statement ID, label, source span, and predicate span where available. Each mapping includes its statement ID, branch, expression ordinal, target name if identifiable, expression span, and reference spans. A reference's optional access ID identifies its immediate named-table input when its qualifier resolves in the query scope.
