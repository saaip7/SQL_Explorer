# scripts

## Build and verify

Run this command from the project root with .NET 8 SDK, Node.js 22.12+ and npm installed.

```powershell
.\scripts\Build-Portable.ps1
```

The script installs locked npm dependencies, builds the viewer, and publishes the Windows x64 package to `artifacts/windows-x64/`. The package contains `SQLExplorer.exe`, its runtime files, and `wwwroot/`. Copy the whole folder when moving the app. Initial development builds obtain packages from npm and NuGet. With dependencies already installed and restored for `win-x64`, the flags `-SkipInstall -NoRestore` build from local packages.

To run the Chromium browser test against the portable package, run `npm.cmd --prefix src/web run test:viewer` from the project root. The test defaults to an installed Chrome. Set `SQL_EXPLORER_BROWSER` to an alternative Chromium executable path when needed. The test starts and stops its own host and writes a public-sample screenshot to `artifacts/viewer-preview.png`.
