param(
    [string]$Version = "1.3.0",
    [string]$Dotnet = "D:\AI\Runtimes\dotnet-sdk\dotnet.exe"
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist = Join-Path $root "dist"
$installerProject = Join-Path $root "installer\Evanesco.Installer.wixproj"
$installerOutput = Join-Path $root "installer\bin\Release"

$env:DOTNET_CLI_HOME = "D:\AI\Runtimes\dotnet-home"
$env:NUGET_PACKAGES = "D:\AI\Caches\NuGet\packages"
$env:NUGET_HTTP_CACHE_PATH = "D:\AI\Caches\NuGet\http"
$env:NUGET_SCRATCH = "D:\AI\Caches\NuGet\scratch"
$env:NUGET_PLUGINS_CACHE_PATH = "D:\AI\Caches\NuGet\plugins"
$env:DOTNET_NOLOGO = "1"
$env:EVANESCO_RUNTIME_ROOT = "D:\AI\Runtimes\Evanesco\Temp"
$env:EVANESCO_FORDELETION_ROOT = "D:\fordeletion"

if (!(Test-Path -LiteralPath $Dotnet)) {
    throw "The .NET SDK is required to build the installer: $Dotnet"
}

& (Join-Path $root "build.ps1")
if ($LASTEXITCODE -ne 0) {
    throw "Application build failed."
}

& $Dotnet build $installerProject `
    --configuration Release `
    "-p:ProductVersion=$Version"
if ($LASTEXITCODE -ne 0) {
    throw "Installer build failed."
}

$msiName = "Evanesco-$Version-x64.msi"
$builtMsi = Get-ChildItem -LiteralPath $installerOutput -Recurse -Filter $msiName |
    Select-Object -First 1
if ($null -eq $builtMsi) {
    throw "Installer output was not found: $msiName"
}

$releaseMsi = Join-Path $dist $msiName
Copy-Item -LiteralPath $builtMsi.FullName -Destination $releaseMsi -Force

$appHash = Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $dist "Evanesco.exe")
$msiHash = Get-FileHash -Algorithm SHA256 -LiteralPath $releaseMsi

Write-Host "Built $releaseMsi"
Write-Host "Evanesco.exe SHA-256 $($appHash.Hash)"
Write-Host "$msiName SHA-256 $($msiHash.Hash)"
