[CmdletBinding()]
param(
    [string]$MsiPath = "",
    [string]$ExpectedVersion = "2.0.0"
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
if ([string]::IsNullOrWhiteSpace($MsiPath)) {
    $MsiPath = Join-Path $RepoRoot "dist\XboxControllerStudio-$ExpectedVersion-x64.msi"
}

if (-not (Test-Path -LiteralPath $MsiPath)) {
    throw "MSI package not found at '$MsiPath'. Run .\build.ps1 first."
}
$MsiPath = (Resolve-Path -LiteralPath $MsiPath).Path

Write-Host "=== Xbox Controller Studio Installer Verification ===" -ForegroundColor Cyan
Write-Host "MSI: $MsiPath"

$installDir = Join-Path $env:LOCALAPPDATA "Programs\XboxControllerStudio"
$startMenuShortcut = Join-Path ([Environment]::GetFolderPath("StartMenu")) "Programs\Xbox Controller Studio.lnk"
$desktopShortcut = Join-Path ([Environment]::GetFolderPath("Desktop")) "Xbox Controller Studio.lnk"
$runKeyPath = "HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run"
$appDataConfigDir = Join-Path $env:APPDATA "XboxControllerStudio"
$appDataConfigFile = Join-Path $appDataConfigDir "config.json"
$hadUserConfig = Test-Path -LiteralPath $appDataConfigFile

$installLog = Join-Path $env:TEMP ("XboxControllerStudio-install-" + [guid]::NewGuid().ToString("N") + ".log")
$uninstallLog = Join-Path $env:TEMP ("XboxControllerStudio-uninstall-" + [guid]::NewGuid().ToString("N") + ".log")

function Get-OtherRunValues {
    if (-not (Test-Path -LiteralPath $runKeyPath)) {
        return @{}
    }
    $props = Get-ItemProperty -LiteralPath $runKeyPath
    $map = @{}
    foreach ($p in $props.PSObject.Properties) {
        if ($p.Name -in @("PSPath", "PSParentPath", "PSChildName", "PSDrive", "PSProvider", "XboxControllerStudio")) {
            continue
        }
        $map[$p.Name] = [string]$p.Value
    }
    return $map
}

$baselineRunValues = Get-OtherRunValues

try {
    # 1. Silent Install
    Write-Host "`n[1/5] Running silent install (msiexec /i ... /qn)..." -ForegroundColor Cyan
    $procInstall = Start-Process -FilePath "msiexec.exe" -ArgumentList @("/i", "`"$MsiPath`"", "/qn", "/norestart", "/l*v", "`"$installLog`"") -Wait -PassThru
    if ($procInstall.ExitCode -ne 0) {
        throw "msiexec install failed with exit code $($procInstall.ExitCode). See log: $installLog"
    }
    Write-Host "[OK] Silent install exited with 0." -ForegroundColor Green

    # 2. Verify installed files, shortcuts, and ARP metadata
    Write-Host "`n[2/5] Verifying installed files, shortcuts, and ARP metadata..." -ForegroundColor Cyan
    $installedExe = Join-Path $installDir "XboxControllerStudio.exe"
    $installedIndex = Join-Path $installDir "wwwroot\index.html"
    $installedGlb = Join-Path $installDir "wwwroot\models\xbox_controller.glb"

    if (-not (Test-Path -LiteralPath $installedExe)) {
        throw "Installed executable missing: $installedExe"
    }
    if (-not (Test-Path -LiteralPath $installedIndex)) {
        throw "Installed WebView UI entrypoint missing: $installedIndex"
    }
    if (-not (Test-Path -LiteralPath $installedGlb)) {
        throw "Installed 3D controller GLB model missing: $installedGlb"
    }
    if (-not (Test-Path -LiteralPath $startMenuShortcut)) {
        throw "Start Menu shortcut missing: $startMenuShortcut"
    }
    if (-not (Test-Path -LiteralPath $desktopShortcut)) {
        throw "Desktop shortcut missing: $desktopShortcut"
    }

    $uninstallRoots = @(
        "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall",
        "HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall"
    )
    $arpEntry = Get-ChildItem $uninstallRoots -ErrorAction SilentlyContinue |
        Get-ItemProperty -ErrorAction SilentlyContinue |
        Where-Object { $_.PSObject.Properties["DisplayName"] -and $_.DisplayName -eq "Xbox Controller Studio" } |
        Select-Object -First 1

    if ($null -eq $arpEntry) {
        throw "Add/Remove Programs entry for 'Xbox Controller Studio' not found in HKCU/HKLM Uninstall registry."
    }
    if ($arpEntry.DisplayVersion -ne $ExpectedVersion) {
        throw "ARP DisplayVersion mismatch: got '$($arpEntry.DisplayVersion)', expected '$ExpectedVersion'."
    }
    if ($arpEntry.Publisher -ne "Xbox Controller Studio") {
        throw "ARP Publisher mismatch: got '$($arpEntry.Publisher)', expected 'Xbox Controller Studio'."
    }

    Write-Host "[OK] Installed files, shortcuts, and ARP DisplayVersion=$($arpEntry.DisplayVersion) verified." -ForegroundColor Green

    # 3. Launch installed app (--background) and verify it stays healthy & crash-free (>= 6s, no WerFault / Event Log errors)
    Write-Host "`n[3/5] Launching installed XboxControllerStudio.exe --background..." -ForegroundColor Cyan
    $launchStartTime = Get-Date
    $appProc = Start-Process -FilePath $installedExe -ArgumentList "--background" -PassThru

    $werFaultDetected = $false
    for ($sec = 1; $sec -le 7; $sec++) {
        Start-Sleep -Seconds 1
        $werProcs = Get-CimInstance Win32_Process -Filter "Name like 'WerFault%' OR Name like 'WerMgr%'" -ErrorAction SilentlyContinue
        foreach ($wp in @($werProcs)) {
            $cmd = [string]$wp.CommandLine
            if ($wp.ParentProcessId -eq $appProc.Id -or $cmd -match "(^|\D)$($appProc.Id)(\D|$)" -or $cmd -match "XboxControllerStudio") {
                $werFaultDetected = $true
            }
        }
        $appProc.Refresh()
        if ($appProc.HasExited) {
            throw "Installed XboxControllerStudio.exe exited prematurely after ${sec}s with code $($appProc.ExitCode)."
        }
        if ($werFaultDetected) {
            throw "Windows Error Reporting (WerFault) detected for XboxControllerStudio.exe (PID $($appProc.Id)) during startup."
        }
    }

    $crashEvents = Get-WinEvent -FilterHashtable @{
        LogName = "Application"
        StartTime = $launchStartTime.AddSeconds(-2)
    } -ErrorAction SilentlyContinue | Where-Object {
        $_.ProviderName -in @(".NET Runtime", "Application Error", "Windows Error Reporting") -and
        $_.Message -match "XboxControllerStudio"
    }
    if ($null -ne $crashEvents -and @($crashEvents).Count -gt 0) {
        $firstMsg = (@($crashEvents)[0].Message -replace '\s+', ' ').Trim()
        throw "Application Event Log recorded a crash/error for XboxControllerStudio since launch: $firstMsg"
    }

    $liveProc = Get-Process -Id $appProc.Id -ErrorAction SilentlyContinue
    if ($null -eq $liveProc -or $liveProc.HasExited) {
        throw "Installed XboxControllerStudio.exe (PID $($appProc.Id)) is no longer alive."
    }
    if (-not $liveProc.Responding) {
        throw "Installed XboxControllerStudio.exe (PID $($appProc.Id)) is not responding."
    }
    Write-Host "[OK] Installed app stayed alive, responsive, and crash-free for 7s (PID $($appProc.Id))." -ForegroundColor Green

    # Simulate user enabling 'Start with Windows' so uninstall cleanup is verified
    if (-not (Test-Path -LiteralPath $runKeyPath)) {
        New-Item -Path $runKeyPath -Force | Out-Null
    }
    Set-ItemProperty -LiteralPath $runKeyPath -Name "XboxControllerStudio" -Value "`"$installedExe`" --background" -Type String

    # 4. Silent Uninstall while app is running (verifies util:CloseApplication + Run cleanup)
    Write-Host "`n[4/5] Running silent uninstall while app is running (msiexec /x ... /qn)..." -ForegroundColor Cyan
    $procUninstall = Start-Process -FilePath "msiexec.exe" -ArgumentList @("/x", "`"$MsiPath`"", "/qn", "/norestart", "/l*v", "`"$uninstallLog`"") -Wait -PassThru
    if ($procUninstall.ExitCode -ne 0) {
        throw "msiexec uninstall failed with exit code $($procUninstall.ExitCode). See log: $uninstallLog"
    }
    Write-Host "[OK] Silent uninstall exited with 0." -ForegroundColor Green

    # 5. Verify clean removal and zero collateral damage
    Write-Host "`n[5/5] Verifying clean removal and registry preservation..." -ForegroundColor Cyan
    Start-Sleep -Milliseconds 500

    $stillRunning = Get-Process -Name "XboxControllerStudio" -ErrorAction SilentlyContinue
    if ($null -ne $stillRunning) {
        throw "XboxControllerStudio.exe is still running after uninstall (PIDs: $($stillRunning.Id -join ', '))."
    }

    if (Test-Path -LiteralPath $installDir) {
        throw "Install directory still exists after uninstall: $installDir"
    }
    if (Test-Path -LiteralPath $startMenuShortcut) {
        throw "Start Menu shortcut still exists after uninstall: $startMenuShortcut"
    }
    if (Test-Path -LiteralPath $desktopShortcut) {
        throw "Desktop shortcut still exists after uninstall: $desktopShortcut"
    }

    $arpAfter = Get-ChildItem $uninstallRoots -ErrorAction SilentlyContinue |
        Get-ItemProperty -ErrorAction SilentlyContinue |
        Where-Object { $_.PSObject.Properties["DisplayName"] -and $_.DisplayName -eq "Xbox Controller Studio" }
    if ($null -ne $arpAfter) {
        throw "ARP entry still present after uninstall."
    }

    if (-not (Test-Path -LiteralPath $runKeyPath)) {
        throw "CRITICAL: HKCU Run key itself was removed!"
    }
    $runAfterProps = Get-ItemProperty -LiteralPath $runKeyPath
    if ($runAfterProps.PSObject.Properties["XboxControllerStudio"]) {
        throw "HKCU\...\Run\XboxControllerStudio value was not removed on uninstall."
    }

    $afterRunValues = Get-OtherRunValues
    foreach ($kv in $baselineRunValues.GetEnumerator()) {
        if (-not $afterRunValues.ContainsKey($kv.Key) -or $afterRunValues[$kv.Key] -ne $kv.Value) {
            throw "Pre-existing HKCU Run entry '$($kv.Key)' was altered or removed!"
        }
    }

    if ($hadUserConfig -and -not (Test-Path -LiteralPath $appDataConfigFile)) {
        throw "User configuration file in AppData was unexpectedly deleted: $appDataConfigFile"
    }

    Remove-Item -LiteralPath $installLog, $uninstallLog -Force -ErrorAction SilentlyContinue
    Write-Host "[OK] Clean uninstall verified: files, shortcuts, ARP, and Run\XboxControllerStudio removed; other Run entries & user AppData preserved." -ForegroundColor Green
}
catch {
    Write-Host "`nINSTALLER VERIFICATION FAILED: $_" -ForegroundColor Red
    Write-Host "Logs (if created):`n  Install  : $installLog`n  Uninstall: $uninstallLog"
    exit 1
}

exit 0
