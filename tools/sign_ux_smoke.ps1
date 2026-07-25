# Build, Authenticode-sign, and run UxSmoke (avoids Smart App Control blocking unsigned DLLs).
$ErrorActionPreference = "Stop"
$Root = Split-Path $PSScriptRoot -Parent

$out = Join-Path $Root "tools\UxSmoke\bin\Release\net8.0"
$pfx = Join-Path $Root "installers\secrets\kengacad_codesign.pfx"
$passFile = Join-Path $Root "installers\secrets\codesign.password.txt"

Push-Location $Root
try {
    dotnet build (Join-Path $Root "tools\UxSmoke\UxSmoke.csproj") -c Release --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "UxSmoke build failed" }

    if ((Test-Path $pfx) -and (Test-Path $passFile)) {
        $env:KENGACAD_CODESIGN_PFX = $pfx
        $env:KENGACAD_CODESIGN_PASS = (Get-Content $passFile -Raw).Trim()
        & (Join-Path $Root "installers\Sign-Authenticode.ps1") -Files @(
            (Join-Path $out "UxSmoke.exe"),
            (Join-Path $out "UxSmoke.dll"),
            (Join-Path $out "KengaCAD.Core.dll")
        )
    } else {
        Write-Warning "No PFX at installers\secrets\ - run scripts\setup_codesign_cert.ps1 first."
    }

    Get-ChildItem $out -File | ForEach-Object { Unblock-File $_.FullName -ErrorAction SilentlyContinue }
    & (Join-Path $out "UxSmoke.exe")
} finally {
    Pop-Location
}
