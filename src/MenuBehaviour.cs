using System;
using System.Collections.Generic;
using Assets.Scripts._Data.Tomes;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Utility;
using UnityEngine;
using UnityEngine.EventSystems;

namespace MegaMenu
{
    public class MenuBehaviour : MonoBehaviour
    {
        public MenuBehaviour(IntPtr ptr) : base(ptr) { }

        internal static bool IsOpen { get; private set; }
        internal static int Tab;
        internal static readonly string[] Tabs = { "Player", "Stats", "Items", "Weapons", "Tomes", "World", "Skins", "Reset" };

        const float W = 720f, H = 600f, Pad = 16f, Row = 34f;
        const int Columns = 3, RowsPerPage = 10;
        static readonly int[] Amounts = { 1, 5, 10 };

        static bool _pausedByMenu, _confirmReset, _confirmRestore;
        static string _notice;
        static EventSystem _gameUi;
        static int _page, _amount = 1;
        static string _error;
        static List<(string, EItem)> _items;
        static List<(string, WeaponData)> _weapons;
        static List<(string, TomeData)> _tomes;
        static GUIStyle _title, _label, _button, _active;
        static Texture2D _background;

        void Update()
        {
            try
            {
                if (Input.GetKeyDown(Plugin.MenuKey.Value)) SetOpen(!IsOpen);
                Skins.Tick();
                Cheats.Tick();
            }
            catch (Exception e) { Report(e); }
        }

        void LateUpdate()
        {
            if (!IsOpen) return;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        internal static void SetOpen(bool open)
        {
            if (open == IsOpen) return;
            IsOpen = open;
            _error = _notice = null;
            _confirmReset = _confirmRestore = false;
            if (open)
            {
                // Otherwise clicks would also press the game's own buttons behind the menu.
                _gameUi = EventSystem.current;
                if (_gameUi != null) _gameUi.enabled = false;
                if (Plugin.PauseWhileOpen.Value && Cheats.Inventory != null && !MyTime.paused)
                {
                    MyTime.Pause();
                    _pausedByMenu = true;
                }
                return;
            }
            if (_gameUi != null) _gameUi.enabled = true;
            _gameUi = null;
            // If a game window opened meanwhile (level-up, chest), that window unpauses itself.
            if (_pausedByMenu && !WindowManager.HasOpenWindow()) MyTime.Unpause();
            _pausedByMenu = false;
            WindowManager.RefreshCursor();
        }

        static void Report(Exception e)
        {
            _error = e.Message.Split('\n')[0];
            Plugin.Logger.LogError(e);
        }

        static void Run(Action action)
        {
            try { _error = null; action(); }
            catch (Exception e) { Report(e); }
        }

        void OnGUI()
        {
            if (!IsOpen) return;
            try { Draw(); }
            catch (Exception e) { Report(e); SetOpen(false); }
        }

        static void InitStyles()
        {
            if (_background != null) return;
            _background = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            _background.SetPixel(0, 0, new Color(0.07f, 0.08f, 0.11f, 0.96f));
            _background.Apply();
            _label = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleLeft };
            _title = new GUIStyle(_label) { fontSize = 24, fontStyle = FontStyle.Bold };
            _button = new GUIStyle(GUI.skin.button) { fontSize = 15 };
            _active = new GUIStyle(_button) { fontStyle = FontStyle.Bold };
            _active.normal.textColor = _active.hover.textColor = new Color(0.45f, 1f, 0.55f);
        }

        static bool Button(float x, float y, float w, string text, bool active = false) =>
            GUI.Button(new Rect(x, y, w, Row - 4f), text, active ? _active : _button);

        static void Label(float x, float y, float w, string text) =>
            GUI.Label(new Rect(x, y, w, Row - 4f), text, _label);

        static void Draw()
        {
            InitStyles();
            var scale = Screen.height / 1080f * 1.2f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

            float x = 40f, y = 40f;
            GUI.DrawTexture(new Rect(x, y, W, H), _background);
            x += Pad; y += 10f;
            GUI.Label(new Rect(x, y, 300f, 34f), "MegaMenu", _title);
            if (Button(x + W - 2 * Pad - 90f, y, 90f, "Close")) { SetOpen(false); return; }
            y += 44f;

            var tabWidth = (W - 2 * Pad) / Tabs.Length;
            for (var i = 0; i < Tabs.Length; i++)
                if (Button(x + i * tabWidth, y, tabWidth - 4f, Tabs[i], Tab == i)) { Tab = i; _page = 0; _notice = null; _confirmReset = _confirmRestore = false; }
            y += 44f;

            if (!LeaderboardGuard.Ready && Tab < 6)
                Label(x, y, W, "Cheats are locked: the leaderboard block failed to load. See BepInEx log.");
            else switch (Tab)
            {
                case 0: DrawPlayer(x, y); break;
                case 1: DrawStats(x, y); break;
                case 2: DrawGrid(x, y, Items(), (item, n) => Cheats.GiveItem(item, n), "Amount"); break;
                case 3: DrawGrid(x, y, Weapons(), (w, n) => Cheats.GiveWeapon(w, n), "Levels"); break;
                case 4: DrawGrid(x, y, Tomes(), (t, n) => Cheats.GiveTome(t, n), "Levels"); break;
                case 5: DrawWorld(x, y); break;
                case 6: DrawSkins(x, y); break;
                case 7: DrawReset(x, y); break;
            }

            Label(x, 40f + H - 40f, W - 2 * Pad,
                _error != null ? "Error: " + _error
                : _notice != null ? _notice
                : LeaderboardGuard.Cheated ? "Leaderboard uploads are off until you restart the game."
                : "Using any cheat turns off leaderboard uploads until you restart the game.");
        }

        static void DrawPlayer(float x, float y)
        {
            if (Button(x, y, 220f, "God mode: " + (Cheats.GodMode ? "ON" : "off"), Cheats.GodMode))
                Run(() => Cheats.SetGod(!Cheats.GodMode));
            y += Row + 10f;
            if (Cheats.Inventory == null) { Label(x, y, 600f, "Start a run to use the options here."); return; }

            if (Button(x, y, 220f, "Heal to full")) Run(Cheats.Heal);
            y += Row + 10f;
            Label(x, y, 90f, "Gold");
            foreach (var n in new[] { 100, 1000, 10000 })
                if (Button(x + 100f + (n == 100 ? 0 : n == 1000 ? 130f : 260f), y, 120f, "+" + n)) Run(() => Cheats.AddGold(n));
            y += Row;
            Label(x, y, 90f, "XP");
            foreach (var n in new[] { 100, 1000, 10000 })
                if (Button(x + 100f + (n == 100 ? 0 : n == 1000 ? 130f : 260f), y, 120f, "+" + n)) Run(() => Cheats.AddXp(n));
            y += Row;
            Label(x, y, 90f, "Level");
            if (Button(x + 100f, y, 120f, "+1")) Run(Cheats.AddLevel);
            y += Row + 10f;
            if (Button(x, y, 350f, "+10 refreshes, skips and banishes")) Run(() => Cheats.AddRerolls(10));
        }

        static void DrawStats(float x, float y)
        {
            const int perPage = 13;
            var pages = (Cheats.Stats.Length + perPage - 1) / perPage;
            if (pages > 1)
            {
                if (Button(x + 450f, y, 50f, "<")) _page = (_page + pages - 1) % pages;
                Label(x + 515f, y, 100f, $"Page {_page + 1}/{pages}");
                if (Button(x + 620f, y, 50f, ">")) _page = (_page + 1) % pages;
            }
            if (Button(x + 450f, y + 12 * (Row - 3f), 180f, "Reset all")) Run(Cheats.ResetStats);

            for (var i = _page * perPage; i < Cheats.Stats.Length && i < (_page + 1) * perPage; i++)
            {
                var s = Cheats.Stats[i];
                Label(x, y, 200f, s.Label);
                if (Button(x + 210f, y, 44f, "-")) Run(() => Cheats.StepStat(s, -1));
                if (Button(x + 260f, y, 100f, s.Display, s.Active)) Run(() => Cheats.StepStat(s, 1));
                if (Button(x + 366f, y, 44f, "+")) Run(() => Cheats.StepStat(s, 1));
                y += Row - 3f;
            }
        }

        static void DrawGrid<T>(float x, float y, List<(string, T)> entries, Action<T, int> give, string amountLabel)
        {
            if (Cheats.Inventory == null) { Label(x, y, 600f, "Start a run to use the options here."); return; }

            Label(x, y, 80f, amountLabel);
            for (var i = 0; i < Amounts.Length; i++)
                if (Button(x + 85f + i * 60f, y, 54f, Amounts[i].ToString(), _amount == Amounts[i])) _amount = Amounts[i];

            const int perPage = Columns * RowsPerPage;
            var pages = Math.Max(1, (entries.Count + perPage - 1) / perPage);
            if (pages > 1)
            {
                if (Button(x + 450f, y, 50f, "<")) _page = (_page + pages - 1) % pages;
                Label(x + 515f, y, 100f, $"Page {_page + 1}/{pages}");
                if (Button(x + 620f, y, 50f, ">")) _page = (_page + 1) % pages;
            }
            y += Row + 8f;

            var width = (W - 2 * Pad) / Columns;
            for (var i = 0; i < perPage && _page * perPage + i < entries.Count; i++)
            {
                var (name, value) = entries[_page * perPage + i];
                if (Button(x + i % Columns * width, y + i / Columns * Row, width - 6f, name))
                    Run(() => give(value, _amount));
            }
        }

        static void DrawWorld(float x, float y)
        {
            Label(x, y, 120f, "Game speed");
            for (var i = 0; i < Cheats.Speeds.Length; i++)
            {
                var speed = Cheats.Speeds[i];
                if (Button(x + 125f + i * 78f, y, 72f, "x" + speed, Cheats.GameSpeed == speed)) Run(() => Cheats.SetSpeed(speed));
            }
            y += Row + 10f;
            if (Button(x, y, 220f, "Freeze enemies: " + (Cheats.FreezeEnemies ? "ON" : "off"), Cheats.FreezeEnemies))
                Run(() => Cheats.SetFreeze(!Cheats.FreezeEnemies));
            y += Row + 10f;
            if (Button(x, y, 220f, "Kill all enemies")) Run(() => { Cheats.KillAll(); if (MyTime.paused) _notice = "Enemies die when you close the menu."; });
        }

        static void DrawSkins(float x, float y)
        {
            if (!Skins.Ready) { Label(x, y, 650f, "Skins are unavailable: the unlock failed to load. See BepInEx log."); return; }
            if (DataManager.Instance == null || SaveManager.Instance == null || !SaveManager.loaded) { Label(x, y, 600f, "Still loading."); return; }

            const string reopen = "Done. Reopen the character screen to see the change.";
            if (Button(x, y, 150f, "Unlock all")) Run(() => { Skins.UnlockAll(); _notice = reopen; });
            if (Button(x + 160f, y, 250f, "Lock again (mod unlocks)")) Run(() => { Skins.LockAll(); _notice = reopen; });

            var skins = Skins.All();
            const int perPage = Columns * RowsPerPage;
            var pages = Math.Max(1, (skins.Count + perPage - 1) / perPage);
            if (pages > 1)
            {
                if (Button(x + 450f, y, 50f, "<")) _page = (_page + pages - 1) % pages;
                Label(x + 515f, y, 100f, $"Page {_page + 1}/{pages}");
                if (Button(x + 620f, y, 50f, ">")) _page = (_page + 1) % pages;
            }
            y += Row + 8f;

            var width = (W - 2 * Pad) / Columns;
            for (var i = 0; i < perPage && _page * perPage + i < skins.Count; i++)
            {
                var (name, skin) = skins[_page * perPage + i];
                if (Button(x + i % Columns * width, y + i / Columns * Row, width - 6f, name, Skins.IsOwned(skin)))
                    Run(() => { Skins.Toggle(skin); _notice = reopen; });
            }
        }

        static void DrawReset(float x, float y)
        {
            if (!SaveReset.InMainMenu) { Label(x, y, 600f, "Go to the main menu to use the options here."); return; }

            Label(x, y, 680f, "Erases silver, unlocks, quests, shop upgrades and stats, and starts over.");
            y += Row - 8f;
            Label(x, y, 680f, "Your save is backed up first. Steam achievements you already have stay.");
            y += Row + 6f;
            if (!_confirmReset)
            {
                if (Button(x, y, 250f, "Reset all progress")) { _confirmReset = true; _confirmRestore = false; }
            }
            else
            {
                if (Button(x + 260f, y, 120f, "Cancel")) _confirmReset = false;
                if (Button(x, y, 250f, "Yes, erase my progress", true))
                    Run(() => { _confirmReset = false; SaveReset.ResetProgress(); _notice = "Progress reset. You are starting from scratch."; });
            }
            y += 2 * Row;

            var latest = SaveReset.LatestBackup();
            if (latest == null) { Label(x, y, 600f, "No backup yet."); return; }
            Label(x, y, 680f, "Latest backup: " + System.IO.Path.GetFileName(latest));
            y += Row;
            if (!_confirmRestore)
            {
                if (Button(x, y, 250f, "Restore latest backup")) { _confirmRestore = true; _confirmReset = false; }
            }
            else
            {
                if (Button(x + 260f, y, 120f, "Cancel")) _confirmRestore = false;
                if (Button(x, y, 250f, "Yes, replace current save", true))
                    Run(() => { _confirmRestore = false; SaveReset.RestoreLatest(); _notice = "Backup restored."; });
            }
        }

        static string NameOf(string localized, object fallback) =>
            string.IsNullOrWhiteSpace(localized) ? fallback.ToString() : localized;

        internal static List<(string, EItem)> Items()
        {
            if (_items != null) return _items;
            var list = new List<(string, EItem)>();
            foreach (var pair in DataManager.Instance.itemData)
                if (pair.Value != null) list.Add((NameOf(pair.Value.GetName(), pair.Key), pair.Key));
            list.Sort((a, b) => string.Compare(a.Item1, b.Item1, StringComparison.OrdinalIgnoreCase));
            return _items = list;
        }

        internal static List<(string, WeaponData)> Weapons()
        {
            if (_weapons != null) return _weapons;
            var list = new List<(string, WeaponData)>();
            foreach (var pair in DataManager.Instance.weapons)
                if (pair.Value != null && pair.Key != EWeapon.Test) list.Add((NameOf(pair.Value.GetName(), pair.Key), pair.Value));
            list.Sort((a, b) => string.Compare(a.Item1, b.Item1, StringComparison.OrdinalIgnoreCase));
            return _weapons = list;
        }

        internal static List<(string, TomeData)> Tomes()
        {
            if (_tomes != null) return _tomes;
            var list = new List<(string, TomeData)>();
            foreach (var pair in DataManager.Instance.tomeData)
                if (pair.Value != null) list.Add((NameOf(pair.Value.GetName(), pair.Key), pair.Value));
            list.Sort((a, b) => string.Compare(a.Item1, b.Item1, StringComparison.OrdinalIgnoreCase));
            return _tomes = list;
        }
    }
}
