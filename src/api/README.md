# api

`SQLExplorer.exe` starts an ASP.NET Core host on `127.0.0.1` and opens the system browser. It serves the bundled viewer and public sample files. The optional `--no-browser` flag leaves browser startup to the caller. `--port` selects a specific loopback port. The default is an available OS-assigned port.

`POST /api/analyze` takes JSON with `name` and `sql` and returns [analysis contract 0.1](../../contracts/ANALYSIS_CONTRACT.md#viewer-http-contract-01). The endpoint accepts source text up to 2,000,000 UTF-16 code units and keeps it in memory for analysis. SQL scripts are parsed statically. Assets and requests use the same loopback origin.
