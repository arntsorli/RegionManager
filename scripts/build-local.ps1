# Local Windows fallback for machines where the SDK cannot copy apphost resources.
# Requires PowerShell 7 and the .NET SDK selected by global.json.
$ErrorActionPreference = 'Stop'
if ($PSEdition -ne 'Core') { throw 'Run this script with PowerShell 7 (pwsh).' }

Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $root = (Get-Location).Path
    $hostOutput = Join-Path $root 'artifacts/local-host'
    $output = Join-Path $root 'artifacts/local-test'
    $dotnet = (Get-Command dotnet -CommandType Application).Source
    $sdkVersion = (& $dotnet --version).Trim()
    if ($LASTEXITCODE -ne 0) { throw 'Could not determine the selected .NET SDK.' }
    $hostModel = Join-Path (Split-Path $dotnet) "sdk/$sdkVersion/Microsoft.NET.HostModel.dll"
    if (-not (Test-Path -LiteralPath $hostModel)) { throw "SDK resource tooling not found: $hostModel" }

    # Generate the native launcher without resources in a separate directory.
    & $dotnet build src/RegionManager.App/RegionManager.App.csproj -c Release -t:Rebuild '-p:ApplicationManifest=' '-p:ApplicationIcon=' "-p:OutDir=$hostOutput/"
    if ($LASTEXITCODE -ne 0) { throw 'Could not build the temporary native launcher.' }

    # Build the real application assembly with its original embedded manifest.
    & $dotnet build RegionManager.sln -c Release '-p:UseAppHost=false' "-p:OutDir=$output/"
    if ($LASTEXITCODE -ne 0) { throw 'Could not build the application and tests.' }
    & $dotnet test tests/RegionManager.Tests/RegionManager.Tests.csproj -c Release --no-build "-p:OutDir=$output/"
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }

    $exe = Join-Path $output 'RegionManager.App.exe'
    $assembly = Join-Path $output 'RegionManager.App.dll'
    Copy-Item -LiteralPath (Join-Path $hostOutput 'RegionManager.App.exe') -Destination $exe -Force
    Add-Type -Path $hostModel
    $updater = [Microsoft.NET.HostModel.ResourceUpdater]::new($exe)
    try {
        [void]$updater.AddResourcesFromPEImage($assembly)
        $updater.Update()
    } finally { $updater.Dispose() }
    $pwsh = Join-Path $PSHOME 'pwsh.exe'
    & $pwsh -NoProfile -File (Join-Path $PSScriptRoot 'check-app-manifest.ps1') -Executable $exe
    if ($LASTEXITCODE -ne 0) { throw 'Executable DPI manifest validation failed.' }
    & $pwsh -NoProfile -STA -File (Join-Path $PSScriptRoot 'check-resolution-editor.ps1') -OutputDirectory $output
    if ($LASTEXITCODE -ne 0) { throw 'Resolution editor check failed.' }
    & $pwsh -NoProfile -STA -File (Join-Path $PSScriptRoot 'check-layout-alternatives.ps1') -OutputDirectory $output
    if ($LASTEXITCODE -ne 0) { throw 'Layout alternatives check failed.' }
    & $pwsh -NoProfile -STA -File (Join-Path $PSScriptRoot 'check-area-editor.ps1') -OutputDirectory $output
    if ($LASTEXITCODE -ne 0) { throw 'Area editor check failed.' }
    Write-Host "Local test build: $exe"
} finally { Pop-Location }
