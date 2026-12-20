// Lists the game's classes, methods and enum values, and reports what changed since the last scan.
// Usage: scanner <interop dir> <src dir> <baseline file> <new snapshot file> <report file> <label>
// Exit code: 0 = fine, 3 = something the mod hooks into is gone.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Mono.Cecil;

static class Scanner
{
    // Enums the menu lists by itself, so new values show up without new code.
    static readonly Dictionary<string, string> InMenu = new Dictionary<string, string>
    {
        ["EItem"] = "Items tab", ["EWeapon"] = "Weapons tab", ["ETome"] = "Tomes tab", ["EStat"] = "Stats tab"
    };

    static int Main(string[] a)
    {
        var (interop, src, baselineFile, snapshotFile, reportFile, label) = (a[0], a[1], a[2], a[3], a[4], a[5]);
        using var game = AssemblyDefinition.ReadAssembly(Path.Combine(interop, "Assembly-CSharp.dll"));
        var types = game.MainModule.GetTypes().Where(Wanted).ToList();

        var now = new SortedSet<string>(types.SelectMany(Describe), StringComparer.Ordinal);
        File.WriteAllLines(snapshotFile, now);

        var missing = MissingHooks(src, interop, types);
        foreach (var m in missing) Console.WriteLine("BROKEN: the mod needs " + m + ", which the game no longer has.");

        if (!File.Exists(baselineFile))
        {
            Console.WriteLine($"First scan: recorded {types.Count} game classes.");
            return missing.Count > 0 ? 3 : 0;
        }

        var before = new HashSet<string>(File.ReadLines(baselineFile), StringComparer.Ordinal);
        var added = now.Where(l => !before.Contains(l)).ToList();
        var removed = before.Where(l => !now.Contains(l)).OrderBy(l => l, StringComparer.Ordinal).ToList();
        var values = added.Where(l => l.StartsWith("value ")).Select(l => l.Substring(6)).ToList();
        string EnumOf(string v) => v.Substring(0, v.LastIndexOf('.')).Split('.', '/').Last();

        var report = new List<string> { "# Megabonk changes: " + label, "" };
        void Section(string title, IEnumerable<string> lines)
        {
            var list = lines.ToList();
            if (list.Count == 0) return;
            report.Add("## " + title); report.Add("");
            report.AddRange(list.Select(l => "- " + l)); report.Add("");
        }
        Section("Broken: the mod needs fixing", missing.Select(m => "`" + m + "` is gone"));
        Section("Added to the menu", values.Where(v => InMenu.ContainsKey(EnumOf(v)))
            .Select(v => $"{v.Substring(v.LastIndexOf('.') + 1)} ({InMenu[EnumOf(v)]})"));
        Section("Other new game content", values.Where(v => !InMenu.ContainsKey(EnumOf(v))).Select(v => "`" + v + "`"));
        Section("New classes", added.Where(l => l.StartsWith("type ")).Select(l => "`" + l.Substring(5) + "`"));
        Section("New methods and fields in existing classes", added
            .Where(l => l.StartsWith("member ") && before.Contains("type " + l.Substring(7, l.IndexOf("::", StringComparison.Ordinal) - 7)))
            .Select(l => "`" + l.Substring(7) + "`"));
        Section("Removed", removed.Select(l => "`" + l + "`"));
        if (report.Count == 2) report.Add("Nothing in the game's code changed.");
        File.WriteAllLines(reportFile, report);

        Console.WriteLine($"Scan: {values.Count} new content entries, {added.Count - values.Count} new classes or members, {removed.Count} removed.");
        foreach (var v in values) Console.WriteLine("  NEW " + v + (InMenu.TryGetValue(EnumOf(v), out var tab) ? "  -> " + tab : ""));
        return missing.Count > 0 ? 3 : 0;
    }

    // Leaves out compiler-made and bundled third-party types.
    static bool Wanted(TypeDefinition t) =>
        !Regex.IsMatch(t.FullName, @"__c|_d__\d|DisplayClass|MethodInfoStore|PrivateImplementation|<|^Rewired|^Il2CppSystem|^Microsoft|^TMPro|^MilkShake");

    static IEnumerable<string> Describe(TypeDefinition t)
    {
        yield return "type " + t.FullName;
        if (t.IsEnum)
        {
            foreach (var f in t.Fields.Where(f => f.HasConstant)) yield return $"value {t.FullName}.{f.Name}";
            yield break;
        }
        foreach (var p in t.Properties) yield return $"member {t.FullName}::{p.PropertyType.Name} {p.Name}";
        foreach (var m in t.Methods.Where(m => !m.IsSpecialName && !m.IsConstructor && !m.Name.StartsWith("get_") && !m.Name.StartsWith("set_")))
            yield return $"member {t.FullName}::{m.ReturnType.Name} {m.Name}({string.Join(", ", m.Parameters.Select(p => p.ParameterType.Name))})";
    }

    // Hooks are named by text in Plugin.cs, so the compiler cannot notice when one disappears.
    static List<string> MissingHooks(string src, string interop, List<TypeDefinition> types)
    {
        var missing = new List<string>();
        var steam = Directory.GetFiles(interop, "*steamworks*.dll").SelectMany(f => AssemblyDefinition.ReadAssembly(f).MainModule.GetTypes());
        types = types.Concat(steam).ToList();
        foreach (Match m in Regex.Matches(File.ReadAllText(Path.Combine(src, "Plugin.cs")), @"Patch\(harmony, typeof\((\w+)\), ""(\w+)"""))
            if (!types.Any(t => t.Name == m.Groups[1].Value && t.Methods.Any(x => x.Name == m.Groups[2].Value)))
                missing.Add(m.Groups[1].Value + "." + m.Groups[2].Value);
        return missing;
    }
}
