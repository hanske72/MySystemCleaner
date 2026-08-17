# Publishes MySystemCleaner as a self-contained single-file exe and builds the Inno Setup installer.
$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$projectDir = Join-Path $repoRoot "MySystemCleaner"
$issc = "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"

Push-Location $projectDir
try {
    dotnet publish -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -o publish
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish feilet" }
}
finally {
    Pop-Location
}

if (-not (Test-Path $issc)) {
    throw "Fant ikke ISCC.exe. Installer Inno Setup: winget install JRSoftware.InnoSetup"
}

& $issc "$PSScriptRoot\setup.iss"
if ($LASTEXITCODE -ne 0) { throw "ISCC feilet" }

Write-Host "Installer opprettet i $PSScriptRoot\Output\MySystemCleanerSetup.exe"
