# Creates dist\MegaMenuSetup-<version>.exe and dist\MegaMenuBuilder.exe, the files for a release.
param([string]$Version = '1.0.1', [string]$Game = (& "$PSScriptRoot\tools\Find-Game.ps1"))
$ErrorActionPreference = 'Stop'
foreach ($file in 'src\Plugin.cs', 'builder\Common.cs', 'builder\Installer.cs') {
    if (-not [IO.File]::ReadAllText("$PSScriptRoot\$file").Contains($Version)) { throw "$file does not say version $Version" }
}
& "$PSScriptRoot\build.ps1" -Game $Game -NoInstall
& "$PSScriptRoot\build-exe.ps1"

$dotnet = "$PSScriptRoot\.tools\dotnet\dotnet.exe"
$csc = (Get-ChildItem "$PSScriptRoot\.tools\dotnet\sdk\*\Roslyn\bincore\csc.dll" | Select-Object -Last 1).FullName
$fx = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$bin = "$PSScriptRoot\bin"; $dist = "$PSScriptRoot\dist"
New-Item -ItemType Directory -Force $dist | Out-Null
(Get-FileHash "$Game\GameAssembly.dll").Hash | Set-Content "$bin\game.txt"

$lines = @('-nologo', '-nostdlib+', '-target:winexe', '-optimize+', '-langversion:latest', "-out:`"$dist\MegaMenuSetup-$Version.exe`"")
$lines += 'mscorlib', 'System', 'System.Core', 'System.Drawing', 'System.Windows.Forms', 'System.IO.Compression', 'System.IO.Compression.FileSystem' | ForEach-Object { "-r:`"$fx\$_.dll`"" }
$lines += "-resource:`"$bin\MegaMenu.dll`",MegaMenu.dll", "-resource:`"$PSScriptRoot\MegaMenuBuilder.exe`",MegaMenuBuilder.exe", "-resource:`"$bin\game.txt`",game.txt"
$lines += "`"$PSScriptRoot\builder\Common.cs`"", "`"$PSScriptRoot\builder\Installer.cs`""
[IO.File]::WriteAllLines("$bin\installer.rsp", $lines)
& $dotnet $csc -noconfig "@$bin\installer.rsp"
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
Copy-Item "$PSScriptRoot\MegaMenuBuilder.exe" $dist -Force
Get-ChildItem $dist | Select-Object Name, Length
