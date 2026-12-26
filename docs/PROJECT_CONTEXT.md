# Project Context

## Background

The wider SAP data-migration ETL project uses SAP BusinessObjects Data Services (BODS). The current workflow increasingly implements Transform and related logic using SQL Server scripts or stored procedures, with BODS acting primarily as an orchestrator/trigger.

The existing BODS Explorer focuses on BODS XML. SQL Explorer will be developed separately so its architecture and release cycle are independent.

## Problem

A developer reviewing a long SQL stored procedure has to manually follow source tables, temporary tables, CTEs, references, transformations, and final targets. SQL is readable but the dependency relationships are not obvious, especially across multiple statements and branches.

The goal is to preview SQL structurally, not merely display text.

## Confirmed direction

- Independent SQL Explorer application.
- Read-only and offline-first.
- Deterministic analysis without runtime AI.
- Dynamic graph derived from input SQL. Editing a supported SQL construct must change the derived view without changing the tool itself.
- T-SQL first; the initial real example is `01_PTPPM11_FLTASKL_TRANSFORM.sql`.
- Display exact SQL fragments and structured rules rather than inventing natural-language descriptions.

## Baseline fixture

The first example is a SQL Server stored procedure named `TRNSFRM.USP_PTPPM11_FLTASKL_TRANSFORM` (319 lines in the supplied file). It reads nine STAGING tables and two REFEREN tables, builds fourteen distinct temporary tables, and writes four TRNSFRM tables.

The procedure includes:
- Run validation and ETL logging procedure calls.
- SELECT INTO, window functions, cutoff filters and version/tie calculations.
- Header scope and mapping with APPLY, EXISTS, CASE and aggregates.
- Operation assignment and a recursive service-package CTE.
- Separate Service and Component data branches; Service also has an additional INSERT.
- Four target INSERT statements, transaction and TRY/CATCH handling.

The baseline is an analysis test case, **not** a template for all objects. All parsing and graph generation must be generic. No business decisions should be inferred beyond what the script explicitly encodes.

## Development constraints

- Personal laptop: development can use Node.js and the .NET SDK (to be installed/verified).
- Corporate laptop: no Node.js/Python expected; prefer offline self-contained Windows deployment.
- No database connection needed for the MVP.
- Static analysis cannot guarantee actual runtime data, SQL execution results, or schema-dependent semantics without a catalog.

## Intended project location

`D:\Project\BODS-ETL\SQL-Explorer`
