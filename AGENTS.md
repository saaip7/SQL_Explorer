# SQL Explorer — Agent Instructions

## Before working

1. Read this file and `README.md`.
2. Read `docs/PROJECT_CONTEXT.md`, `docs/CURRENT_TASKS.md`, and `docs/DECISIONS.md`.
3. Read relevant sections of `docs/PRD.md`, `docs/ARCHITECTURE.md`, `contracts/ANALYSIS_CONTRACT.md`, and `docs/TEST_PLAN.md`.
4. Inspect actual source code and fixtures before making changes. A planned feature is not an implemented feature.

## Project rules

- SQL Explorer is an independent application, not a BODS Explorer feature.
- Prioritize SQL Server / T-SQL. Do not add other dialects unless requested.
- The application is read-only for MVP. Do not execute uploaded SQL, open database connections, or require an AI service.
- Use deterministic AST-based analysis. Never hardcode a migration object, table name, SQL filename or known test-case graph in the engine.
- Distinguish **data flow** (read/write dependencies) from **execution order / control flow**. Branches in a data-flow graph do not imply parallel execution.
- Preserve original source text, comments, locations and identifiers. Annotations from SQL comments are source descriptions, not verified business intent.
- Do not invent a join, lineage, field mapping, table binding, status, or business explanation. Mark unresolved or unsupported constructs explicitly and retain the relevant SQL.
- SQL parsing success is not evidence of complete semantic analysis. Separate syntax diagnostics, analysis coverage and unresolved bindings.
- Preserve scope and alias resolution. Account for statements that write the same temp table multiple times; recursive CTEs may have self-dependencies.
- For unknown schemas, ambiguous unqualified columns and SELECT *, avoid fabricated field lineage. Dynamic SQL and runtime branches may not be statically resolvable.
- Do not modify private fixture SQL; copy it into a test-specific temporary file when tests require mutations.
- Keep the default viewer fully offline: no CDN, telemetry, remote AI API, or external SQL execution.
- Use clear English for docs and code. Explain progress to the user simply.

## Development discipline

- Make small, testable changes. Implement core parser and analysis before rich UI.
- Test SQL mutations and a second unrelated object, not only the baseline fixture.
- Document assumptions and open decisions; do not assert successful support unless tested.
- Before refactoring, check current fixtures and acceptance criteria. Keep prior working behavior.
- Preserve local and corporate data confidentiality. Do not commit secrets, credentials, real data, private fixtures, generated outputs or project-specific customer metadata.
- Do not introduce a database, deployment server or embedded AI unless the user approves a change of scope.

## End of every development session

1. Run relevant tests and report actual results, failures and untested items.
2. Update `docs/CURRENT_TASKS.md` with done / next / blockers.
3. Record meaningful architectural decisions in `docs/DECISIONS.md`.
4. Append a concise entry to `docs/CHANGELOG.md`.
5. Update relevant documentation or contract examples if behavior changes.
