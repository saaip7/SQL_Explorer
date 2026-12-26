# integration

Parser integration tests compare the two public SQL versions and check syntax in the private PTPPM11 fixture. The public fixtures are copied to the test output. The private test reads the fixture in place under `tests/fixtures/private/` and is reported as skipped when that fixture is absent.

Analysis integration tests check the statement tree and dependency graph on all three fixtures. The public v1 script is also mutated in memory to verify that renaming a temporary table and target changes the graph.

Run `dotnet test SQLExplorer.sln --logger 'console;verbosity=detailed'` from the solution root to see test names and parser statement ranges for each fixture.
