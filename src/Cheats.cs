using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts._Data.Tomes;
using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Actors.Player;
using Assets.Scripts.Inventory__Items__Pickups;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Inventory__Items__Pickups.Stats;
using Assets.Scripts.Managers;
using Assets.Scripts.Menu.Shop;
using Assets.Scripts.Utility;
using UnityEngine;

namespace MegaMenu
{
    internal class StatCheat
    {
        internal readonly string Label;
        internal readonly EStat Stat;
        internal readonly EStatModifyType Type;
        internal readonly float[] Steps;
        internal int Index;

        internal StatCheat(string label, EStat stat, EStatModifyType type, float[] steps)
        {
            Label = label; Stat = stat; Type = type; Steps = steps;
        }

        internal float Value => Steps[Index];
        internal bool Active => Index > 0;
        internal string Key => "megamenu_" + Stat;
        internal string Display => Type == EStatModifyType.Multiplication ? "x" + Value : "+" + Value;
    }

    internal static class Cheats
    {
        static readonly float[] Mult = { 1f, 1.5f, 2f, 3f, 5f, 10f, 25f, 100f };
        static readonly float[] SmallMult = { 1f, 1.25f, 1.5f, 2f, 3f, 4f, 5f };
        static readonly float[] Count = { 0f, 1f, 2f, 3f, 5f, 10f, 20f };
        static readonly float[] Fraction = { 0f, 0.25f, 0.5f, 1f, 2f, 5f };
        const EStatModifyType X = EStatModifyType.Multiplication;
        const EStatModifyType Plus = EStatModifyType.Flat;

        internal static StatCheat[] Stats =
        {
            new StatCheat("Damage", EStat.DamageMultiplier, X, Mult),
            new StatCheat("Attack speed", EStat.AttackSpeed, X, SmallMult),
            new StatCheat("Projectiles", EStat.Projectiles, Plus, Count),
            new StatCheat("Attack size", EStat.SizeMultiplier, X, SmallMult),
            new StatCheat("Crit chance", EStat.CritChance, Plus, Fraction),
            new StatCheat("Max health", EStat.MaxHealth, X, Mult),
            new StatCheat("Move speed", EStat.MoveSpeedMultiplier, X, SmallMult),
            new StatCheat("Jump height", EStat.JumpHeight, X, SmallMult),
            new StatCheat("Extra jumps", EStat.ExtraJumps, Plus, Count),
            new StatCheat("Pickup range", EStat.PickupRange, X, Mult),
            new StatCheat("Luck", EStat.Luck, Plus, Fraction),
            new StatCheat("XP gain", EStat.XpIncreaseMultiplier, X, Mult),
            new StatCheat("Gold gain", EStat.GoldIncreaseMultiplier, X, Mult),
        };

        // Every stat in the game version this menu was written for. Anything else came with a later
        // update and gets its own row. Names, because an update can renumber the stats.
        const string KnownStats = "MaxHealth HealthRegen Shield Thorns Armor Evasion Evolve DamageReductionMultiplier DamageCooldownMultiplier SizeMultiplier "
            + "DurationMultiplier ProjectileSpeedMultiplier DamageMultiplier Unused0 EffectDurationMultiplier AttackSpeed Projectiles Lifesteal CritChance CritDamage "
            + "FireDamage IceDamage LightningDamage EliteDamageMultiplier KnockbackMultiplier MoveSpeedMultiplier JumpHeight FallDamageReduction Slam PickupRange Luck "
            + "GoldIncreaseMultiplier XpIncreaseMultiplier ChestIncreaseMultiplier ChestPriceMultiplier ShopPriceReduction Holiness Wickedness Difficulty EliteSpawnIncrease "
            + "PowerupBoostMultiplier PowerupChance BurnChance FreezeChance WeaponBurstCooldown ProjectileBounces ExtraJumps Overheal HealingMultiplier SilverIncreaseMultiplier "
            + "EnemyAmountMultiplier EnemySizeMultiplier EnemySpeedMultiplier EnemyHpMultiplier EnemyDamageMultiplier EnemyScalingMultiplier PoisonDamageMultiplier";
        static bool _newStatsAdded;

        static void AddNewStats()
        {
            _newStatsAdded = true;
            var known = new HashSet<string>(KnownStats.Split(' '));
#if SELFTEST
            known.Remove("Armor"); known.Remove("EliteDamageMultiplier"); // stand in for stats a game update adds
#endif
            var added = new List<StatCheat>();
            foreach (EStat stat in Enum.GetValues(typeof(EStat)))
            {
                if (known.Contains(stat.ToString())) continue;
                // A stat that starts at zero cannot be multiplied, so it gets an amount instead.
                var multiply = PlayerStatsNew.GetBaseValue(stat) != 0f;
                var label = System.Text.RegularExpressions.Regex.Replace(stat.ToString(), "(?<=[a-z])(?=[A-Z])", " ");
                added.Add(new StatCheat(label, stat, multiply ? X : Plus, multiply ? SmallMult : Fraction));
            }
            if (added.Count == 0) return;
            Stats = Stats.Concat(added).ToArray();
            Plugin.Logger.LogInfo("New stats from a game update: " + string.Join(", ", added.Select(s => s.Label)));
        }

        internal static readonly float[] Speeds = { 0.25f, 0.5f, 1f, 1.5f, 2f, 3f, 5f };

        internal static bool GodMode { get; private set; }
        internal static bool FreezeEnemies { get; private set; }
        internal static float GameSpeed { get; private set; } = 1f;

        static IntPtr _appliedTo;
        static float _nextFreeze;

        internal static PlayerInventory Inventory
        {
            get
            {
                var player = MyPlayer.Instance;
                return player == null ? null : player.inventory;
            }
        }

        internal static void SetGod(bool on)
        {
            if (!on || LeaderboardGuard.Use()) GodMode = on;
        }

        internal static void StepStat(StatCheat s, int dir)
        {
            if (!LeaderboardGuard.Use()) return;
            s.Index = Math.Max(0, Math.Min(s.Steps.Length - 1, s.Index + dir));
            var inv = Inventory;
            if (inv != null) Apply(inv, s);
        }

        internal static void ResetStats()
        {
            var inv = Inventory;
            foreach (var s in Stats)
            {
                if (!s.Active) continue;
                s.Index = 0;
                if (inv != null) Apply(inv, s);
            }
        }

        internal static void TurnOffAll()
        {
            ResetStats();
            SetGod(false);
            SetFreeze(false);
            SetSpeed(1f);
        }

        static void Apply(PlayerInventory inv, StatCheat s)
        {
            inv.statInventory.RemoveMovingStat(s.Key);
            if (s.Active)
            {
                inv.statInventory.ChangeMovingStat(s.Key, new StatModifier
                {
                    stat = s.Stat,
                    modifyType = s.Type,
                    modification = s.Value
                });
            }
            inv.playerStats.QueueUpdateStat(s.Stat);
        }

        internal static void Heal()
        {
            var inv = Inventory;
            if (inv == null || !LeaderboardGuard.Use()) return;
            inv.playerHealth.Heal(inv.playerHealth.maxHp, false);
        }

        internal static void AddGold(int amount)
        {
            var inv = Inventory;
            if (inv == null || !LeaderboardGuard.Use()) return;
            inv.ChangeGold(amount);
        }

        internal static void AddXp(int amount)
        {
            var inv = Inventory;
            if (inv == null || !LeaderboardGuard.Use()) return;
            inv.AddXp(amount);
        }

        internal static void AddLevel()
        {
            var inv = Inventory;
            if (inv == null || !LeaderboardGuard.Use()) return;
            inv.AddLevel();
        }

        internal static void AddRerolls(int amount)
        {
            var inv = Inventory;
            if (inv == null || !LeaderboardGuard.Use()) return;
            inv.refreshes += amount;
            inv.skips += amount;
            inv.banishes += amount;
        }

        internal static void GiveItem(EItem item, int count)
        {
            var inv = Inventory;
            if (inv == null || !LeaderboardGuard.Use()) return;
            inv.itemInventory.AddItem(item, count);
        }

        internal static void GiveWeapon(WeaponData data, int levels)
        {
            var inv = Inventory;
            if (inv == null || !LeaderboardGuard.Use()) return;
            for (var i = 0; i < levels && !inv.weaponInventory.IsMaxLevel(data.eWeapon); i++)
                inv.weaponInventory.AddWeapon(data, data.GetUpgradeOffer(ERarity.Legendary));
        }

        internal static void GiveTome(TomeData data, int levels)
        {
            var inv = Inventory;
            if (inv == null || !LeaderboardGuard.Use()) return;
            for (var i = 0; i < levels && !inv.tomeInventory.IsMaxLevel(data.eTome); i++)
                inv.tomeInventory.AddTome(data, data.GetUpgradeOffer(ERarity.Legendary), ERarity.Legendary);
        }

        internal static List<Enemy> Enemies()
        {
            // Copied first: killing an enemy changes the game's dictionary.
            var list = new List<Enemy>();
            var manager = EnemyManager.Instance;
            if (manager == null || manager.enemies == null) return list;
            foreach (var pair in manager.enemies)
                if (pair.Value != null) list.Add(pair.Value);
            return list;
        }

        internal static void KillAll()
        {
            if (!LeaderboardGuard.Use()) return;
            foreach (var e in Enemies()) Doomed[e.id] = e;
        }

        // Enemies cannot be hurt while they teleport in, so each one dies as soon as it can be.
        static readonly Dictionary<uint, Enemy> Doomed = new Dictionary<uint, Enemy>();

        static void KillDoomed()
        {
            foreach (var (id, e) in Doomed.ToArray())
            {
                // The game reuses enemy objects; a different id means the marked enemy is already gone.
                if (e == null || e.id != id || e.IsDeadOrDyingNextFrame()) Doomed.Remove(id);
                else if (e.CanTakeDamage()) e.Kill("MegaMenu");
            }
        }

        internal static void SetFreeze(bool on)
        {
            if (on && !LeaderboardGuard.Use()) return;
            FreezeEnemies = on;
            _nextFreeze = 0f;
            if (!on)
                foreach (var e in Enemies())
                    if (!e.IsDeadOrDyingNextFrame()) e.UnFreeze();
        }

        internal static void SetSpeed(float speed)
        {
            if (speed != 1f && !LeaderboardGuard.Use()) return;
            var changed = speed != GameSpeed;
            GameSpeed = speed;
            if (changed && !MyTime.paused) Time.timeScale = speed;
        }

        internal static void Tick()
        {
            var inv = Inventory;
            if (inv == null) return;
            if (!_newStatsAdded) AddNewStats();

            // A new run has a new inventory, so active multipliers are applied again.
            if (inv.Pointer != _appliedTo && inv.statInventory != null && inv.playerStats != null)
            {
                _appliedTo = inv.Pointer;
                Doomed.Clear();
                foreach (var s in Stats)
                    if (s.Active) Apply(inv, s);
            }

            if (MyTime.paused) return;
            if (Doomed.Count > 0) KillDoomed();
            if (GameSpeed != 1f && Time.timeScale != 0f) Time.timeScale = GameSpeed;

            if (FreezeEnemies && Time.unscaledTime >= _nextFreeze)
            {
                _nextFreeze = Time.unscaledTime + 0.25f;
                foreach (var e in Enemies())
                    if (!e.IsDeadOrDyingNextFrame()) e.Freeze();
            }
        }
    }
}
