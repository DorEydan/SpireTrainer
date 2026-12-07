using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Potions;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Rooms;

namespace SpireTrainer;

/// <summary>Options modelled on the WeMod list. All state changes go through synced console commands.</summary>
public static class Extras
{
    private static readonly Random _rng = new();
    private static bool _combatBuffsPending;
    private static bool _potionPending;
    private static int _lastGold = -1;
    private static int _shopGold = -1;
    private static int _trainerGoldPending;

    private static string PowerId<T>() where T : PowerModel => ModelDb.DebugPower(typeof(T)).Id.Entry;

    public static void Init()
    {
        CombatManager.Instance.CombatSetUp += _ => _combatBuffsPending = true;
        CombatManager.Instance.CombatWon += _ => { if (Settings.AlwaysPotion) _potionPending = true; };
    }

    /// <summary>All trainer gold goes through here so the gold multiplier doesn't multiply it again.</summary>
    public static void SendGold(int amount)
    {
        if (amount <= 0) return;
        if (Net.Send($"gold {amount}")) _trainerGoldPending += amount;
    }

    public static void KillAll() => Net.Send("kill all");

    public static void JumpTo(string roomType) => Net.Send($"room {roomType}");

    public static void ApplyGameSpeed() => Engine.TimeScale = Math.Clamp(Settings.GameSpeed, 0.25, 5.0);

    public static void Tick(ulong now)
    {
        var me = Net.Me;
        if (me == null) { _lastGold = _shopGold = -1; _trainerGoldPending = 0; return; }
        var creature = me.Creature;
        bool inCombat = Net.InCombat;

        try
        {
            // ---- Unlimited stars (Regent only) ----
            if (Settings.InfiniteStars && Net.InPlayPhase && me.Character is Regent
                && me.PlayerCombatState != null && me.PlayerCombatState.Stars < 5)
                Net.SendThrottled("stars", "stars 50");

            // ---- Per-combat buffs / debuffs, once the first play phase begins ----
            if (_combatBuffsPending && Net.InPlayPhase && !creature.IsDead)
            {
                _combatBuffsPending = false;
                var combat = creature.CombatState;
                if (combat != null)
                {
                    var all = combat.Creatures.ToList();
                    int myIdx = all.IndexOf(creature);
                    if (myIdx >= 0)
                    {
                        if (Settings.StrengthBonus > 0) Net.Send($"power {PowerId<StrengthPower>()} {Settings.StrengthBonus} {myIdx}");
                        if (Settings.DexterityBonus > 0) Net.Send($"power {PowerId<DexterityPower>()} {Settings.DexterityBonus} {myIdx}");
                    }
                    if (Settings.WeakenEnemies)
                    {
                        foreach (var enemy in combat.Enemies.Where(e => !e.IsDead))
                        {
                            int i = all.IndexOf(enemy);
                            if (i < 0) continue;
                            Net.Send($"power {PowerId<WeakPower>()} 99 {i}");
                            Net.Send($"power {PowerId<VulnerablePower>()} 99 {i}");
                        }
                    }
                }
            }
            if (!inCombat) _combatBuffsPending = false;

            // ---- Always reward potion (sent after combat ends so it isn't deferred to the next fight) ----
            if (_potionPending && !inCombat)
            {
                _potionPending = false;
                var potions = ModelDb.AllPotions
                    .Where(p => p.Rarity is PotionRarity.Common or PotionRarity.Uncommon or PotionRarity.Rare)
                    .ToList();
                if (potions.Count > 0) Net.Send($"potion {potions[_rng.Next(potions.Count)].Id.Entry}");
            }

            // ---- Gold: free shop + multiplier ----
            int gold = me.Gold;
            bool inShop = Net.Run?.CurrentRoom is MerchantRoom;
            bool canAct = !inCombat || Net.InPlayPhase;

            if (inShop && Settings.FreeShop)
            {
                if (_shopGold < 0 || gold > _shopGold) _shopGold = gold;
                else if (gold < _shopGold && canAct && Net.SendThrottled("refund", $"gold {_shopGold - gold}", 1500))
                    _trainerGoldPending += _shopGold - gold;
            }
            else _shopGold = -1;

            if (_lastGold >= 0 && gold > _lastGold)
            {
                int gained = gold - _lastGold;
                int fromTrainer = Math.Min(gained, _trainerGoldPending);
                _trainerGoldPending -= fromTrainer;
                int natural = gained - fromTrainer;
                if (natural > 0 && Settings.GoldMultiplier > 1 && canAct)
                    SendGold(natural * (Settings.GoldMultiplier - 1));
            }
            _lastGold = gold;
        }
        catch (Exception e)
        {
            Log.Error($"[SpireTrainer] extras: {e}");
        }

        // ---- Game speed (local only, never affects game state) ----
        if (Math.Abs(Engine.TimeScale - Settings.GameSpeed) > 0.01 && Settings.GameSpeed != 1.0)
            ApplyGameSpeed();
    }
}
