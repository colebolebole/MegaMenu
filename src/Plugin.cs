using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Assets.Scripts.Inventory__Items__Pickups;
using Assets.Scripts.Saves___Serialization.Progression.Achievements;
using Assets.Scripts.Saves___Serialization.Progression.Unlocks;
using Assets.Scripts.Steam;
using Steamworks;
using UnityEngine;

namespace MegaMenu
{
    [BepInPlugin("megamenu.megabonk", "MegaMenu", "1.0.1")]
    public class Plugin : BasePlugin
    {
        internal static ManualLogSource Logger;
        internal static ConfigEntry<KeyCode> MenuKey;
        internal static ConfigEntry<bool> PauseWhileOpen;
        internal static ConfigEntry<string> UnlockedSkins;
        internal static ConfigEntry<string> UnlockedCharacters;

        public override void Load()
        {
            Logger = Log;
            MenuKey = Config.Bind("General", "MenuKey", KeyCode.F1, "Key that opens and closes the menu");
            PauseWhileOpen = Config.Bind("General", "PauseWhileOpen", true, "Pause the run while the menu is open");

            UnlockedSkins = Config.Bind("Skins", "Unlocked", "", "Skins unlocked by MegaMenu. Managed by the Skins tab.");
            UnlockedCharacters = Config.Bind("Skins", "Characters", "", "Characters unlocked by MegaMenu. Managed by the Skins tab.");
            Skins.Load(UnlockedSkins.Value, UnlockedCharacters.Value);

            var harmony = new Harmony("megamenu.megabonk");

            // No score leaves the game while this mod is installed. The last hook is Steam's own upload call,
            // which everything has to go through. Cheats stay locked unless every one of these is in place.
            LeaderboardGuard.Ready =
                Patch(harmony, typeof(Leaderboards), "UploadScore", nameof(LeaderboardGuard.Block), typeof(LeaderboardGuard)) &
                Patch(harmony, typeof(SteamLeaderboardsManagerNew), "QueueLeaderboardUpload", nameof(LeaderboardGuard.Block), typeof(LeaderboardGuard)) &
                Patch(harmony, typeof(SteamLeaderboardsManagerNew), "UploadLeaderboardScore", nameof(LeaderboardGuard.Block), typeof(LeaderboardGuard)) &
                Patch(harmony, typeof(SteamUserStats), "UploadLeaderboardScore", nameof(LeaderboardGuard.Block), typeof(LeaderboardGuard));

            Patch(harmony, typeof(PlayerHealth), "Damage", nameof(Patches.SkipIfGod), typeof(Patches));
            Patch(harmony, typeof(PlayerHealth), "DamagePlayer", nameof(Patches.SkipIfGod), typeof(Patches));
            Patch(harmony, typeof(PlayerHealth), "DamagePlayerExternal", nameof(Patches.SkipIfGod), typeof(Patches));
            Patch(harmony, typeof(PlayerInput), "CanInput", nameof(Patches.NoInputWhileOpen), typeof(Patches));

            var unlockable = new[] { typeof(UnlockableBase) };
            Skins.Ready =
                Patch(harmony, typeof(MyAchievements), "IsUnlocked", nameof(Skins.AllowUnlocked), typeof(Skins), new[] { typeof(UnlockableBase), typeof(string).MakeByRefType() }) &
                Patch(harmony, typeof(MyAchievements), "IsPurchased", nameof(Skins.AllowUnlocked), typeof(Skins), unlockable) &
                Patch(harmony, typeof(MyAchievements), "IsAvailable", nameof(Skins.AllowUnlocked), typeof(Skins), unlockable) &
                Patch(harmony, typeof(CharacterData), "IsBlackedOutInCharacterSelectionScreen", nameof(Skins.ShowCharacter), typeof(Skins));

#if SELFTEST
            SelfTest.Install(harmony);
            AddComponent<SelfTest>();
#endif
            AddComponent<MenuBehaviour>();
            Log.LogInfo($"MegaMenu loaded. Press {MenuKey.Value} to open. Leaderboard guard ready: {LeaderboardGuard.Ready}");
        }

        internal static bool Patch(Harmony harmony, Type target, string method, string prefix, Type owner, Type[] args = null)
        {
            try
            {
                var original = AccessTools.Method(target, method, args);
                if (original == null) throw new MissingMethodException(target.Name, method);
                harmony.Patch(original, prefix: new HarmonyMethod(AccessTools.Method(owner, prefix)));
                return true;
            }
            catch (Exception e)
            {
                Logger.LogError($"Could not patch {target.Name}.{method}: {e.Message}");
                return false;
            }
        }
    }

    /// Blocks every leaderboard upload for as long as the mod is installed, whether or not a cheat was used.
    /// There is deliberately no setting for this and no condition that lifts it.
    internal static class LeaderboardGuard
    {
        internal static bool Ready;
        internal static int Blocked;

        /// Every cheat asks this first, so nothing works if the block is not in place.
        internal static bool Use() => Ready;

        public static bool Block(System.Reflection.MethodBase __originalMethod)
        {
            Blocked++;
            Plugin.Logger.LogInfo($"Blocked a leaderboard upload ({__originalMethod.DeclaringType?.Name}.{__originalMethod.Name}).");
            return false;
        }
    }
    internal static class Patches
    {
        public static bool SkipIfGod() => !Cheats.GodMode;

        public static bool NoInputWhileOpen(ref bool __result)
        {
            if (!MenuBehaviour.IsOpen) return true;
            __result = false;
            return false;
        }
    }
}
