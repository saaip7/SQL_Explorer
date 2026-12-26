# unit

Parser tests cover original source, comments, quoted identifiers, multiple batches, UTF-16 ranges with LF and CRLF, invalid syntax locations, and comment-only input. Run the xUnit project from the solution root with `dotnet test SQLExplorer.sln`.

Analysis tests cover `IF` branch isolation, repeated writers, CTE and temporary-table scope, `GO`, temp-table lifecycle, `OUTPUT INTO`, opaque SQL, and analysis behavior when syntax parsing fails.
