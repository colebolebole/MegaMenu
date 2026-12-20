# Prints the Megabonk folder, looked up in Steam's libraries.
$steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
if (-not $steam) { throw 'Steam was not found. Pass the game folder with -Game.' }
$libraries = Select-String -Path "$steam\steamapps\libraryfolders.vdf" -Pattern '"path"\s+"(.+)"' |
    ForEach-Object { $_.Matches[0].Groups[1].Value -replace '\\\\', '\' }
foreach ($library in $libraries) {
    if (Test-Path "$library\steamapps\common\Megabonk\GameAssembly.dll") { return "$library\steamapps\common\Megabonk" }
}
throw 'Megabonk was not found in any Steam library. Pass the game folder with -Game.'
