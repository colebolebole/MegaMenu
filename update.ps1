# Checks whether Megabonk was updated. If it was: scans the new version, rebuilds the mod for it,
# and writes what is new to game-api\. New items, weapons, tomes, skins and stats join the menu by themselves.
param(
    [string]$Game,
    [switch]$Quiet,        # for the scheduled check: never starts the game, reports with a popup
    [switch]$Force,        # scan and rebuild even if nothing changed
    [switch]$Schedule,     # check automatically at logon and every hour
    [switch]$Unschedule,
    [string]$StateDir = "$PSScriptRoot\game-api"
)
$ErrorActionPreference = 'Stop'
$task = 'MegaMenu updater'

if ($Unschedule) { Unregister-ScheduledTask -TaskName $task -Confirm:$false; return 'Automatic checks are off.' }
if ($Schedule) {
    $action = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument "-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Quiet"
    $triggers = (New-ScheduledTaskTrigger -AtLogOn -User "$env:USERDOMAIN\$env:USERNAME"),
                (New-ScheduledTaskTrigger -Once -At (Get-Date) -RepetitionInterval (New-TimeSpan -Hours 1))
    $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
    Register-ScheduledTask -TaskName $task -Action $action -Trigger $triggers -Settings $settings -Force | Out-Null
    return 'Automatic checks are on. Turn them off with: update.ps1 -Unschedule'
}

function Show-Result([string]$text) {
    $text
    if ($Quiet) { [void](New-Object -ComObject WScript.Shell).Popup($text, 30, 'MegaMenu updater', 64) }
}

if (-not $Game) { $Game = & "$PSScriptRoot\tools\Find-Game.ps1" }
New-Item -ItemType Directory -Force $StateDir, "$PSScriptRoot\bin" | Out-Null

$manifest = Join-Path $Game '..\..\appmanifest_3405340.acf'
$build = 'unknown'
if (Test-Path $manifest) {
    $text = [IO.File]::ReadAllText((Resolve-Path $manifest))
    if ($text -match '"buildid"\s+"(\d+)"') { $build = $Matches[1] }
    if ($text -match '"StateFlags"\s+"(\d+)"' -and $Matches[1] -ne '4') { return 'Steam is still updating Megabonk. Try again when it is done.' }
}

# The code itself is compared, not only Steam's build number.
$gameHash = (Get-FileHash "$Game\GameAssembly.dll").Hash + (Get-FileHash "$Game\Megabonk_Data\il2cpp_data\Metadata\global-metadata.dat").Hash
$interopFile = "$Game\BepInEx\interop\assembly-hash.txt"
function Get-InteropHash { if (Test-Path $interopFile) { [IO.File]::ReadAllText($interopFile).Trim() } else { '' } }

$stateFile = "$StateDir\state.txt"
$state = @{}
if (Test-Path $stateFile) { Get-Content $stateFile | ForEach-Object { $k, $v = $_ -split '=', 2; $state[$k] = $v } }
if ($state.game -eq $gameHash -and -not $Force) { return "Megabonk has not changed since the last check (build $build)." }

if (Get-Process Megabonk -ErrorAction SilentlyContinue) { return 'Megabonk is running. Close it and run this again.' }

# After an update BepInEx has to rebuild its files, which it does when the game starts.
$stale = -not (Get-InteropHash) -or ($state.game -and $state.game -ne $gameHash -and $state.interop -eq (Get-InteropHash))
if ($stale) {
    if ($Quiet) {
        if ($state.waiting -ne $gameHash) {
            Show-Result 'Megabonk was updated. Start it once and close it again; the mod is rebuilt at the next check.'
            if ($state.game) { $state.waiting = $gameHash; $state.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" } | Set-Content $stateFile }
        }
        return
    }
    'Megabonk was updated. Starting it once so BepInEx can read the new version...'
    $log = "$Game\BepInEx\LogOutput.log"
    Remove-Item $log -ErrorAction SilentlyContinue
    Start-Process 'steam://rungameid/3405340'
    $clock = [Diagnostics.Stopwatch]::StartNew(); $proc = $null
    while (-not ((Test-Path $log) -and (Select-String -Path $log -Pattern 'Chainloader startup complete' -Quiet))) {
        if (-not $proc) { $proc = Get-Process Megabonk -ErrorAction SilentlyContinue | Select-Object -First 1 }
        if ($proc -and $proc.HasExited) { throw 'The game closed before BepInEx finished. See BepInEx\LogOutput.log.' }
        if ($clock.Elapsed.TotalMinutes -gt 8) { throw 'BepInEx did not finish in 8 minutes. See BepInEx\LogOutput.log.' }
        Start-Sleep -Milliseconds 500
    }
    if (-not $proc) { $proc = Get-Process Megabonk -ErrorAction SilentlyContinue | Select-Object -First 1 }
    if ($proc) { [void]$proc.CloseMainWindow(); if (-not $proc.WaitForExit(20000)) { $proc.Kill(); $proc.WaitForExit() } }
}

# Build the scanner, then scan.
$dotnet = "$PSScriptRoot\.tools\dotnet\dotnet.exe"
$csc = (Get-ChildItem "$PSScriptRoot\.tools\dotnet\sdk\*\Roslyn\bincore\csc.dll" | Select-Object -Last 1).FullName
$cecil = "$Game\BepInEx\core\Mono.Cecil.dll"
Copy-Item $cecil "$PSScriptRoot\bin" -Force
$refs = Get-ChildItem "$Game\dotnet\*.dll" | Where-Object { try { [void][Reflection.AssemblyName]::GetAssemblyName($_.FullName); $true } catch { $false } }
$lines = @('-nologo', '-nostdlib+', '-target:exe', '-langversion:latest', '-nowarn:CS1701,CS1702', "-out:`"$PSScriptRoot\bin\scanner.dll`"", "-r:`"$cecil`"") +
    ($refs | ForEach-Object { "-r:`"$($_.FullName)`"" }) + "`"$PSScriptRoot\tools\Scanner.cs`""
[IO.File]::WriteAllLines("$PSScriptRoot\bin\scanner.rsp", $lines)
& $dotnet $csc -noconfig "@$PSScriptRoot\bin\scanner.rsp"
if ($LASTEXITCODE -ne 0) { throw 'The scanner did not build.' }

$report = "$StateDir\changes-$build.md"
$scan = & $dotnet exec --runtimeconfig "$PSScriptRoot\tools\scanner.runtimeconfig.json" "$PSScriptRoot\bin\scanner.dll" "$Game\BepInEx\interop" "$PSScriptRoot\src" "$StateDir\api.txt" "$StateDir\api.new.txt" $report "build $build"
$code = $LASTEXITCODE
$scan
if ($code -notin 0, 3) { throw 'The scan failed.' }
if ($code -eq 3) { return Show-Result "This Megabonk update removed something MegaMenu needs, so the mod was not rebuilt. It needs a code fix. See $report" }

try { & "$PSScriptRoot\build.ps1" -Game $Game }
catch { return Show-Result "MegaMenu does not build against this Megabonk update and needs a code fix. $report lists what changed." }

# Recorded only once everything worked, so a failed update is tried again.
Move-Item "$StateDir\api.new.txt" "$StateDir\api.txt" -Force
"game=$gameHash", "interop=$(Get-InteropHash)", "build=$build" | Set-Content $stateFile
$new = @($scan | Where-Object { $_ -match '^\s+NEW ' }).Count
Show-Result "MegaMenu is up to date with Megabonk build $build.$(if ($new) { " New content: $new entries, listed in $report" })"
