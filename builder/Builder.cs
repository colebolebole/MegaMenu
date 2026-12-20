// MegaMenuBuilder.exe: sets up BepInEx and the compiler if needed, builds MegaMenu for the installed game, installs it.
// Targets .NET Framework 4.8, which is part of Windows 10 and 11, so the exe needs nothing else.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

static class Builder
{
    const string BepInExUrl = "https://builds.bepinex.dev/projects/bepinex_be/794/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.794%2B54792c7.zip";
    const string BepInExSha256 = "0db23e255f957d8c8e1eb5fa4c3a02487b14b9440eb2864abf30e9ec76ca1f60";
    const string SdkUrl = "https://builds.dotnet.microsoft.com/dotnet/Sdk/8.0.428/dotnet-sdk-8.0.428-win-x64.zip";
    const string SdkSha512 = "cce1dc5cfb2c5b73ddd9d3658f6009deb85be3a58dbec44a6dfe3910bb32b044ad2fc6bb28c77aded70c73270a204d207fe790dcb82ffca6c7b42c1335b51c21";

    static string _game, _home;
    static bool _yes;

    static int Main(string[] args)
    {
        Console.Title = "MegaMenu Builder";
        var code = 0;
        try
        {
            string Value(string name) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
            if (args.Contains("--help")) { Console.WriteLine("MegaMenuBuilder [--game <folder>] [--yes] [--remove]"); return 0; }
            _yes = args.Contains("--yes");
            _home = AppDomain.CurrentDomain.BaseDirectory;
            _game = Value("--game") ?? FindGame();
            if (_game == null || !File.Exists(Path.Combine(_game, "GameAssembly.dll"))) throw new Exception("Megabonk was not found. Use --game <folder>.");
            Console.WriteLine("Game: " + _game);
            if (Process.GetProcessesByName("Megabonk").Length > 0) throw new Exception("Megabonk is running. Close it first.");

            if (args.Contains("--remove")) Remove();
            else
            {
                SetUpBepInEx();
                var sdk = SetUpSdk();
                if (!Directory.Exists(Interop) || Directory.GetFiles(Interop, "*.dll").Length == 0) GenerateInterop();
                TurnOffConsole();
                Build(sdk);
                Say("Done. Start Megabonk from Steam and press F1.", ConsoleColor.Green);
            }
        }
        catch (Exception e) { Say(e.Message, ConsoleColor.Red); code = 1; }

        if (!_yes && !Console.IsInputRedirected) { Console.WriteLine("Press any key to close."); Console.ReadKey(true); }
        return code;
    }

    static string Interop => Path.Combine(_game, "BepInEx", "interop");
    static void Say(string text, ConsoleColor color) { Console.ForegroundColor = color; Console.WriteLine(text); Console.ResetColor(); }

    static void Ask(string question)
    {
        if (_yes) return;
        Console.Write(question + " [y/N] ");
        var answer = Console.ReadLine();
        if (answer == null || !answer.Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase)) throw new Exception("Stopped. Nothing further was changed.");
    }

    static string FindGame()
    {
        var steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string
                 ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string;
        var list = steam == null ? null : Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (list == null || !File.Exists(list)) return null;
        return Regex.Matches(File.ReadAllText(list), "\"path\"\\s+\"(.+?)\"").Cast<Match>()
            .Select(m => Path.Combine(m.Groups[1].Value.Replace(@"\\", @"\"), "steamapps", "common", "Megabonk"))
            .FirstOrDefault(d => File.Exists(Path.Combine(d, "GameAssembly.dll")));
    }

    static void SetUpBepInEx()
    {
        if (File.Exists(Path.Combine(_game, "winhttp.dll")) && Directory.Exists(Path.Combine(_game, "BepInEx", "core"))) return;
        var zip = Download("bepinex.zip", BepInExUrl, "BepInEx, the mod loader (40 MB)", SHA256.Create(), BepInExSha256);
        Console.WriteLine("Installing BepInEx...");
        Extract(zip, _game);
    }

    static string SetUpSdk()
    {
        var sdk = Path.Combine(_home, ".tools", "dotnet");
        if (!File.Exists(Path.Combine(sdk, "dotnet.exe")) || FindCsc(sdk) == null)
        {
            var zip = Download("dotnet.zip", SdkUrl, "the Microsoft .NET 8 SDK, the compiler (285 MB)", SHA512.Create(), SdkSha512);
            Console.WriteLine("Unpacking the .NET SDK...");
            Extract(zip, sdk);
        }
        return sdk;
    }

    static string FindCsc(string sdk)
    {
        var dir = Path.Combine(sdk, "sdk");
        return !Directory.Exists(dir) ? null : Directory.GetDirectories(dir).Select(d => Path.Combine(d, "Roslyn", "bincore", "csc.dll")).LastOrDefault(File.Exists);
    }

    static string Download(string name, string url, string what, HashAlgorithm hash, string expected)
    {
        var folder = Path.Combine(_home, ".tools", "downloads");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, name);
        bool Good(string f) { using (var s = File.OpenRead(f)) return BitConverter.ToString(hash.ComputeHash(s)).Replace("-", "").Equals(expected, StringComparison.OrdinalIgnoreCase); }
        if (File.Exists(file) && Good(file)) return file;

        Ask("Download " + what + " from " + new Uri(url).Host + "?");
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        Console.WriteLine("Downloading " + name + "...");
        using (var web = new WebClient()) web.DownloadFile(url, file + ".partial");
        if (!Good(file + ".partial")) { File.Delete(file + ".partial"); throw new Exception(name + " does not match its known checksum, so it was not used."); }
        if (File.Exists(file)) File.Delete(file);
        File.Move(file + ".partial", file);
        return file;
    }

    static void Extract(string zip, string target)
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

    static void GenerateInterop()
    {
        Ask("Megabonk has to start once so BepInEx can prepare its files. It closes by itself. Start it now?");
        var log = Path.Combine(_game, "BepInEx", "LogOutput.log");
        if (File.Exists(log)) File.Delete(log);
        Process.Start("steam://rungameid/3405340");
        Console.WriteLine("Waiting for BepInEx. This takes a minute or two...");
        var clock = Stopwatch.StartNew();
        Process game = null;
        while (!LogSays(log, "Chainloader startup complete"))
        {
            game = game ?? Process.GetProcessesByName("Megabonk").FirstOrDefault();
            if (game != null && game.HasExited) throw new Exception(@"The game closed before BepInEx finished. See BepInEx\LogOutput.log.");
            if (clock.Elapsed.TotalMinutes > 8) throw new Exception(@"BepInEx did not finish in 8 minutes. See BepInEx\LogOutput.log.");
            Thread.Sleep(500);
        }
        game = game ?? Process.GetProcessesByName("Megabonk").FirstOrDefault();
        if (game == null) return;
        game.CloseMainWindow();
        if (!game.WaitForExit(20000)) { game.Kill(); game.WaitForExit(); }
    }

    static bool LogSays(string log, string text)
    {
        if (!File.Exists(log)) return false;
        using (var r = new StreamReader(new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))) return r.ReadToEnd().Contains(text);
    }

    // Clicking in the BepInEx console freezes the game, and it takes the keyboard away from it.
    // The pattern stops at the next section, so the log file setting below it is left alone.
    static void TurnOffConsole()
    {
        var file = Path.Combine(_game, "BepInEx", "config", "BepInEx.cfg");
        if (!File.Exists(file)) return;
        var text = File.ReadAllText(file);
        var changed = Regex.Replace(text, @"(\[Logging\.Console\](?:(?!\n\[)[\s\S])*?\nEnabled = )true", "${1}false");
        if (changed != text) File.WriteAllText(file, changed);
    }

    static void Build(string sdk)
    {
        var work = Path.Combine(_home, "bin");
        Directory.CreateDirectory(work);

        // Source files next to the exe win over the built-in copy, so edits are picked up.
        var src = Path.Combine(_home, "src");
        if (!Directory.Exists(src))
        {
            src = Path.Combine(work, "src");
            Directory.CreateDirectory(src);
            var me = Assembly.GetExecutingAssembly();
            foreach (var name in me.GetManifestResourceNames().Where(n => n.EndsWith(".cs")))
                using (var from = me.GetManifestResourceStream(name))
                using (var to = File.Create(Path.Combine(src, name))) from.CopyTo(to);
        }

        var dll = Path.Combine(work, "MegaMenu.dll");
        var lines = new List<string> { "-nologo", "-nostdlib+", "-target:library", "-optimize+", "-langversion:latest", "-nowarn:CS1701,CS1702", "-out:\"" + dll + "\"" };
        var core = new Regex(@"^(0Harmony|BepInEx\.Core|BepInEx\.Unity\.(IL2CPP|Common)|Il2CppInterop\.(Runtime|Common))\.dll$");
        var refs = Directory.GetFiles(Path.Combine(_game, "dotnet"), "*.dll").Where(IsManaged)
            .Concat(Directory.GetFiles(Path.Combine(_game, "BepInEx", "core"), "*.dll").Where(f => core.IsMatch(Path.GetFileName(f))))
            .Concat(Directory.GetFiles(Interop, "*.dll"));
        lines.AddRange(refs.Select(r => "-r:\"" + r + "\""));
        lines.AddRange(Directory.GetFiles(src, "*.cs").Select(f => "\"" + f + "\""));
        var rsp = Path.Combine(work, "builder.rsp");
        File.WriteAllLines(rsp, lines);

        Console.WriteLine("Building MegaMenu...");
        var run = new ProcessStartInfo(Path.Combine(sdk, "dotnet.exe"), "\"" + FindCsc(sdk) + "\" -noconfig \"@" + rsp + "\"") { UseShellExecute = false };
        using (var p = Process.Start(run)) { p.WaitForExit(); if (p.ExitCode != 0) throw new Exception("The build failed. The installed mod was not changed."); }

        var plugins = Path.Combine(_game, "BepInEx", "plugins", "MegaMenu");
        Directory.CreateDirectory(plugins);
        File.Copy(dll, Path.Combine(plugins, "MegaMenu.dll"), true);
        Console.WriteLine("Installed to " + plugins);
    }

    static bool IsManaged(string file) { try { AssemblyName.GetAssemblyName(file); return true; } catch (BadImageFormatException) { return false; } }

    static void Remove()
    {
        var plugins = Path.Combine(_game, "BepInEx", "plugins", "MegaMenu");
        if (!Directory.Exists(plugins)) { Console.WriteLine("MegaMenu is not installed."); return; }
        Ask("Remove MegaMenu? BepInEx and other mods stay.");
        Directory.Delete(plugins, true);
        Say("MegaMenu was removed.", ConsoleColor.Green);
    }
}
