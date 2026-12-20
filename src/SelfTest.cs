#if SELFTEST
// Only in the test build. Starts a run and exercises every cheat, with saving and Steam uploads blocked.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Assets.Scripts.Game.Other;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Managers;
using Assets.Scripts.Steam;
using Assets.Scripts.Utility;
using HarmonyLib;
using Il2CppInterop.Runtime.XrefScans;
using UnityEngine;

namespace MegaMenu
{
    public class SelfTest : MonoBehaviour
    {
        public SelfTest(IntPtr ptr) : base(ptr) { }

        static bool _isolated;
        static IEnumerator _steps;
        static Func<bool> _until;
        static float _deadline;
        static bool _timedOut;

        public static bool Skip() => false;
        static int _steamResets;
        public static bool SkipSteamReset(ref bool __result) { _steamResets++; __result = true; return false; }

        static readonly string RealSaves = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow", "Ved", "Megabonk", "Saves");
        static readonly string TestSaves = Path.Combine(BepInEx.Paths.BepInExRootPath, "megamenu-test", "Saves");
        public static void Redirect(ref string __result)
        {
            if (__result == null) return;
            var path = __result.Replace('/', '\\');
            if (path.StartsWith(RealSaves, StringComparison.OrdinalIgnoreCase)) __result = TestSaves + path.Substring(RealSaves.Length);
        }
        static bool Postfix(Harmony h, Type type, string method, string postfix)
        {
            try { h.Patch(AccessTools.Method(type, method), postfix: new HarmonyMethod(AccessTools.Method(typeof(SelfTest), postfix))); return true; }
            catch (Exception e) { Plugin.Logger.LogError($"Could not patch {method}: {e.Message}"); return false; }
        }
        static string Snapshot()
        {
            var p = SaveManager.Instance.progression;
            return $"silver {p.silver}, purchases {p.purchases.Count}, achievements {p.achievements.Count}, stats {SaveManager.Instance.stats.stats.Count}";
        }

        internal static void Install(Harmony h)
        {
            var ok = LeaderboardGuard.Use();
            // All save paths point at a copy that test.ps1 makes, so real saves are never opened for writing.
            foreach (var m in new[] { "GetDataPath", "GetDataPathDefault", "GetCloudFolder", "GetLocalFolder", "GetConfigPath", "GetStatsPath", "GetProgressionPath", "GetControllersPath", "GetControllersDir" })
                ok &= Postfix(h, typeof(SaveManager), m, nameof(Redirect));
            foreach (var m in new[] { "ResetAllStats", "ClearAchievement" })
                ok &= Plugin.Patch(h, typeof(Steamworks.SteamUserStats), m, nameof(SkipSteamReset), typeof(SelfTest));
            ok &= Directory.Exists(TestSaves);
            Log("save manager loaded before isolation: " + SaveManager.loaded);
            foreach (var m in new[] { "TryUnlockAchievement", "TryUploadAchievements", "CheckAchievements" })
                ok &= Plugin.Patch(h, typeof(SteamAchievementsManager), m, nameof(Skip), typeof(SelfTest));
            foreach (var m in new[] { "TryUploadStats", "SetCachedStats", "OnStatUpdated" })
                ok &= Plugin.Patch(h, typeof(SteamStatsManager), m, nameof(Skip), typeof(SelfTest));
            _isolated = ok;
        }

        static void Log(string s) => Plugin.Logger.LogMessage("TEST " + s);
        static void Check(string name, bool ok, string detail = "") => Log((ok ? "PASS " : "FAIL ") + name + " | " + detail);
        static void Wait(Func<bool> until, float seconds = 10f)
        {
            _until = until; _deadline = Time.unscaledTime + seconds; _timedOut = false;
        }
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
        static bool IsForeground()
        {
            GetWindowThreadProcessId(GetForegroundWindow(), out var pid);
            return pid == (uint)Environment.ProcessId;
        }

        static bool _pauseLogged;
        static void NotePause(string after)
        {
            if (_pauseLogged || !MyTime.paused) return;
            _pauseLogged = true;
            var w = WindowManager.activeWindow;
            Log($"note: paused after {after}, window: {(w == null ? "none" : w.name)}, level {Cheats.Inventory.GetCharacterLevel()}");
        }
        static string Video() { var v = SaveManager.Instance.config.cfVideoSettings; return $"{v.resolution}/{v.fullscreen_mode}/{v.vsync}/{v.fps_limit}/{v.fov}/{v.camera_distance}/{v.shadow_quality}"; }
        static Func<bool> Frames(int n) { var end = Time.frameCount + n; return () => Time.frameCount >= end; }

        void Update()
        {
            if (_steps == null)
            {
                if (!_isolated) { Log("FAIL isolation, not running"); Log("DONE"); _steps = new List<int>().GetEnumerator(); return; }
                _steps = Steps();
                return;
            }
            if (_until != null)
            {
                bool met;
                try { met = _until(); } catch { met = false; }
                if (!met && Time.unscaledTime < _deadline) return;
                _timedOut = !met;
                _until = null;
            }
            try { _steps.MoveNext(); }
            catch (Exception e) { Log("FAIL exception | " + e); Log("DONE"); _steps = new List<int>().GetEnumerator(); }
        }

        static KeyCode _guiKey;
        static int _guiClicks;
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        static string _shot;
        static void Shot(string name) => _shot = name;

        // Reads the frame after the menu has drawn. Written as BMP because Unity's own savers fail through interop.
        void OnGUI()
        {
            GUI.depth = -100;
            if (Event.current.rawType == EventType.KeyDown) _guiKey = Event.current.keyCode;
            if (Event.current.rawType == EventType.MouseDown) _guiClicks++;
            if (_shot == null || Event.current.type != EventType.Repaint) return;
            var name = _shot; _shot = null;
            try
            {
                int w = Screen.width, h = Screen.height, stride = (w * 3 + 3) & ~3;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                var px = (Color32[])tex.GetPixels32();
                Destroy(tex);
                var row = new byte[stride];
                using var o = new BinaryWriter(File.Create(Path.Combine(BepInEx.Paths.BepInExRootPath, "megamenu-test-" + name + ".bmp")));
                o.Write((byte)'B'); o.Write((byte)'M'); o.Write(54 + stride * h); o.Write(0); o.Write(54);
                o.Write(40); o.Write(w); o.Write(h); o.Write((short)1); o.Write((short)24);
                o.Write(0); o.Write(stride * h); o.Write(0); o.Write(0); o.Write(0); o.Write(0);
                for (var y = 0; y < h; y++)
                {
                    for (var x = 0; x < w; x++) { var c = px[y * w + x]; row[x * 3] = c.b; row[x * 3 + 1] = c.g; row[x * 3 + 2] = c.r; }
                    o.Write(row);
                }
            }
            catch (Exception e) { Log("FAIL screenshot " + name + " | " + e.Message.Split('\n')[0]); }
        }

        static IEnumerator Steps()
        {
            Application.runInBackground = true;
            Wait(() => DataManager.Instance != null && DataManager.Instance.itemData.Count > 0 && SaveManager.loaded && MapController.IsMainMenu(), 90f);
            yield return null;
            Check("main menu reached", !_timedOut);
            Wait(Frames(120)); yield return null;

            var sm = SaveManager.Instance;
            Check("saves redirected", sm.GetProgressionPath().Replace('/', '\\').StartsWith(TestSaves, StringComparison.OrdinalIgnoreCase)
                && SaveReset.BackupsFolder.StartsWith(Path.GetDirectoryName(TestSaves), StringComparison.OrdinalIgnoreCase), sm.GetProgressionPath());
            if (!sm.GetProgressionPath().Replace('/', '\\').StartsWith(TestSaves, StringComparison.OrdinalIgnoreCase)) { Log("DONE"); yield break; }

            // Skins, checked through the game's own character screen
            // test.ps1 starts the game with one skin saved the way 1.0.0 did: without its character
            var roberto = DataManager.Instance.GetCharacterData(ECharacter.Roberto);
            Check("1.0.0 unlocks get their character", Plugin.UnlockedCharacters.Value == roberto.GetInternalName() && Skins.IsOwned(roberto), $"skins '{Plugin.UnlockedSkins.Value}', characters '{Plugin.UnlockedCharacters.Value}'");
            Skins.LockAll();
            var skins = Skins.All();
            var owned = skins.Count(k => Skins.IsOwned(k.Item2));
            var achievements = sm.progression.achievements.Count;
            UnityEngine.Object.FindObjectOfType<MainMenu>().GoToCharacterSelection();
            Wait(Frames(30)); yield return null;
            Check("skins start locked", owned < skins.Count, $"{owned} of {skins.Count} owned");
            Func<int> blockedSkins = () =>
            {
                var box = UnityEngine.Object.FindObjectsOfType<SkinContainer>().FirstOrDefault();
                if (box == null) return -1;
                var n = 0;
                foreach (var (_, skin) in skins) { box.SetSkin(skin); if (box.IsLocked() || box.NeedPurchase()) n++; }
                return n;
            };
            var lockedBefore = blockedSkins();

            // The screen as a player sees it, with a hidden character selected
            var screen = UnityEngine.Object.FindObjectOfType<CharacterMenu>();
            var buttons = new List<MyButtonCharacter>();
            foreach (var b in screen.characterButtons) buttons.Add(b);
            Func<int> hidden = () => buttons.Count(b => b.t_name.text.Contains("??"));
            Func<int> unusable = () => buttons.Count(b => !b.canUseCharacter);
            Func<int> dimmed = () => buttons.Count(b => b.unavailableOverlay.activeSelf);
            Func<string> looks = () => $"{hidden()} hidden, {dimmed()} dimmed, {unusable()} unusable of {buttons.Count}";
            var secret = buttons.Last(b => b.t_name.text.Contains("??"));
            MyButtonCharacter.A_Select.Invoke(secret); Wait(Frames(10)); yield return null;
            var info = UnityEngine.Object.FindObjectOfType<CharacterInfoUI>();
            Func<string> panel = () => $"'{info.t_name.text}', {UnityEngine.Object.FindObjectsOfType<SkinContainer>().Count(k => !k.IsLocked() && !k.NeedPurchase())} skins, confirm {screen.b_confirm.gameObject.activeInHierarchy}";
            string looksBefore = looks(), panelBefore = panel();
            int hiddenBefore = hidden(), unusableBefore = unusable(), dimmedBefore = dimmed();
            Skins.UnlockAll(); Wait(Frames(10)); yield return null;
            var skinCount = DataManager.Instance.GetSkins(secret.characterData.eCharacter).Count;
            Check("characters unlock on open screen", hiddenBefore > 0 && hidden() == 0 && unusable() == 0 && dimmedBefore > 0 && dimmed() == 0, $"{looksBefore} -> {looks()}");
            Check("selected character's skins appear", !info.t_name.text.Contains("??")
                && UnityEngine.Object.FindObjectsOfType<SkinContainer>().Count(k => !k.IsLocked() && !k.NeedPurchase()) == skinCount, $"{panelBefore} -> {panel()}, has {skinCount}");
            Shot("Characters"); Wait(Frames(10)); yield return null;
            Skins.LockAll(); Wait(Frames(10)); yield return null;
            Check("characters lock again", hidden() == hiddenBefore && unusable() == unusableBefore && dimmed() == dimmedBefore && Plugin.UnlockedCharacters.Value == "", looks());
            var pick = skins.First(k => k.Item2.character == secret.characterData.eCharacter && !Skins.IsOwned(k.Item2)).Item2;
            Skins.Toggle(pick);
            Check("one skin brings its character", Skins.IsUsable(pick) && unusable() == unusableBefore - 1, looks());
            Skins.Toggle(skins.First(k => k.Item2.character == pick.character && !Skins.IsModUnlocked(k.Item2) && Skins.IsOwned(k.Item2)).Item2);
            Check("default skin locks the character", !Skins.IsUsable(pick) && unusable() == unusableBefore, looks());

            Skins.UnlockAll();
            var lockedAfter = blockedSkins();
            Check("skins unlock in character screen", lockedBefore > 0 && lockedAfter == 0, $"blocked {lockedBefore} -> {lockedAfter}");
            Check("skin unlock leaves achievements alone", sm.progression.achievements.Count == achievements);
            Check("skin unlocks saved", Plugin.UnlockedSkins.Value.Split(',').Length == skins.Count - owned);
            // Fox is always unlocked, so his skin boxes stay on screen to be counted
            MyButtonCharacter.A_Select.Invoke(buttons.First(b => b.characterData.eCharacter == ECharacter.Fox)); Wait(Frames(10)); yield return null;
            Skins.LockAll(); Wait(Frames(10)); yield return null;
            int ownedNow = skins.Count(k => Skins.IsOwned(k.Item2)), lockedNow = blockedSkins();
            Check("skins lock again", ownedNow == owned && lockedNow == lockedBefore && Plugin.UnlockedSkins.Value == "", $"owned {ownedNow} (want {owned}), blocked {lockedNow} (want {lockedBefore}), saved '{Plugin.UnlockedSkins.Value}'");
            Skins.UnlockAll();

            // Menu over the main menu
            MenuBehaviour.SetOpen(true);
            MenuBehaviour.Tab = 6; Wait(Frames(5)); yield return null; Shot("MenuSkins"); Wait(Frames(10)); yield return null;
            MenuBehaviour.Tab = 7; Wait(Frames(5)); yield return null; Shot("MenuReset"); Wait(Frames(10)); yield return null;
            Check("game buttons ignored behind menu", MenuBehaviour.IsOpen && UnityEngine.EventSystems.EventSystem.current == null);
            MenuBehaviour.SetOpen(false); Wait(Frames(5)); yield return null;
            Check("game buttons work after closing", UnityEngine.EventSystems.EventSystem.current != null && UnityEngine.EventSystems.EventSystem.current.enabled);

            // Reset and restore, on the copied save
            sm.progression.AddSilver(1234);
            sm.SaveProgression(); sm.SaveStats(); sm.SaveConfig();
            var full = Snapshot();
            var volume = Video();
            SaveReset.ResetProgress();
            Wait(Frames(120)); yield return null;
            Wait(() => MapController.IsMainMenu() && UnityEngine.Object.FindObjectOfType<MainMenu>() != null, 20f); yield return null;
            sm = SaveManager.Instance;
            var empty = Snapshot();
            Check("reset clears progress", !_timedOut && sm.progression.silver == 0 && empty != full, $"{full} => {empty}");
            Check("reset clears mod skins", Plugin.UnlockedSkins.Value == "" && skins.Any(k => !Skins.IsOwned(k.Item2)));
            Check("reset keeps video settings", Video() == volume);
            Check("reset leaves Steam achievements alone", _steamResets == 0, _steamResets + " Steam reset calls");
            Check("backup made", SaveReset.LatestBackup() != null, SaveReset.LatestBackup());
            SaveReset.Reload();
            Check("reset and settings are on disk", Snapshot() == empty && Video() == volume, Snapshot());
            SaveReset.RestoreLatest();
            Wait(Frames(120)); yield return null;
            Wait(() => MapController.IsMainMenu() && UnityEngine.Object.FindObjectOfType<MainMenu>() != null, 20f); yield return null;
            sm = SaveManager.Instance;
            Check("restore brings progress back", Snapshot() == full, Snapshot());

            // Wear a mod-unlocked skin in the run that follows
            Skins.UnlockAll();
            var wearer = Skins.Characters().Last(c => Skins.IsModUnlocked(c)).eCharacter; // one that was locked
            sm.config.preferences.selectedCharacter = wearer;
            CharacterMenu.selectedCharacter = wearer;
            var choices = DataManager.Instance.GetSkins(wearer);
            var wornIndex = choices.Count - 1;
            for (var i = 0; i < choices.Count; i++) if (Skins.IsModUnlocked(DataManager.Instance.GetSkin(wearer, i))) { wornIndex = i; break; }
            sm.config.preferences.characterSkins[wearer] = wornIndex;
            var wornSkin = DataManager.Instance.GetSkin(wearer, wornIndex);

            var map = DataManager.Instance.maps[0];
            MapController.StartNewMap(new RunConfig { mapData = map, stageData = map.stages[0], mapTierIndex = 0 });
            Wait(() => Cheats.Inventory != null && GameManager.Instance != null && GameManager.Instance.IsPlaying() && !MyTime.paused, 90f);
            yield return null;
            Check("run started", !_timedOut);
            if (_timedOut) { Log("DONE"); yield break; }
            var inv = Cheats.Inventory;
            var shown = Assets.Scripts.Actors.Player.MyPlayer.Instance.playerRenderer.skinData;
            Check("unlocked character played", Assets.Scripts.Actors.Player.MyPlayer.Instance.character == wearer, Assets.Scripts.Actors.Player.MyPlayer.Instance.character.ToString());
            Check("unlocked skin worn in run", shown != null && shown.Pointer == wornSkin.Pointer, $"{wearer}: wanted {wornSkin.GetInternalName()}, got {(shown == null ? "none" : shown.GetInternalName())}");
            var refused = false;
            try { SaveReset.ResetProgress(); } catch (InvalidOperationException) { refused = true; }
            Check("reset refused during a run", refused);
            Wait(() => Cheats.Enemies().Count >= 3, 40f); yield return null;
            Check("enemies spawned", !_timedOut, Cheats.Enemies().Count.ToString());

            // God mode, with a control hit first
            Cheats.Heal();
            var hp = inv.playerHealth.hp;
            Hurt(inv); Wait(Frames(3)); yield return null;
            Check("control: damage works", inv.playerHealth.hp < hp, $"{hp} -> {inv.playerHealth.hp}");
            Cheats.Heal(); Wait(Frames(3)); yield return null;
            Check("heal", inv.playerHealth.hp >= hp, $"{inv.playerHealth.hp}/{inv.playerHealth.maxHp}");
            Cheats.SetGod(true);
            hp = inv.playerHealth.hp;
            Wait(Frames(90)); yield return null; // past any damage cooldown
            Hurt(inv); Wait(Frames(3)); yield return null;
            Check("god mode", inv.playerHealth.hp >= hp, $"{hp} -> {inv.playerHealth.hp}");

            // Stats
            foreach (var s in Cheats.Stats)
            {
                var before = inv.playerStats.GetStat(s.Stat);
                Cheats.StepStat(s, 2); Wait(Frames(10)); yield return null;
                var after = inv.playerStats.GetStat(s.Stat);
                var value = s.Display;
                Cheats.StepStat(s, -2); Wait(Frames(10)); yield return null;
                var reset = inv.playerStats.GetStat(s.Stat);
                Check("stat " + s.Label, after > before && Math.Abs(reset - before) < 0.01f, $"{before} -> {after} ({value}) -> {reset}");
            }

            Check("new stats get rows", Cheats.Stats.Length == 15, string.Join(", ", Cheats.Stats.Skip(13).Select(k => k.Label + " " + k.Type)));

            // Economy
            var gold = inv.gold;
            Cheats.AddGold(1000); Wait(Frames(10)); yield return null;
            Check("gold", inv.gold >= gold + 1000, $"{gold} -> {inv.gold}");
            var rerolls = inv.refreshes;
            Cheats.AddRerolls(10);
            Check("rerolls", inv.refreshes == rerolls + 10 && inv.skips >= 10 && inv.banishes >= 10, $"{rerolls} -> {inv.refreshes}");

            // Game speed and freeze
            Cheats.SetSpeed(3f); Wait(Frames(30)); yield return null;
            Check("game speed", Time.timeScale == 3f, Time.timeScale.ToString());
            Cheats.SetSpeed(1f); Wait(Frames(5)); yield return null;
            Check("game speed reset", Time.timeScale == 1f, Time.timeScale.ToString());

            float control = 0, frozen = 0, thawed = 0;
            for (var phase = 0; phase < 3; phase++)
            {
                if (phase == 1) Cheats.SetFreeze(true);
                if (phase == 2) Cheats.SetFreeze(false);
                Wait(Frames(40)); yield return null;
                var start = Cheats.Enemies().Where(e => !e.IsDeadOrDyingNextFrame()).ToDictionary(e => e.id, e => e.transform.position);
                Wait(Frames(40)); yield return null;
                var moved = 0f;
                foreach (var e in Cheats.Enemies())
                    if (start.TryGetValue(e.id, out var p)) moved += Vector3.Distance(p, e.transform.position);
                if (phase == 0) control = moved; else if (phase == 1) frozen = moved; else thawed = moved;
            }
            Check("freeze enemies", control > 1f && frozen < control * 0.1f && thawed > control * 0.1f, $"moving {control:0.0}, frozen {frozen:0.0}, unfrozen {thawed:0.0}");

            // Repeated, and matched by id because the game reuses enemy objects
            int killed = 0, survived = 0;
            for (var round = 0; round < 8; round++)
            {
                Wait(() => Cheats.Enemies().Count(e => !e.IsDeadOrDyingNextFrame()) >= 3, 20f); yield return null;
                var alive = Cheats.Enemies().Where(e => !e.IsDeadOrDyingNextFrame()).Select(e => (e, e.id)).ToList();
                var pausedBefore = MyTime.paused;
                if (round % 2 == 1) // the way a player does it: menu open, game paused
                {
                    MenuBehaviour.SetOpen(true); Wait(Frames(3)); yield return null;
                    Cheats.KillAll(); Wait(Frames(3)); yield return null;
                    MenuBehaviour.SetOpen(false);
                }
                else Cheats.KillAll();
                Wait(() => alive.All(a => a.e == null || a.e.id != a.id || a.e.IsDeadOrDyingNextFrame()), 8f); yield return null;
                foreach (var (e, id) in alive)
                {
                    if (e == null || e.id != id || e.IsDeadOrDyingNextFrame()) { killed++; continue; }
                    survived++;
                    Log($"note: round {round} survivor {e.enemyData.enemyName} id {id} hp {e.hp}/{e.maxHp} state {e.state} canDamage {e.CanTakeDamage()} invulnerable {e.isInvulnerable} teleporting {e.IsTeleporting()} dyingFlag {e.isDyingNextFrame} paused {pausedBefore}->{MyTime.paused}");
                }
            }
            Check("kill all", killed >= 20 && survived == 0, $"{killed} killed, {survived} survived in 8 rounds");
            // Menu on screen, every tab
            if (MyTime.paused) Log("note: game already paused before menu test");
            else
            {
                MenuBehaviour.SetOpen(true); Wait(Frames(5)); yield return null;
                Check("menu pauses game", MyTime.paused && Cursor.visible && Cursor.lockState == CursorLockMode.None);
                for (var i = 0; i < MenuBehaviour.Tabs.Length; i++)
                {
                    MenuBehaviour.Tab = i; Wait(Frames(5)); yield return null;
                    Shot(MenuBehaviour.Tabs[i]); Wait(Frames(10)); yield return null;
                }
                Check("menu still open (no draw error)", MenuBehaviour.IsOpen);
                MenuBehaviour.SetOpen(false); Wait(Frames(5)); yield return null;
                Check("menu close resumes game", !MyTime.paused);
            }

            // Real key press and mouse click, sent only while the game really is the foreground window
            Wait(IsForeground, 5f); yield return null;
            if (!IsForeground()) Log("note: game is not the foreground window, real input not tested");
            else
            {
                keybd_event(0x70, 0x3B, 0, UIntPtr.Zero); Wait(Frames(5)); yield return null;
                Wait(() => false, 0.2f); yield return null;
                string rewired;
                try { rewired = Rewired.ReInput.controllers.Keyboard.GetKey(KeyCode.F1).ToString(); } catch (Exception e) { rewired = e.Message.Split('\n')[0]; }
                var held = $"{Input.GetKey(KeyCode.F1)}, by Rewired: {rewired}, by Windows: {(GetAsyncKeyState(0x70) & 0x8000) != 0}, IMGUI key: {_guiKey}";
                keybd_event(0x70, 0x3B, 2, UIntPtr.Zero);
                Wait(() => MenuBehaviour.IsOpen, 3f); yield return null;
                Check("F1 opens menu", MenuBehaviour.IsOpen, "key seen by Unity: " + held);
                MenuBehaviour.Tab = 0;
                var god = Cheats.GodMode;
                var k = Screen.height / 1080f * 1.2f;
                // test.ps1 clicks from outside: a click sent from the game's own thread can deadlock its window
                int aimX = (int)(166 * k), aimY = (int)(153 * k);
                Log($"CLICK {aimX} {aimY}");
                Wait(() => Cheats.GodMode != god, 10f); yield return null;
                Check("mouse click toggles god mode", Cheats.GodMode != god, $"mouse at {Input.mousePosition.x},{Screen.height - Input.mousePosition.y}, aimed {aimX},{aimY}, IMGUI clicks {_guiClicks}");
                MenuBehaviour.SetOpen(false); Wait(Frames(5)); yield return null;
            }

            // Restart the run with no cheats, then god mode, then a multiplier
            var damage = Cheats.Stats[0];
            foreach (var mode in new[] { "no cheats", "god mode", "multiplier", "both" })
            {
                Cheats.SetGod(mode == "god mode" || mode == "both");
                if (mode == "multiplier") Cheats.StepStat(damage, 2);
                var oldRun = inv.Pointer;
                Log("restarting with " + mode);
                MapController.RestartRun();
                Log("restart call returned");
                Wait(() => Cheats.Inventory != null && Cheats.Inventory.Pointer != oldRun && GameManager.Instance != null && GameManager.Instance.IsPlaying() && !MyTime.paused, 60f);
                yield return null;
                Check("run restarted with " + mode, !_timedOut);
                if (_timedOut) { Log("DONE"); yield break; }
                inv = Cheats.Inventory;
                Wait(Frames(60)); yield return null;
            }
            Check("multiplier kept after restart", inv.playerStats.GetStat(damage.Stat) >= 2f, inv.playerStats.GetStat(damage.Stat).ToString());
            Cheats.ResetStats();
            Cheats.SetGod(true);

            // Items, weapons, tomes: give every one
            int bad = 0;
            foreach (var (name, item) in MenuBehaviour.Items())
            {
                var n = inv.itemInventory.GetAmount(item);
                string err = null;
                try { Cheats.GiveItem(item, 1); } catch (Exception e) { err = e.Message.Split('\n')[0]; }
                Wait(Frames(2)); yield return null;
                var now = inv.itemInventory.GetAmount(item);
                NotePause("item " + item);
                if (err != null || now <= n) { bad++; Log($"FAIL item {item} ({name}) | {n} -> {now} {err}"); }
            }
            Check("all items", bad == 0, $"{MenuBehaviour.Items().Count} tried, {bad} failed");
            bad = 0;
            foreach (var (name, w) in MenuBehaviour.Weapons())
            {
                var n = inv.weaponInventory.GetWeaponLevel(w.eWeapon);
                string err = null;
                try { Cheats.GiveWeapon(w, 2); } catch (Exception e) { err = e.Message.Split('\n')[0]; }
                Wait(Frames(2)); yield return null;
                var now = inv.weaponInventory.GetWeaponLevel(w.eWeapon);
                NotePause("weapon " + w.eWeapon);
                if (err != null || now != n + 2) { bad++; Log($"FAIL weapon {w.eWeapon} ({name}) | {n} -> {now} {err}"); }
            }
            Check("all weapons", bad == 0, $"{MenuBehaviour.Weapons().Count} tried, {bad} failed");
            bad = 0;
            foreach (var (name, t) in MenuBehaviour.Tomes())
            {
                var n = inv.tomeInventory.GetTomeLevel(t.eTome);
                string err = null;
                try { Cheats.GiveTome(t, 2); } catch (Exception e) { err = e.Message.Split('\n')[0]; }
                Wait(Frames(2)); yield return null;
                var now = inv.tomeInventory.GetTomeLevel(t.eTome);
                NotePause("tome " + t.eTome);
                if (err != null || now != n + 2) { bad++; Log($"FAIL tome {t.eTome} ({name}) | {n} -> {now} {err}"); }
            }
            Check("all tomes", bad == 0, $"{MenuBehaviour.Tomes().Count} tried, {bad} failed");

            // Leaderboard block at every level, lowest first. The board is made up, so a leak could not reach a real one.
            var blocked = LeaderboardGuard.Blocked;
            Steamworks.SteamUserStats.UploadLeaderboardScore(default, default, 1, null, 0);
            Check("blocked: Steam upload call", LeaderboardGuard.Blocked == ++blocked);
            SteamLeaderboardsManagerNew.UploadLeaderboardScore("megamenu-test", 1, null, false);
            Check("blocked: game upload", LeaderboardGuard.Blocked == ++blocked);
            SteamLeaderboardsManagerNew.QueueLeaderboardUpload("megamenu-test", 1, null, false);
            Check("blocked: upload queue", LeaderboardGuard.Blocked == ++blocked && SteamLeaderboardsManagerNew.uploadQueue.Count == 0);
            Leaderboards.UploadScore(1);
            Check("blocked: score submit", LeaderboardGuard.Blocked == ++blocked);
            foreach (var (type, name) in new[] { (typeof(Steamworks.SteamUserStats), "UploadLeaderboardScore"), (typeof(SteamLeaderboardsManagerNew), "UploadLeaderboardScore"),
                (typeof(SteamLeaderboardsManagerNew), "QueueLeaderboardUpload"), (typeof(Leaderboards), "UploadScore") })
            {
                string callers;
                try
                {
                    callers = string.Join(", ", Il2CppInterop.Common.XrefScans.XrefScanner.UsedBy(AccessTools.Method(type, name))
                        .Select(c => c.TryResolve()).Where(m => m != null).Select(m => m.DeclaringType?.Name + "." + m.Name).Distinct());
                }
                catch (Exception e) { callers = "unknown: " + e.Message.Split('\n')[0]; }
                Log($"note: {type.Name}.{name} is called by: {callers}");
            }

            // Last, because a level-up opens the game's own window
            var level = inv.GetCharacterLevel();
            Cheats.AddLevel(); Wait(Frames(60)); yield return null;
            Check("level", inv.GetCharacterLevel() > level, $"{level} -> {inv.GetCharacterLevel()}");
            var xp = inv.playerXp.xp;
            Cheats.AddXp(1000); Wait(() => inv.playerXp.xp > xp, 5f); yield return null;
            Check("xp", inv.playerXp.xp > xp, $"{xp} -> {inv.playerXp.xp}");

            // A real death, all the way to the game over screen
            Cheats.TurnOffAll();
            WindowManager.CloseAll(); if (MyTime.paused) MyTime.Unpause();
            blocked = LeaderboardGuard.Blocked;
            inv.playerHealth.KillPlayer(); inv.playerHealth.PlayerDied();
            Wait(() => GameManager.Instance.isGameOver, 15f); yield return null;
            Check("real game over reached", !_timedOut);
            Wait(() => LeaderboardGuard.Blocked > blocked, 6f); yield return null;
            Wait(Frames(30)); yield return null;
            Check("nothing queued for upload after game over", SteamLeaderboardsManagerNew.uploadQueue.Count == 0 && !SteamLeaderboardsManagerNew.isLeaderboardUploadInProgress,
                $"{LeaderboardGuard.Blocked - blocked} upload attempts blocked");            Log("DONE");
        }

        static void Hurt(PlayerInventory inv) =>
            inv.playerHealth.DamagePlayerExternal(5f, 0f, Vector3.up, true, "MegaMenuTest",
                Assets.Scripts.Actors.DcFlags.BypassAll, default, null);
    }
}
#endif
