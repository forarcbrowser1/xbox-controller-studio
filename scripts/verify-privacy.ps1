[CmdletBinding()]
param(
    [string]$RepoRoot = ""
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

if ([string]::IsNullOrWhiteSpace($RepoRoot)) {
    $RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
}

Write-Host "=== Xbox Controller Studio Privacy & Git Hygiene Verification ===" -ForegroundColor Cyan

$failures = [System.Collections.Generic.List[string]]::new()

Push-Location $RepoRoot
try {
    # 1. Verify git author configuration
    $expectedEmail = "250576741+forarcbrowser1@users.noreply.github.com"
    $expectedName = "forarcbrowser1"

    $gitEmail = (git config user.email 2>$null | Out-String).Trim()
    $gitName = (git config user.name 2>$null | Out-String).Trim()

    if ($gitEmail -ne $expectedEmail) {
        $failures.Add("git config user.email is '$gitEmail' (expected '$expectedEmail')")
    } else {
        Write-Host "[OK] git user.email = $gitEmail" -ForegroundColor Green
    }

    if ($gitName -ne $expectedName) {
        $failures.Add("git config user.name is '$gitName' (expected '$expectedName')")
    } else {
        Write-Host "[OK] git user.name = $gitName" -ForegroundColor Green
    }

    # 2. Collect all non-ignored repository files + installer/** + scripts/**
    $fileSet = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)

    $gitFiles = git ls-files --cached --others --exclude-standard
    foreach ($rel in $gitFiles) {
        if (-not [string]::IsNullOrWhiteSpace($rel)) {
            $full = Join-Path $RepoRoot ($rel -replace '/', '\')
            if (Test-Path -LiteralPath $full -PathType Leaf) {
                [void]$fileSet.Add($full)
            }
        }
    }

    foreach ($dirName in @("installer", "scripts")) {
        $dirPath = Join-Path $RepoRoot $dirName
        if (Test-Path -LiteralPath $dirPath) {
            Get-ChildItem -LiteralPath $dirPath -Recurse -File | ForEach-Object {
                [void]$fileSet.Add($_.FullName)
            }
        }
    }

    Write-Host "Scanning $($fileSet.Count) repository files (tracked + non-ignored + installer + scripts)..."

    $usersPathRegex = '(?i)c:[\\/]+users[\\/]+'
    $secretRegex = '(ghp_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,}|AKIA[0-9A-Z]{16}|-----BEGIN [A-Z ]*PRIVATE KEY-----)'
    $emailRegex = '[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}'
    $allowedEmails = @(
        $expectedEmail,
        "opensource@apple.com",
        "example@example.com"
    )

    $currentUser = $env:USERNAME
    $checkUsername = -not [string]::IsNullOrWhiteSpace($currentUser)
    $userWordRegex = if ($checkUsername) { "\b$([regex]::Escape($currentUser))\b" } else { $null }

    $binaryExts = @(".ico", ".png", ".jpg", ".jpeg", ".woff", ".woff2", ".ttf", ".exe", ".dll", ".pdb", ".msi", ".zip", ".glb")
    $checkedGlbs = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)

    function Test-GlbJsonPrivacy {
        param(
            [Parameter(Mandatory = $true)][string]$FilePath
        )

        $resolved = (Resolve-Path -LiteralPath $FilePath).Path
        if (-not $checkedGlbs.Add($resolved)) {
            return
        }

        $relPath = $resolved.Substring($RepoRoot.Length).TrimStart('\', '/')
        $bytes = [System.IO.File]::ReadAllBytes($resolved)
        if ($bytes.Length -lt 20) {
            $failures.Add("${relPath}: invalid GLB file (length $($bytes.Length) < 20 bytes)")
            return
        }

        $magic = [System.Text.Encoding]::ASCII.GetString($bytes, 0, 4)
        if ($magic -cne "glTF") {
            $failures.Add("${relPath}: invalid GLB magic '$magic' (expected 'glTF')")
            return
        }

        $jsonLen = [System.BitConverter]::ToUInt32($bytes, 12)
        $chunkType = [System.Text.Encoding]::ASCII.GetString($bytes, 16, 4)
        if ($chunkType -cne "JSON") {
            $failures.Add("${relPath}: expected GLB chunk 0 type 'JSON', got '$chunkType'")
            return
        }

        if ((20L + [long]$jsonLen) -gt [long]$bytes.Length) {
            $failures.Add("${relPath}: invalid GLB JSON chunk length ($jsonLen exceeds file size $($bytes.Length))")
            return
        }

        $jsonText = [System.Text.Encoding]::UTF8.GetString($bytes, 20, [int]$jsonLen)

        if ($jsonText -match $usersPathRegex) {
            $failures.Add("${relPath}: GLB JSON chunk contains local Windows user path pattern")
        }

        if ($jsonText -match $secretRegex) {
            $failures.Add("${relPath}: GLB JSON chunk matches potential secret/token pattern")
        }

        if ($checkUsername -and ($jsonText -cmatch $userWordRegex)) {
            $failures.Add("${relPath}: GLB JSON chunk contains local username token '$currentUser'")
        }

        foreach ($m in [regex]::Matches($jsonText, $emailRegex)) {
            $email = $m.Value
            if ($allowedEmails -notcontains $email) {
                $failures.Add("${relPath}: GLB JSON chunk contains unexpected email '$email'")
            }
        }

        Write-Host "[OK] GLB JSON header verified ($relPath, $jsonLen bytes)" -ForegroundColor Green
    }

    foreach ($file in ($fileSet | Sort-Object)) {
        $ext = [System.IO.Path]::GetExtension($file).ToLowerInvariant()
        if ($ext -eq ".glb") {
            Test-GlbJsonPrivacy -FilePath $file
            continue
        }
        if ($binaryExts -contains $ext) {
            continue
        }

        $relPath = $file.Substring($RepoRoot.Length).TrimStart('\', '/')
        $lines = Get-Content -LiteralPath $file -ErrorAction SilentlyContinue
        if ($null -eq $lines) { continue }

        $lineNum = 0
        foreach ($line in $lines) {
            $lineNum++

            if ($line -match $usersPathRegex) {
                $failures.Add("${relPath}:${lineNum}: contains local Windows user path pattern")
            }

            if ($line -match $secretRegex) {
                $failures.Add("${relPath}:${lineNum}: matches potential secret/token pattern")
            }

            # Check standalone local username in source, docs, installer, and scripts (skip lockfiles/vendor)
            if ($checkUsername -and $relPath -notmatch '(?i)package-lock\.json$') {
                if ($line -cmatch $userWordRegex) {
                    $failures.Add("${relPath}:${lineNum}: contains local username token '$currentUser'")
                }
            }

            # Check emails outside lockfile/dependency metadata
            if ($relPath -notmatch '(?i)package-lock\.json$') {
                foreach ($m in [regex]::Matches($line, $emailRegex)) {
                    $email = $m.Value
                    if ($allowedEmails -notcontains $email) {
                        $failures.Add("${relPath}:${lineNum}: unexpected email '$email'")
                    }
                }
            }
        }
    }

    # Explicitly verify source GLB asset JSON header
    $sourceGlb = Join-Path $RepoRoot "src\ui\public\models\xbox_controller.glb"
    if (-not (Test-Path -LiteralPath $sourceGlb -PathType Leaf)) {
        $failures.Add("src/ui/public/models/xbox_controller.glb is missing")
    } else {
        Test-GlbJsonPrivacy -FilePath $sourceGlb
    }

    # 3. Scan compiled dist/publish binaries & wwwroot assets for user path leaks
    $publishDir = Join-Path $RepoRoot "dist\publish"
    if (Test-Path -LiteralPath $publishDir) {
        $appBinaries = Get-ChildItem -LiteralPath $publishDir -File | Where-Object {
            $_.Name -like "XboxControllerStudio*" -and ($_.Extension -in @(".exe", ".dll", ".json"))
        }
        $wwwrootFiles = @()
        $wwwrootDir = Join-Path $publishDir "wwwroot"
        if (Test-Path -LiteralPath $wwwrootDir) {
            $wwwrootFiles = Get-ChildItem -LiteralPath $wwwrootDir -Recurse -File
        }

        $publishTargets = @($appBinaries) + @($wwwrootFiles)
        Write-Host "Scanning $($publishTargets.Count) dist/publish app binaries & web assets..."

        foreach ($binFile in $publishTargets) {
            if ($binFile.Extension.ToLowerInvariant() -eq ".glb") {
                Test-GlbJsonPrivacy -FilePath $binFile.FullName
                continue
            }

            $bytes = [System.IO.File]::ReadAllBytes($binFile.FullName)
            $utf8Text = [System.Text.Encoding]::UTF8.GetString($bytes)
            $utf16Text = [System.Text.Encoding]::Unicode.GetString($bytes)

            if ($utf8Text -match $usersPathRegex -or $utf16Text -match $usersPathRegex) {
                $relBin = $binFile.FullName.Substring($RepoRoot.Length).TrimStart('\', '/')
                $failures.Add("${relBin}: compiled/published artifact contains local Windows user profile path")
            }

            if ($checkUsername) {
                $userPathPattern = "(?i)users[\\/]+$([regex]::Escape($currentUser))\b"
                if ($utf8Text -match $userPathPattern -or $utf16Text -match $userPathPattern) {
                    $relBin = $binFile.FullName.Substring($RepoRoot.Length).TrimStart('\', '/')
                    $failures.Add("${relBin}: compiled/published artifact contains local user directory")
                }
            }
        }

        $publishGlb = Join-Path $publishDir "wwwroot\models\xbox_controller.glb"
        if (-not (Test-Path -LiteralPath $publishGlb -PathType Leaf)) {
            $failures.Add("dist/publish/wwwroot/models/xbox_controller.glb is missing")
        } else {
            Test-GlbJsonPrivacy -FilePath $publishGlb
        }
    } else {
        Write-Warning "dist/publish not found; skipping binary leak scan (run build.ps1 first)."
    }
}
finally {
    Pop-Location
}

if ($failures.Count -gt 0) {
    Write-Host "`nPRIVACY CHECK FAILED ($($failures.Count) issue(s)):" -ForegroundColor Red
    foreach ($f in $failures) {
        Write-Host "  - $f" -ForegroundColor Red
    }
    exit 1
}

Write-Host "[OK] Privacy & git hygiene check passed with 0 issues." -ForegroundColor Green
exit 0
