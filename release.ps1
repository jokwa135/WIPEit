param(
    [string]$Version = "1.3.0"
)

$ErrorActionPreference = "Stop"

# Builds the Microsoft Store package.
#
# The output is an UNSIGNED .msix. That is deliberate and correct: the Store
# re-signs MSIX packages with a Microsoft certificate during certification, so
# no code-signing certificate is needed. (MSI and EXE submissions are the
# opposite -- the Store does not re-sign those, which is why this project
# packages as MSIX.)
#
# A consequence of shipping unsigned: the package cannot be side-loaded as-is.
# To install locally for testing, sign it with a self-signed certificate and
# trust that certificate on the test machine.

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist = Join-Path $root "dist"
$packaging = Join-Path $root "packaging"
$manifest = Join-Path $packaging "AppxManifest.xml"
$images = Join-Path $packaging "Images"
$staging = Join-Path $root "packaging\staging"

$env:EVANESCO_RUNTIME_ROOT = "D:\AI\Runtimes\Evanesco\Temp"
$env:EVANESCO_FORDELETION_ROOT = "D:\fordeletion"

# The manifest version must be four parts, and the Store requires the revision
# to be 0. Derive it from the three-part product version.
$parts = $Version.Split(".")
if ($parts.Count -ne 3) {
    throw "Version must be three parts, e.g. 1.3.0. Got: $Version"
}
$packageVersion = "$Version.0"

function Find-MakeAppx {
    $bases = @(
        "C:\Program Files (x86)\Windows Kits\10\bin",
        "C:\Program Files\Windows Kits\10\bin"
    )

    $found = @()
    foreach ($base in $bases) {
        if (!(Test-Path -LiteralPath $base)) { continue }
        Get-ChildItem -LiteralPath $base -Filter "makeappx.exe" -Recurse -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match "\\x64\\" } |
            ForEach-Object { $found += $_ }
    }

    if ($found.Count -eq 0) {
        throw "MakeAppx.exe not found. Install the Windows 10/11 SDK."
    }

    # Newest SDK wins.
    ($found | Sort-Object FullName -Descending | Select-Object -First 1).FullName
}

$makeAppx = Find-MakeAppx
Write-Host "Using $makeAppx"

& (Join-Path $root "build.ps1")
if ($LASTEXITCODE -ne 0) {
    throw "Application build failed."
}

$appExe = Join-Path $dist "Evanesco.exe"
if (!(Test-Path -LiteralPath $appExe)) {
    throw "Application build produced no executable: $appExe"
}

# Fail loudly if the manifest version drifts from the assembly version, rather
# than shipping a package that claims the wrong one.
[xml]$manifestXml = Get-Content -LiteralPath $manifest
$manifestVersion = $manifestXml.Package.Identity.Version
if ($manifestVersion -ne $packageVersion) {
    throw "AppxManifest.xml declares version $manifestVersion but the build is $packageVersion. Update the manifest."
}

if (Test-Path -LiteralPath $staging) {
    $retired = Join-Path "D:\fordeletion" ("Evanesco-staging-" + (Get-Date -Format "yyyyMMdd-HHmmss-fff"))
    Move-Item -LiteralPath $staging -Destination $retired
}
New-Item -ItemType Directory -Force -Path $staging | Out-Null

Copy-Item -LiteralPath $appExe -Destination (Join-Path $staging "Evanesco.exe")
Copy-Item -LiteralPath $manifest -Destination (Join-Path $staging "AppxManifest.xml")
Copy-Item -LiteralPath $images -Destination $staging -Recurse

$msixName = "Evanesco-$Version-x64.msix"
$msixPath = Join-Path $dist $msixName
if (Test-Path -LiteralPath $msixPath) {
    Remove-Item -LiteralPath $msixPath -Force
}

& $makeAppx pack /d $staging /p $msixPath /o
if ($LASTEXITCODE -ne 0) {
    throw "MSIX packaging failed."
}

$appHash = Get-FileHash -Algorithm SHA256 -LiteralPath $appExe
$msixHash = Get-FileHash -Algorithm SHA256 -LiteralPath $msixPath
$msixSize = [math]::Round((Get-Item -LiteralPath $msixPath).Length / 1MB, 1)

Write-Host ""
Write-Host "Built $msixPath ($msixSize MB)"
Write-Host "Evanesco.exe SHA-256 $($appHash.Hash)"
Write-Host "$msixName SHA-256 $($msixHash.Hash)"
Write-Host ""
Write-Host "Package is unsigned. Upload it to Partner Center; the Store signs it."
Write-Host "Store ID 9P6NJFZ1JDRL"
