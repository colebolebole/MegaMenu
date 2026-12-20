# Creates MegaMenuBuilder.exe, with the mod's source code inside it.
$ErrorActionPreference = 'Stop'
$dotnet = "$PSScriptRoot\.tools\dotnet\dotnet.exe"
$csc = (Get-ChildItem "$PSScriptRoot\.tools\dotnet\sdk\*\Roslyn\bincore\csc.dll" | Select-Object -Last 1).FullName
$fx = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
New-Item -ItemType Directory -Force "$PSScriptRoot\bin" | Out-Null
$lines = @('-nologo', '-nostdlib+', '-target:exe', '-optimize+', '-langversion:latest', "-out:`"$PSScriptRoot\MegaMenuBuilder.exe`"")
$lines += 'mscorlib', 'System', 'System.Core', 'System.IO.Compression', 'System.IO.Compression.FileSystem' | ForEach-Object { "-r:`"$fx\$_.dll`"" }
$lines += Get-ChildItem "$PSScriptRoot\src\*.cs" -Exclude SelfTest.cs | ForEach-Object { "-resource:`"$($_.FullName)`",$($_.Name)" }
$lines += "`"$PSScriptRoot\builder\Common.cs`"", "`"$PSScriptRoot\builder\Builder.cs`""
[IO.File]::WriteAllLines("$PSScriptRoot\bin\exe.rsp", $lines)
& $dotnet $csc -noconfig "@$PSScriptRoot\bin\exe.rsp"
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
"Created $PSScriptRoot\MegaMenuBuilder.exe"
