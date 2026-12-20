using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Saves___Serialization.Progression.Achievements;
using Assets.Scripts.Saves___Serialization.Progression.Unlocks;

namespace MegaMenu
{
    /// Unlocks skins, and the characters they belong to: the game hides every skin of a locked character.
    /// Both are kept in the mod's own list, not in the save: marking their achievements as done
    /// would also hand out the matching Steam achievements.
    internal static class Skins
    {
        static readonly HashSet<string> SkinNames = new HashSet<string>();
        static readonly HashSet<string> CharacterNames = new HashSet<string>();
        static readonly HashSet<IntPtr> Pointers = new HashSet<IntPtr>();
        static List<(string, SkinData)> _all;
        static bool _matched;

        internal static bool Ready;

        internal static void Load(string skins, string characters)
        {
            SkinNames.UnionWith(skins.Split(',', StringSplitOptions.RemoveEmptyEntries));
            CharacterNames.UnionWith(characters.Split(',', StringSplitOptions.RemoveEmptyEntries));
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

        internal static List<CharacterData> Characters()
        {
            var list = new List<CharacterData>();
            foreach (var character in DataManager.Instance.unsortedCharacterData)
                if (character != null) list.Add(character);
            return list;
        }

        /// The game's data and save load after the plugin, so saved names are matched once both are there.
        internal static void Tick()
        {
            if (_matched || DataManager.Instance == null || DataManager.Instance.unsortedSkins == null || DataManager.Instance.unsortedSkins.Count == 0
                || SaveManager.Instance == null || !SaveManager.loaded) return;
            _matched = true;
            foreach (var character in Characters())
                if (CharacterNames.Contains(character.GetInternalName())) Pointers.Add(character.Pointer);
            var skins = All().Select(s => s.Item2).Where(s => SkinNames.Contains(s.GetInternalName())).ToList();
            // Version 1.0.0 unlocked skins without their characters, which left them out of reach.
            if (skins.Count > 0) Unlock(skins, skins.Select(CharacterOf));
        }

        static CharacterData CharacterOf(SkinData skin) => DataManager.Instance.GetCharacterData(skin.character);
        internal static bool IsModUnlocked(UnlockableBase thing) => thing != null && Pointers.Contains(thing.Pointer);
        internal static bool IsOwned(UnlockableBase thing) => thing != null && MyAchievements.IsAvailable(thing);
        internal static bool IsUsable(SkinData skin) => IsOwned(skin) && IsOwned(CharacterOf(skin));

        internal static void Toggle(SkinData skin)
        {
            var character = CharacterOf(skin);
            if (!IsUsable(skin)) Unlock(new[] { skin }, new[] { character });
            else if (IsModUnlocked(skin)) Lock(new[] { skin }, new CharacterData[0]);
            else if (IsModUnlocked(character)) // a default skin: it comes with the character, so both go
                Lock(All().Select(s => s.Item2).Where(s => s.character == skin.character && IsModUnlocked(s)).ToList(), new[] { character });
            RefreshScreen();
        }

        internal static void UnlockAll()
        {
            Unlock(All().Select(s => s.Item2), Characters());
            RefreshScreen();
        }

        internal static void LockAll()
        {
            Lock(All().Select(s => s.Item2).Where(IsModUnlocked).ToList(), Characters().Where(IsModUnlocked).ToList());
            RefreshScreen();
        }

        static void Unlock(IEnumerable<SkinData> skins, IEnumerable<CharacterData> characters)
        {
            foreach (var skin in skins.Where(s => !IsOwned(s)).ToList())
            {
                SkinNames.Add(skin.GetInternalName());
                Pointers.Add(skin.Pointer);
            }
            foreach (var character in characters.Where(c => c != null && !IsOwned(c)).ToList())
            {
                CharacterNames.Add(character.GetInternalName());
                Pointers.Add(character.Pointer);
            }
            Save();
        }

        static void Lock(IEnumerable<SkinData> skins, IEnumerable<CharacterData> characters)
        {
            var saves = SaveManager.Instance;
            var preferences = saves.config.preferences;
            var changed = false;
            foreach (var skin in skins)
            {
                SkinNames.Remove(skin.GetInternalName());
                Pointers.Remove(skin.Pointer);

                // Put the character back in its default skin if it was wearing this one.
                var worn = preferences.characterSkins;
                if (worn == null || !worn.ContainsKey(skin.character) || worn[skin.character] == 0) continue;
                var current = DataManager.Instance.GetSkin(skin.character, worn[skin.character]);
                if (current == null || current.Pointer != skin.Pointer) continue;
                worn[skin.character] = 0;
                changed = true;
            }
            foreach (var character in characters)
            {
                CharacterNames.Remove(character.GetInternalName());
                Pointers.Remove(character.Pointer);

                // Do not leave a locked character selected. Fox is always available.
                if (CharacterMenu.selectedCharacter == character.eCharacter) CharacterMenu.selectedCharacter = ECharacter.Fox;
                if (preferences.selectedCharacter != character.eCharacter) continue;
                preferences.selectedCharacter = ECharacter.Fox;
                changed = true;
            }
            Save();
            if (changed) saves.SaveConfig();
        }

        static void Save()
        {
            Plugin.UnlockedSkins.Value = string.Join(",", SkinNames.OrderBy(n => n));
            Plugin.UnlockedCharacters.Value = string.Join(",", CharacterNames.OrderBy(n => n));
        }

        /// Redraws the character screen if it is open, so a change shows at once.
        static void RefreshScreen()
        {
            var menu = UnityEngine.Object.FindObjectOfType<CharacterMenu>();
            if (menu == null || menu.characterButtons == null) return;
            foreach (var button in menu.characterButtons)
            {
                if (button == null || button.characterData == null) continue;
                // The game turns this dark overlay on for hidden characters but never off again.
                if (button.unavailableOverlay != null) button.unavailableOverlay.SetActive(false);
                button.SetCharacter(button.characterData);
            }
            if (menu.selectedButton != null) MyButtonCharacter.A_Select?.Invoke(menu.selectedButton);
        }

        public static bool AllowUnlocked(UnlockableBase __0, ref bool __result)
        {
            if (Pointers.Count == 0 || __0 is null || !Pointers.Contains(__0.Pointer)) return true;
            __result = true;
            return false;
        }

        /// The game also shows characters as "??" until enough quests are done.
        public static bool ShowCharacter(CharacterData __instance, ref bool __result)
        {
            if (Pointers.Count == 0 || !Pointers.Contains(__instance.Pointer)) return true;
            __result = false;
            return false;
        }
    }
}