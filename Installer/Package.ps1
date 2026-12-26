# Package.ps1  Run this (no admin needed) to build the installer exe.
# Output: Installer\InvenTree-Link-<version>-Setup.exe
# Version is derived from the nearest git tag (e.g. v1.0.0, or v1.0.0-3-gabcd123 if not on a tag).

$repoRoot   = Split-Path $PSScriptRoot -Parent

# Derive version from git -- falls back to commit hash if no tags exist.
# Release tags only, as in SwInventreeAddin/SetGitVersion.ps1 (#423).
$version    = & git -C $repoRoot describe --tags --match "v*" --always 2>$null
if (-not $version) { $version = "unknown" }

Write-Host "Building add-in..." -ForegroundColor Cyan
Push-Location $repoRoot
dotnet build SwInventreeAddin/SwInventreeAddin.csproj -c Release --nologo -v quiet --disable-build-servers
if ($LASTEXITCODE -ne 0) { Write-Host "Build failed." -ForegroundColor Red; Pop-Location; exit 1 }
Pop-Location

# Compile the Inno Setup exe when the compiler is available. CI and the
# release workflow assert the exe exists, so a missing ISCC fails there;
# locally a warning keeps the build usable without Inno installed.
$iscc = & "$PSScriptRoot\Resolve-ISCC.ps1"

$versionNumber = $version.TrimStart('v')
$exePath = "$repoRoot\Installer\InvenTree-Link-$versionNumber-Setup.exe"
$shaPath = "$exePath.sha256"
if ($iscc) {
    Write-Host "Building Setup.exe with Inno Setup..." -ForegroundColor Cyan
    & $iscc "/DAppVersion=$versionNumber" "$PSScriptRoot\Setup.iss"
    if ($LASTEXITCODE -ne 0) { Write-Host "ISCC failed." -ForegroundColor Red; exit 1 }

    # sha256sum format — the release workflow uploads this beside the exe so
    # downloads verify with `Get-FileHash`, `certutil`, or `sha256sum -c`.
    $hash = (Get-FileHash $exePath -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText($shaPath, "$hash  $(Split-Path $exePath -Leaf)`n")
} else {
    Write-Host "WARNING: ISCC.exe not found — Setup.exe skipped." -ForegroundColor Yellow
    Write-Host "  Install Inno Setup 6 or set `$env:INNO_SETUP to ISCC.exe's path."
}

Write-Host ""
Write-Host "Done! Version $version" -ForegroundColor Green
if (Test-Path $exePath) { Write-Host "  $exePath" }
if (Test-Path $shaPath) { Write-Host "  $shaPath" }
