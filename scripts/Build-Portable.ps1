[CmdletBinding()]
param(
    [switch] $SkipInstall,
    [switch] $NoRestore
)

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$viewerProject = Join-Path $projectRoot 'src/web'
$apiProject = Join-Path $projectRoot 'src/api/SQLExplorer.Api.csproj'
$outputFolder = Join-Path $projectRoot 'artifacts/windows-x64'

Push-Location -LiteralPath $viewerProject
try {
    if (-not $SkipInstall) {
        npm.cmd ci --no-fund --no-audit
        if ($LASTEXITCODE -ne 0) { throw 'npm ci failed.' }
    }
    npm.cmd run build
    if ($LASTEXITCODE -ne 0) { throw 'Viewer build failed.' }
}
finally {
    Pop-Location
}

$publishOptions = @('publish', $apiProject, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
    '--disable-build-servers', '-m:1', '--output', $outputFolder)
if ($NoRestore) { $publishOptions += '--no-restore' }
dotnet @publishOptions
if ($LASTEXITCODE -ne 0) { throw 'Windows publish failed.' }

$executable = Join-Path $outputFolder 'SQLExplorer.exe'
$index = Join-Path $outputFolder 'wwwroot/index.html'
if (-not (Test-Path -LiteralPath $executable) -or -not (Test-Path -LiteralPath $index)) {
    throw 'The portable package is missing its executable or viewer.'
}
Write-Output $executable
