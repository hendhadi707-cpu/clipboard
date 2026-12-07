$ErrorActionPreference = "Stop"

Write-Host "Building CLIPBOARD MANAGER Universal Edition (Windows XP SP3 to Windows 11)..."

$publishDir = ".\publish\win-xp-to-11"
if (Test-Path $publishDir) {
    Remove-Item -Recurse -Force $publishDir
}

dotnet restore .\ClipboardManager.XPTo11.csproj
dotnet build .\ClipboardManager.XPTo11.csproj -c Release -o $publishDir

Write-Host "Universal x86 binaries ready at: $publishDir"

$iscc5 = "${env:ProgramFiles(x86)}\Inno Setup 5\ISCC.exe"
$iscc6 = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"

if (Test-Path $iscc5) {
    Write-Host "Compiling XP-to-11 Installer with Inno Setup 5 (supports XP SP3+)..."
    & $iscc5 ".\Installer\ClipboardManager-XPTo11.iss"
    Write-Host "Setup created in .\publish\installer\ClipboardManager-XPTo11-Setup.exe"
} elseif (Test-Path $iscc6) {
    Write-Warning "Inno Setup 6 produces installers for Windows Vista/7/10/11 only. To support Windows XP SP3, compile .\Installer\ClipboardManager-XPTo11.iss with Inno Setup 5.6.1."
} else {
    Write-Host "Install Inno Setup 5.6.1 (Unicode) to compile .\Installer\ClipboardManager-XPTo11.iss for XP through Windows 11."
}
