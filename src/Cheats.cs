using System;
using System.Linq;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;

namespace SpireTrainer;

/// <summary>Per-frame / per-turn cheat logic. Everything goes through <see cref="Net.Send"/>.</summary>
public static class Cheats
{
    private const int InfiniteEnergyAmount = 99;
    private const int InfiniteBlockAmount = 999;
    private const int InfiniteGoldTarget = 9999;

    private static string? _bufferPowerId;
    private static ulong _nextPoll;

    private static string BufferPowerId =>
        _bufferPowerId ??= ModelDb.DebugPower(typeof(BufferPower)).Id.Entry;

    public static void Init()
    {
        CombatManager.Instance.TurnStarted += OnTurnStarted;
        CombatManager.Instance.CombatEnded += _ => Net.ResetCooldowns();
    }

    private static void OnTurnStarted(CombatState state)
    {
        try
        {
            if (state.CurrentSide != CombatSide.Player) return;
            var me = Net.Me;
            if (me == null || me.Creature.IsDead) return;

            // RequestEnqueue defers these until the play phase if needed.
            if (Settings.ExtraEnergyPerTurn > 0) Net.Send($"energy {Settings.ExtraEnergyPerTurn}");
            if (Settings.ExtraDrawPerTurn > 0) Net.Send($"draw {Settings.ExtraDrawPerTurn}");
        }
        catch (Exception e)
        {
            Log.Error($"[SpireTrainer] turn start: {e}");
        }
    }

    /// <summary>Called every frame; polls a few times per second.</summary>
    public static void Tick(ulong nowMs)
    {
        if (nowMs < _nextPoll) return;
        _nextPoll = nowMs + 400;

        var me = Net.Me;
        if (me == null) return;
        var creature = me.Creature;
        if (creature.IsDead) return;

        bool inCombat = Net.InCombat;
        // In combat, console actions only run during the play phase; outside combat they run any time.
        bool canAct = !inCombat || Net.InPlayPhase;
        if (!canAct) return;

        if (Settings.InfiniteHp)
        {
            if (creature.CurrentHp < creature.MaxHp)
                Net.SendThrottled("heal", $"heal {creature.MaxHp - creature.CurrentHp}");

            if (inCombat && !creature.Powers.Any(p => p is BufferPower))
            {
                var combat = creature.CombatState;
                int idx = combat?.Creatures.ToList().IndexOf(creature) ?? -1;
                if (idx >= 0) Net.SendThrottled("buffer", $"power {BufferPowerId} 999 {idx}", 4000);
            }
        }

        if (inCombat)
        {
            var pcs = me.PlayerCombatState;
            if (Settings.InfiniteEnergy && pcs != null && pcs.Energy < 10)
                Net.SendThrottled("energy", $"energy {InfiniteEnergyAmount}");

            if (Settings.InfiniteBlock && creature.Block < InfiniteBlockAmount / 2)
                Net.SendThrottled("block", $"block {InfiniteBlockAmount}");
        }

        if (Settings.InfiniteGold && me.Gold < InfiniteGoldTarget / 2 && Net.TryCooldown("gold", 2500))
            Extras.SendGold(InfiniteGoldTarget - me.Gold);
    }

    public static void AddGold(int amount) => Extras.SendGold(amount);

    public static void HealFull()
    {
        var me = Net.Me;
        if (me == null) return;
        int missing = me.Creature.MaxHp - me.Creature.CurrentHp;
        if (missing > 0) Net.Send($"heal {missing}");
    }
}
