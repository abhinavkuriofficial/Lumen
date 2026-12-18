# Builds the Microsoft Store package: packaging\out\Lumen_<version>_x64.msix
# 1. Copy store-identity.example.json to store-identity.json and fill it from
#    Partner Center > your app > Product identity.
# 2. Run:  powershell -ExecutionPolicy Bypass -File packaging\make-msix.ps1 -Version 1.0.0.0
# The package is not signed: the Store signs it when you upload it.
param([string]$Version = "1.0.0.0")
$ErrorActionPreference = "Stop"
$here = $PSScriptRoot
$root = Split-Path $here -Parent
if ($Version -notmatch '^\d+\.\d+\.\d+\.0$') { throw "Version must look like 1.0.0.0 (the last number must be 0 for the Store)." }

$idFile = Join-Path $here "store-identity.json"
if (-not (Test-Path $idFile)) { throw "store-identity.json is missing. Copy store-identity.example.json and fill it in." }
$id = Get-Content $idFile -Raw | ConvertFrom-Json

$out = Join-Path $here "out"
$layout = Join-Path $out "layout"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory $layout | Out-Null

# Lumen itself, with its own copy of .NET (Store users do not need to install anything).
dotnet publish (Join-Path $root "src\Lumen.App\Lumen.App.csproj") -c Release -r win-x64 --self-contained true `
  -p:PublishReadyToRun=true -o $layout
if ($LASTEXITCODE -ne 0) { throw "Build failed." }

Copy-Item (Join-Path $here "Images") (Join-Path $layout "Images") -Recurse
$manifest = Get-Content (Join-Path $here "Package.appxmanifest") -Raw
$esc = { param($v) [System.Security.SecurityElement]::Escape([string]$v) }
$manifest = $manifest.Replace('$IdentityName$', (& $esc $id.identityName)).Replace('$Publisher$', (& $esc $id.publisher)).
  Replace('$PublisherDisplayName$', (& $esc $id.publisherDisplayName)).Replace('$DisplayName$', (& $esc $id.displayName)).
  Replace('$Version$', $Version)
Set-Content (Join-Path $layout "AppxManifest.xml") $manifest -Encoding UTF8

# Microsoft's packaging tool, from NuGet (downloaded once).
dotnet restore (Join-Path $here "tools.csproj") | Out-Null
$makeappx = Get-ChildItem "$env:USERPROFILE\.nuget\packages\microsoft.windows.sdk.buildtools" -Recurse -Filter makeappx.exe |
  Where-Object { $_.FullName -match '\\x64\\' } | Select-Object -First 1
if (-not $makeappx) { throw "makeappx.exe not found after restore." }

$msix = Join-Path $out "Lumen_$($Version)_x64.msix"
& $makeappx.FullName pack /d $layout /p $msix /o
if ($LASTEXITCODE -ne 0) { throw "Packaging failed." }
"Done: $msix"
