# parser

`TSqlScriptParser.Parse(string source)` wraps Microsoft ScriptDom's `TSql160Parser` with quoted identifiers initially enabled. It returns the original source, the ScriptDom `TSqlScript` when available, parser diagnostics, and a per-batch inventory of statement kinds and source spans. The AST includes nested statements and the script token stream.

Inventory entries are ordered by source offset within each batch. Container statements and nested statements each get an entry. ScriptDom represents `GO` as a batch separator. Offsets are zero-based UTF-16 code units with an exclusive end, and display lines and columns are one-based. Statement spans use ScriptDom's fragment boundaries. Use the offsets to slice the original source. A recovered node without a valid text range has a null span.

Check `Succeeded` and `Diagnostics` before interpreting a recovered AST. Table bindings, dependencies, and the control-flow tree are Phase 2 work.
