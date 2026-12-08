[CmdletBinding()]
param(
    [string]$Version = "2.0.0",
    [switch]$SkipTests,
    [switch]$SkipNpmInstall
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

$RepoRoot = $PSScriptRoot
Push-Location $RepoRoot

function Invoke-Checked {
    param(
        [string]$Description,
        [scriptblock]$Command
    )
    Write-Host "`n==> $Description" -ForegroundColor Cyan
    & $Command
    if ($LASTEXITCODE -ne 0) {
        throw "$Description failed with exit code $LASTEXITCODE."
    }
}

try {
    # 1. Build & test frontend UI (outputs to src/ui/dist/)
    if (-not $SkipNpmInstall) {
        Invoke-Checked "Install UI dependencies (npm ci)" {
            npm --prefix src/ui ci
        }
    } elseif (-not (Test-Path "src/ui/node_modules")) {
        Invoke-Checked "Install UI dependencies (npm ci)" {
            npm --prefix src/ui ci
        }
    }

    if (-not $SkipTests) {
        Invoke-Checked "Run frontend unit tests (Vitest)" {
            npm --prefix src/ui test
        }
    }

    Invoke-Checked "Build frontend production bundle (src/ui/dist)" {
        npm --prefix src/ui run build
    }

    if (-not (Test-Path "src/ui/dist/index.html")) {
        throw "Frontend build did not produce src/ui/dist/index.html."
    }

    # 2. Publish self-contained win-x64 application
    $distDir = Join-Path $RepoRoot "dist"
    $publishDir = Join-Path $distDir "publish"
    if (Test-Path $publishDir) {
        Remove-Item -LiteralPath $publishDir -Recurse -Force
    }
    New-Item -ItemType Directory -Path $publishDir -Force | Out-Null

    Invoke-Checked "Publish XboxControllerStudio.App (win-x64 self-contained)" {
        dotnet publish src/XboxControllerStudio.App/XboxControllerStudio.App.csproj `
            -c Release `
            -r win-x64 `
            --self-contained true `
            -p:Version=$Version `
            -o $publishDir
    }

    $exePath = Join-Path $publishDir "XboxControllerStudio.exe"
    $wwwrootIndex = Join-Path $publishDir "wwwroot\index.html"
    $wwwrootGlb = Join-Path $publishDir "wwwroot\models\xbox_controller.glb"
    if (-not (Test-Path -LiteralPath $exePath)) {
        throw "Publish output missing expected executable: $exePath"
    }
    if (-not (Test-Path -LiteralPath $wwwrootIndex)) {
        throw "Publish output missing bundled UI entrypoint: $wwwrootIndex"
    }
    if (-not (Test-Path -LiteralPath $wwwrootGlb)) {
        throw "Publish output missing bundled 3D controller GLB: $wwwrootGlb"
    }

    # 3. Run .NET unit & acceptance tests (after publish so acceptance checks validate fresh artifacts)
    if (-not $SkipTests) {
        Invoke-Checked "Run .NET test suite (Release)" {
            dotnet test XboxControllerStudio.sln -c Release
        }
    }

    # 4. Restore WiX v7 local tool & build MSI installer
    Invoke-Checked "Restore .NET local tools (WiX v7)" {
        dotnet tool restore
    }

    $extList = (dotnet wix extension list --acceptEula wix7 -g 2>$null | Out-String)
    if ($extList -notmatch "WixToolset\.Util\.wixext\s+7\.0\.1") {
        Invoke-Checked "Install WixToolset.Util.wixext 7.0.1" {
            dotnet wix extension add --acceptEula wix7 -g WixToolset.Util.wixext/7.0.1
        }
    }

    $iconPath = (Resolve-Path (Join-Path $RepoRoot "src\XboxControllerStudio.App\Resources\app.ico")).Path
    $msiPath = Join-Path $distDir "XboxControllerStudio-$Version-x64.msi"
    if (Test-Path -LiteralPath $msiPath) {
        Remove-Item -LiteralPath $msiPath -Force
    }

    Invoke-Checked "Build Windows MSI installer ($msiPath)" {
        dotnet wix build --acceptEula wix7 installer/Package.wxs `
            -arch x64 `
            -pdbtype none `
            -ext WixToolset.Util.wixext `
            -d "PublishDir=$publishDir" `
            -d "IconPath=$iconPath" `
            -d "Version=$Version" `
            -o $msiPath
    }

    if (-not (Test-Path -LiteralPath $msiPath)) {
        throw "MSI build did not produce expected installer: $msiPath"
    }

    # 5. Create portable ZIP archive
    $zipPath = Join-Path $distDir "XboxControllerStudio-$Version-win-x64.zip"
    if (Test-Path -LiteralPath $zipPath) {
        Remove-Item -LiteralPath $zipPath -Force
    }
    Write-Host "`n==> Create portable ZIP archive ($zipPath)" -ForegroundColor Cyan
    Compress-Archive -Path (Join-Path $publishDir "*") -DestinationPath $zipPath -CompressionLevel Optimal

    Write-Host "`n=== Build Succeeded ===" -ForegroundColor Green
    Write-Host "  Publish : $publishDir"
    Write-Host "  MSI     : $msiPath"
    Write-Host "  Portable: $zipPath"
}
finally {
    Pop-Location
}
