using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Saves___Serialization.Progression.Achievements;
using Assets.Scripts.Saves___Serialization.Progression.Unlocks;

namespace MegaMenu
{
    /// Skins are unlocked by the mod's own list, not by changing the save: marking their
    /// achievements as done would also hand out the matching Steam achievements.
    internal static class Skins
    {
        static readonly HashSet<string> Names = new HashSet<string>();
        static readonly HashSet<IntPtr> Pointers = new HashSet<IntPtr>();
        static List<(string, SkinData)> _all;

        internal static bool Ready;

        internal static void Load(string saved)
        {
            foreach (var name in saved.Split(',', StringSplitOptions.RemoveEmptyEntries)) Names.Add(name);
        }

        internal static List<(string, SkinData)> All()
        {
            if (_all != null) return _all;
            var list = new List<(string, SkinData)>();
            foreach (var skin in DataManager.Instance.unsortedSkins)
                if (skin != null) list.Add((skin.GetName(), skin));
            list = list.OrderBy(k => k.Item2.character.ToString()).ThenBy(k => k.Item1, StringComparer.OrdinalIgnoreCase).ToList();
            return _all = list;
        }

        /// The game's data loads after the plugin, so saved names are matched to skins once it is there.
        internal static void Tick()
        {
            if (_all != null || DataManager.Instance == null || DataManager.Instance.unsortedSkins == null
                || DataManager.Instance.unsortedSkins.Count == 0) return;
            foreach (var (_, skin) in All())
                if (Names.Contains(skin.GetInternalName())) Pointers.Add(skin.Pointer);
        }

        internal static bool IsModUnlocked(SkinData skin) => Pointers.Contains(skin.Pointer);
        internal static bool IsOwned(SkinData skin) => MyAchievements.IsAvailable(skin);

        internal static void Toggle(SkinData skin)
        {
            if (IsModUnlocked(skin)) Lock(new[] { skin });
            else if (!IsOwned(skin)) Unlock(new[] { skin });
        }

        internal static void UnlockAll() => Unlock(All().Select(s => s.Item2).Where(s => !IsOwned(s)).ToList());
        internal static void LockAll() => Lock(All().Select(s => s.Item2).Where(IsModUnlocked).ToList());

        static void Unlock(IEnumerable<SkinData> skins)
        {
            foreach (var skin in skins)
            {
                Names.Add(skin.GetInternalName());
                Pointers.Add(skin.Pointer);
            }
            Save();
        }

        static void Lock(IEnumerable<SkinData> skins)
        {
            var saves = SaveManager.Instance;
            var changed = false;
            foreach (var skin in skins)
            {
                Names.Remove(skin.GetInternalName());
                Pointers.Remove(skin.Pointer);

                // Put the character back in its default skin if it was wearing this one.
                var worn = saves.config.preferences.characterSkins;
                if (worn == null || !worn.ContainsKey(skin.character) || worn[skin.character] == 0) continue;
                var current = DataManager.Instance.GetSkin(skin.character, worn[skin.character]);
                if (current == null || current.Pointer != skin.Pointer) continue;
                worn[skin.character] = 0;
                changed = true;
            }
            Save();
            if (changed) saves.SaveConfig();
        }

        static void Save() => Plugin.UnlockedSkins.Value = string.Join(",", Names.OrderBy(n => n));

        public static bool AllowUnlocked(UnlockableBase __0, ref bool __result)
        {
            if (Pointers.Count == 0 || __0 is null || !Pointers.Contains(__0.Pointer)) return true;
            __result = true;
            return false;
        }
    }
}
