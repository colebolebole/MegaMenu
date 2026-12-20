// MegaMenuBuilder.exe: sets up BepInEx and the compiler if needed, builds MegaMenu for the installed game, installs it.
// Targets .NET Framework 4.8, which is part of Windows 10 and 11, so the exe needs nothing else.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

[assembly: AssemblyTitle("MegaMenu Builder")]

static class Builder
{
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
            _game = Value("--game") ?? Common.FindGame();
            if (!Common.IsGame(_game)) throw new Exception("Megabonk was not found. You need your own copy of the game. If it is installed, use --game <folder>.");
            Console.WriteLine("Game: " + _game);
            if (Common.GameRunning) throw new Exception("Megabonk is running. Close it first.");

            if (args.Contains("--remove")) Remove();
            else
            {
                SetUpBepInEx();
                var sdk = SetUpSdk();
                if (!Directory.Exists(Interop) || Directory.GetFiles(Interop, "*.dll").Length == 0) GenerateInterop();
                Common.TurnOffConsole(_game);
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

    static string Downloads => Path.Combine(_home, ".tools", "downloads");
    static void Progress(int percent) { if (!Console.IsOutputRedirected) Console.Write("\rDownloading... " + percent + "%" + (percent == 100 ? "\n" : "")); }

    static void SetUpBepInEx()
    {
        if (Common.HasBepInEx(_game)) return;
        var zip = Common.BepInExZip(Downloads, () => Ask("Download BepInEx, the mod loader (40 MB), from builds.bepinex.dev?"), Progress);
        Console.WriteLine("Installing BepInEx...");
        Common.Extract(zip, _game);
    }
    static string SetUpSdk()
    {
        var sdk = Path.Combine(_home, ".tools", "dotnet");
        if (!File.Exists(Path.Combine(sdk, "dotnet.exe")) || FindCsc(sdk) == null)
        {
            var zip = Common.Download(Downloads, "dotnet.zip", SdkUrl, SHA512.Create(), SdkSha512,
                () => Ask("Download the Microsoft .NET 8 SDK, the compiler (285 MB), from builds.dotnet.microsoft.com?"), Progress);
            Console.WriteLine("Unpacking the .NET SDK...");
            Common.Extract(zip, sdk);
        }
        return sdk;
    }

    static string FindCsc(string sdk)
    {
        var dir = Path.Combine(sdk, "sdk");
        return !Directory.Exists(dir) ? null : Directory.GetDirectories(dir).Select(d => Path.Combine(d, "Roslyn", "bincore", "csc.dll")).LastOrDefault(File.Exists);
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

        var plugins = Common.PluginFolder(_game);
        Directory.CreateDirectory(plugins);
        File.Copy(dll, Path.Combine(plugins, "MegaMenu.dll"), true);
        Console.WriteLine("Installed to " + plugins);
    }

    static bool IsManaged(string file) { try { AssemblyName.GetAssemblyName(file); return true; } catch (BadImageFormatException) { return false; } }

    static void Remove()
    {
        var plugins = Common.PluginFolder(_game);
        if (!Directory.Exists(plugins)) { Console.WriteLine("MegaMenu is not installed."); return; }
        Ask("Remove MegaMenu? BepInEx and other mods stay.");
        Directory.Delete(plugins, true);
        Say("MegaMenu was removed.", ConsoleColor.Green);
    }
}
