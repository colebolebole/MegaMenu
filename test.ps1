# Builds the self-test version, runs it in the game, prints the results, then restores the normal build.
param([string]$Game = (& "$PSScriptRoot\tools\Find-Game.ps1"), [int]$TimeoutSeconds = 420)
$ErrorActionPreference = 'Stop'
if (Get-Process Megabonk -ErrorAction SilentlyContinue) { throw 'Close Megabonk first.' }

Add-Type @"
using System; using System.Runtime.InteropServices;
public static class TestMouse {
  [StructLayout(LayoutKind.Sequential)] struct P { public int X, Y; }
  [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(P p);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w, out uint pid);
  [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr w, ref P p);
  [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] static extern void mouse_event(uint f, int x, int y, uint d, UIntPtr e);
  static uint Pid(IntPtr w) { uint p; GetWindowThreadProcessId(w, out p); return p; }
  // Clicks only when the game is in front and is the window under the cursor.
  public static string Click(uint pid, int x, int y) {
    var old = SetThreadDpiAwarenessContext(new IntPtr(-4));
    try {
      var w = GetForegroundWindow();
      if (Pid(w) != pid) return "not clicked: game is not in front";
      var p = new P { X = x, Y = y }; ClientToScreen(w, ref p);
      SetCursorPos(p.X, p.Y); System.Threading.Thread.Sleep(150);
      if (Pid(WindowFromPoint(p)) != pid) return "not clicked: another window covers the game";
      mouse_event(2, 0, 0, 0, UIntPtr.Zero); System.Threading.Thread.Sleep(80); mouse_event(4, 0, 0, 0, UIntPtr.Zero);
      return "clicked at " + p.X + "," + p.Y;
    } finally { SetThreadDpiAwarenessContext(old); }
  }
}
"@
$log = "$Game\BepInEx\LogOutput.log"
$saves = "$env:USERPROFILE\AppData\LocalLow\Ved\Megabonk\Saves"
function Get-SaveHashes { Get-ChildItem $saves -Recurse -Filter *.json | ForEach-Object { "$($_.Name) $((Get-FileHash $_.FullName).Hash)" } }

& "$PSScriptRoot\build.ps1" -Game $Game -SelfTest
$proc = $null
try {
    Remove-Item $log -ErrorAction SilentlyContinue   # so an old result is never read as a new one
    Remove-Item "$Game\BepInEx\megamenu-test-*.bmp" -ErrorAction SilentlyContinue
    $before = Get-SaveHashes
    # The test build reads and writes this copy. A second copy stays in the project as a safety net.
    $testDir = "$Game\BepInEx\megamenu-test"; $safety = "$PSScriptRoot\save-backup\before-last-test"
    foreach ($d in $testDir, $safety) {
        if (Test-Path $d) { Remove-Item $d -Recurse -Force }
        New-Item -ItemType Directory -Force $d | Out-Null
        Copy-Item $saves $d -Recurse
    }
    $cfg = "$Game\BepInEx\config\megamenu.megabonk.cfg"; $cfgText = if (Test-Path $cfg) { [IO.File]::ReadAllText($cfg) }
    [IO.File]::WriteAllText($cfg, "[Skins]`r`n`r`nUnlocked = GhostAcidRoberto`r`n")   # as saved by 1.0.0; the real settings are put back afterwards
    Start-Process 'steam://rungameid/3405340'
    $clock = [Diagnostics.Stopwatch]::StartNew(); $state = 'TIMEOUT'; $hungSince = $null; $clicked = $null
    while ($clock.Elapsed.TotalSeconds -lt $TimeoutSeconds) {
        if (-not $proc) { $proc = Get-Process Megabonk -ErrorAction SilentlyContinue | Select-Object -First 1 }
        if ((Test-Path $log) -and (Select-String -Path $log -Pattern 'TEST DONE' -Quiet)) { $state = 'DONE'; break }
        if ($proc -and $proc.HasExited) { $state = 'GAME EXITED'; break }
        if ($proc -and -not $clicked -and (Test-Path $log)) {
            $m = Select-String -Path $log -Pattern 'TEST CLICK (\d+) (\d+)' | Select-Object -First 1
            if ($m) { $clicked = [TestMouse]::Click($proc.Id, $m.Matches[0].Groups[1].Value, $m.Matches[0].Groups[2].Value); "Mouse: $clicked" }
        }
        if ($proc) {   # stop early on a real hang instead of waiting for the timeout
            $proc.Refresh()
            if ($proc.HasExited -or $proc.Responding) { $hungSince = $null }
            elseif (-not $hungSince) { $hungSince = $clock.Elapsed }
            elseif (($clock.Elapsed - $hungSince).TotalSeconds -gt 25) { $state = 'HUNG'; break }
        }
        Start-Sleep -Milliseconds 500
    }
    "State: $state after $([int]$clock.Elapsed.TotalSeconds)s"
    if (Test-Path $log) { Select-String -Path $log -Pattern 'TEST ', '\[Error', '\[Fatal', 'MegaMenu' | Select-Object -First 120 | ForEach-Object Line }
}
finally {
    if ($proc -and -not $proc.HasExited) {
        [void]$proc.CloseMainWindow()
        if (-not $proc.WaitForExit(15000)) { $proc.Kill(); $proc.WaitForExit() }
    }
    if ($cfgText) { [IO.File]::WriteAllText($cfg, $cfgText) } elseif ($cfg -and (Test-Path $cfg)) { Remove-Item $cfg }
    if ($testDir -and (Test-Path $testDir)) { Remove-Item $testDir -Recurse -Force }
    if ($before) { "Saves unchanged: $(-not (Compare-Object $before (Get-SaveHashes)))" }
    & "$PSScriptRoot\build.ps1" -Game $Game
}
