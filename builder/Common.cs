// Shared by MegaMenuBuilder.exe and the installer.
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Win32;

[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0.0")]
[assembly: AssemblyProduct("MegaMenu")]

static class Common
{
    const string BepInExUrl = "https://builds.bepinex.dev/projects/bepinex_be/794/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.794%2B54792c7.zip";
    const string BepInExSha256 = "0db23e255f957d8c8e1eb5fa4c3a02487b14b9440eb2864abf30e9ec76ca1f60";

    public static bool IsGame(string folder) => !string.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder, "GameAssembly.dll")) && File.Exists(Path.Combine(folder, "Megabonk.exe"));
    public static bool HasBepInEx(string game) => File.Exists(Path.Combine(game, "winhttp.dll")) && Directory.Exists(Path.Combine(game, "BepInEx", "core"));
    public static bool GameRunning => Process.GetProcessesByName("Megabonk").Length > 0;
    public static string PluginFolder(string game) => Path.Combine(game, "BepInEx", "plugins", "MegaMenu");

    public static string FindGame()
    {
        var steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string
                 ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string;
        var list = steam == null ? null : Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (list == null || !File.Exists(list)) return null;
        return Regex.Matches(File.ReadAllText(list), "\"path\"\\s+\"(.+?)\"").Cast<Match>()
            .Select(m => Path.Combine(m.Groups[1].Value.Replace(@"\\", @"\"), "steamapps", "common", "Megabonk"))
            .FirstOrDefault(IsGame);
    }

    public static string BepInExZip(string folder, Action ask, Action<int> progress) =>
        Download(folder, "bepinex.zip", BepInExUrl, SHA256.Create(), BepInExSha256, ask, progress);

    /// Returns a file that matches its known checksum, downloading it only if needed and allowed.
    public static string Download(string folder, string name, string url, HashAlgorithm hash, string expected, Action ask, Action<int> progress)
    {
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, name);
        if (File.Exists(file) && Matches(file, hash, expected)) return file;

        ask();
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var partial = file + ".partial";
        using (var response = WebRequest.Create(url).GetResponse())
        using (var from = response.GetResponseStream())
        using (var to = File.Create(partial))
        {
            var buffer = new byte[1 << 16];
            long done = 0; int read, shown = -1;
            while ((read = from.Read(buffer, 0, buffer.Length)) > 0)
            {
                to.Write(buffer, 0, read);
                done += read;
                var percent = response.ContentLength > 0 ? (int)(done * 100 / response.ContentLength) : 0;
                if (percent != shown) progress(shown = percent);
            }
        }
        if (!Matches(partial, hash, expected)) { File.Delete(partial); throw new Exception(name + " does not match its known checksum, so it was not used."); }
        if (File.Exists(file)) File.Delete(file);
        File.Move(partial, file);
        return file;
    }

    public static string Hash(string file, HashAlgorithm hash) { using (var s = File.OpenRead(file)) return BitConverter.ToString(hash.ComputeHash(s)).Replace("-", ""); }
    static bool Matches(string file, HashAlgorithm hash, string expected) => Hash(file, hash).Equals(expected, StringComparison.OrdinalIgnoreCase);

    public static void Extract(string zip, string target)
    {
        var root = Path.GetFullPath(target).TrimEnd('\\') + "\\";
        using (var archive = ZipFile.OpenRead(zip))
            foreach (var entry in archive.Entries)
            {
                var path = Path.GetFullPath(Path.Combine(root, entry.FullName));
                if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new Exception("Unsafe path in " + zip);
                if (entry.Name == "") { Directory.CreateDirectory(path); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                entry.ExtractToFile(path, true);
            }
    }

    // Clicking in the BepInEx console freezes the game, and it takes the keyboard away from it.
    // The pattern stops at the next section, so the log file setting below it is left alone.
    public static void TurnOffConsole(string game)
    {
        var file = Path.Combine(game, "BepInEx", "config", "BepInEx.cfg");
        if (!File.Exists(file))
        {
            // BepInEx fills in everything else the first time it runs.
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, "[Logging.Console]\r\n\r\nEnabled = false\r\n");
            return;
        }
        var text = File.ReadAllText(file);
        var changed = Regex.Replace(text, @"(\[Logging\.Console\](?:(?!\n\[)[\s\S])*?\nEnabled = )true", "${1}false");
        if (changed != text) File.WriteAllText(file, changed);
    }
}
