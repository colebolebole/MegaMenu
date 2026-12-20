# Builds MegaMenu.dll against the installed game and copies it into BepInEx\plugins.
param(
    [string]$Game = (& "$PSScriptRoot\tools\Find-Game.ps1"),
    [switch]$SelfTest,   # test build: starts a run by itself and checks every cheat
    [switch]$NoInstall
)
$ErrorActionPreference = 'Stop'
$dotnet = "$PSScriptRoot\.tools\dotnet\dotnet.exe"
$csc = (Get-ChildItem "$PSScriptRoot\.tools\dotnet\sdk\*\Roslyn\bincore\csc.dll" | Select-Object -Last 1).FullName
$out = "$PSScriptRoot\bin"
New-Item -ItemType Directory -Force $out | Out-Null

$refs = @(Get-ChildItem "$Game\dotnet\*.dll" | Where-Object {
        try { [void][Reflection.AssemblyName]::GetAssemblyName($_.FullName); $true } catch { $false } })
$refs += Get-ChildItem "$Game\BepInEx\core\*.dll" | Where-Object Name -match '^(0Harmony|BepInEx\.Core|BepInEx\.Unity\.(IL2CPP|Common)|Il2CppInterop\.(Runtime|Common))\.dll$'
$refs += Get-ChildItem "$Game\BepInEx\interop\*.dll"

$lines = @('-nologo', '-nostdlib+', '-target:library', '-optimize+', '-langversion:latest', '-nowarn:CS1701,CS1702',
    "-out:`"$out\MegaMenu.dll`"")
if ($SelfTest) { $lines += '-define:SELFTEST' }
$lines += $refs | ForEach-Object { "-r:`"$($_.FullName)`"" }
$lines += Get-ChildItem "$PSScriptRoot\src\*.cs" | ForEach-Object { "`"$($_.FullName)`"" }
[IO.File]::WriteAllLines("$out\build.rsp", $lines)

& $dotnet $csc -noconfig "@$out\build.rsp"
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
if (-not $NoInstall) {
    $plugins = "$Game\BepInEx\plugins\MegaMenu"
    New-Item -ItemType Directory -Force $plugins | Out-Null
    Copy-Item "$out\MegaMenu.dll" $plugins -Force
    "Installed to $plugins"
}
