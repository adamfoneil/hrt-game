param([string]$Version = "0.1.0")
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent

dotnet publish "$root\src\HrtGame" -c Release -r win-x64 --self-contained -o "$root\artifacts\publish"
if ($LASTEXITCODE) { throw "publish failed" }

$iscc = (Get-Command iscc -ErrorAction SilentlyContinue).Source
if (-not $iscc) {
    $iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") |
        Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $iscc) { throw "Inno Setup 6 not found. Install it: winget install JRSoftware.InnoSetup" }

& $iscc "/DAppVersion=$Version" "$PSScriptRoot\HrtGame.iss"
if ($LASTEXITCODE) { throw "installer build failed" }
Write-Host "Installer: $root\artifacts\installer\HrtGame-Windows-$Version.exe"
