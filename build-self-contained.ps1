$ErrorActionPreference = "Stop"

Write-Host "Building CLIPBOARD MANAGER (Self-Contained Win10/Win11 x64)..."

$publishDir = ".\publish\win-x64"
if (Test-Path $publishDir) {
    Remove-Item -Recurse -Force $publishDir
}

dotnet restore .\ClipboardManager.csproj
dotnet publish .\ClipboardManager.csproj `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -o $publishDir

Write-Host "EXE ready at: $publishDir\ClipboardManager.exe"

$iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
if (Test-Path $iscc) {
    Write-Host "Compiling Setup Installer with Inno Setup..."
    & $iscc ".\Installer\ClipboardManager.iss"
    Write-Host "Installer created in .\publish\installer\"
} else {
    Write-Host "Inno Setup 6 not detected. Install Inno Setup 6 and run ISCC.exe .\Installer\ClipboardManager.iss to create Setup.exe."
}
