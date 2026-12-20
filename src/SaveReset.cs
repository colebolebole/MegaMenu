using System;
using System.IO;
using System.Linq;
using Assets.Scripts.Managers;
using UnityEngine.SceneManagement;

namespace MegaMenu
{
    internal static class SaveReset
    {
        /// The game's "Saves" folder, worked out from the path the game itself uses.
        static string SavesFolder
        {
            get
            {
                var file = new FileInfo(SaveManager.Instance.GetProgressionPath()); // Saves\CloudDir\<steam id>\progression.json
                var folder = file.Directory?.Parent?.Parent;
                if (folder == null || !folder.Exists || !folder.Name.Contains("Saves", StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Save folder not found, nothing was changed.");
                return folder.FullName;
            }
        }

        internal static string BackupsFolder => Path.Combine(Path.GetDirectoryName(SavesFolder), "MegaMenuBackups");

        internal static bool InMainMenu =>
            SaveManager.Instance != null && SaveManager.loaded && MapController.IsMainMenu() && Cheats.Inventory == null;

        internal static string LatestBackup()
        {
            if (!Directory.Exists(BackupsFolder)) return null;
            return Directory.GetDirectories(BackupsFolder).Where(d => !d.EndsWith(".partial")).OrderBy(d => d).LastOrDefault();
        }

        static string Backup()
        {
            SaveManager.Instance.SaveProgression();
            SaveManager.Instance.SaveStats();

            var target = Path.Combine(BackupsFolder, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff"));
            var partial = target + ".partial";
            CopyFolder(SavesFolder, partial);
            if (!Directory.GetFiles(partial, "progression.json", SearchOption.AllDirectories).Any(f => new FileInfo(f).Length > 0))
                throw new IOException("Backup failed, nothing was reset.");
            Directory.Move(partial, target);
            return target;
        }

        internal static void ResetProgress()
        {
            RequireMainMenu();
            var backup = Backup(); // throws, and so stops the reset, if it fails
            Plugin.Logger.LogInfo("Progress backed up to " + backup);
            ResetKeepingSettings();
            Cheats.TurnOffAll();
            Skins.LockAll();
            ReloadMenu();
            Plugin.Logger.LogInfo("Progress reset.");
        }

        /// The game's reset also wipes video, audio and control settings, so those are carried over.
        static void ResetKeepingSettings()
        {
            var saves = SaveManager.Instance;
            var old = saves.config;
            var (language, video, audio) = (old.hasSelectedLanguage, old.cfVideoSettings, old.cfAudioSettings);
            var (game, controls, visuals) = (old.cfGameSettings, old.cfControlSettings, old.cfVisualsSettings);
            var (other, extra) = (old.cfOtherSettings, old.otherSettings);
            saves.ResetAll();
            var config = saves.config;
            config.hasSelectedLanguage = language;
            config.cfVideoSettings = video;
            config.cfAudioSettings = audio;
            config.cfGameSettings = game;
            config.cfControlSettings = controls;
            config.cfVisualsSettings = visuals;
            config.cfOtherSettings = other;
            config.otherSettings = extra;
            saves.SaveConfig();
        }

        internal static void RestoreLatest()
        {
            RequireMainMenu();
            var source = LatestBackup() ?? throw new IOException("There is no backup to restore.");
            Backup(); // so a restore can be undone as well
            CopyFolder(source, SavesFolder);
            Reload();
            ReloadMenu();
            Plugin.Logger.LogInfo("Restored " + source);
        }

        /// Reads the save files again. The game skips loading while it thinks a save is already loaded.
        internal static void Reload()
        {
            SaveManager.loaded = false;
            SaveManager.Instance.Load(false);
            if (!SaveManager.loaded) throw new IOException("The game could not load the save. Restart the game.");
        }
        static void RequireMainMenu()
        {
            if (!InMainMenu) throw new InvalidOperationException("Go to the main menu first.");
        }

        // By index: Unity calls that take text do not all work through the mod loader.
        static void ReloadMenu() => SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);

        static void CopyFolder(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (var file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)), true);
            foreach (var dir in Directory.GetDirectories(from)) CopyFolder(dir, Path.Combine(to, Path.GetFileName(dir)));
        }
    }
}
