using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;

namespace SpireTrainer;

/// <summary>
/// Modifies the REAL post-combat card rewards. SINGLEPLAYER ONLY: in multiplayer every peer generates
/// your reward with the same seeded RNG and your pick is synced as an index, so changing it locally
/// would desync. In multiplayer use the "Open card reward" button instead.
/// </summary>
public static class RewardPatches
{
    private static readonly Random _rng = new();
    private static MethodInfo? _rollForRarity;

    private static bool Enabled =>
        RunManager.Instance.IsInProgress && RunManager.Instance.IsSingleplayerOrFakeMultiplayer;

    public static void Apply(Harmony h)
    {
        var t = typeof(CardFactory);
        _rollForRarity = AccessTools.Method(t, "RollForRarity",
            new[] { typeof(Player), typeof(CardCreationOptions), typeof(HashSet<CardRarity>) });

        var countTarget = AccessTools.Method(t, nameof(CardFactory.CreateForReward),
            new[] { typeof(Player), typeof(int), typeof(CardCreationOptions) });
        var pickTarget = AccessTools.Method(t, "CreateForReward",
            new[] { typeof(Player), typeof(IEnumerable<CardModel>), typeof(CardCreationOptions) });

        if (countTarget != null)
            h.Patch(countTarget, prefix: new HarmonyMethod(typeof(RewardPatches), nameof(CountPrefix)),
                                 postfix: new HarmonyMethod(typeof(RewardPatches), nameof(UpgradePostfix)));
        else Log.Warn("[SpireTrainer] CreateForReward(count) not found; extra reward cards disabled.");

        if (pickTarget != null && _rollForRarity != null)
            h.Patch(pickTarget, prefix: new HarmonyMethod(typeof(RewardPatches), nameof(PickPrefix)));
        else Log.Warn("[SpireTrainer] CreateForReward(pick) not found; rare/power reward tweaks disabled.");
    }

    private static void CountPrefix(ref int cardCount, CardCreationOptions options)
    {
        if (!Enabled || Settings.ExtraRewardCards <= 0) return;
        if (!options.Flags.HasFlag(CardCreationFlags.IsCardReward)) return;
        cardCount += Settings.ExtraRewardCards;
    }

    // Singleplayer: upgrade every offered reward card.
    private static void UpgradePostfix(IEnumerable<CardCreationResult> __result, CardCreationOptions options)
    {
        if (!Enabled || !Settings.UpgradeRewards) return;
        if (!options.Flags.HasFlag(CardCreationFlags.IsCardReward)) return;
        try
        {
            foreach (var r in __result)
                if (r.Card.IsUpgradable) CardCmd.Upgrade(r.Card);
        }
        catch (Exception e)
        {
            Log.Error($"[SpireTrainer] upgrade rewards: {e}");
        }
    }

    private static bool PickPrefix(Player player, IEnumerable<CardModel> blacklist, CardCreationOptions options, ref CardModel __result)
    {
        if (!Enabled || (Settings.RareChance <= 0 && !Settings.PowerOnly)) return true;
        if (!options.Flags.HasFlag(CardCreationFlags.IsCardReward)) return true;
        try
        {
            var opts = Hook.ModifyCardRewardCreationOptions(player.RunState, player, options);
            var pool = opts.GetPossibleCards(player).Except(blacklist)
                .Where(c => c.IsAllowedInRun(player.RunState)).ToList();

            if (Settings.PowerOnly)
            {
                var powers = pool.Where(c => c.Type == CardType.Power).ToList();
                if (powers.Count > 0) pool = powers;
            }
            if (pool.Count == 0) return true;

            List<CardModel> items;
            var rares = pool.Where(c => c.Rarity == CardRarity.Rare).ToList();
            if (Settings.RareChance > 0 && rares.Count > 0 && _rng.Next(100) < Settings.RareChance)
            {
                items = rares;
            }
            else if (opts.RarityOdds == CardRarityOddsType.Uniform)
            {
                items = pool.Where(c => c.Rarity != CardRarity.Basic && c.Rarity != CardRarity.Ancient).ToList();
            }
            else
            {
                var allowed = pool.Select(c => c.Rarity).ToHashSet();
                var rarity = (CardRarity)_rollForRarity!.Invoke(null, new object[] { player, opts, allowed })!;
                items = pool.Where(c => c.Rarity == rarity).ToList();
            }
            if (items.Count == 0) items = pool;

            __result = player.RunState.CreateCard(items[_rng.Next(items.Count)], player);
            return false;
        }
        catch (Exception e)
        {
            Log.Error($"[SpireTrainer] reward pick failed, using vanilla: {e}");
            return true;
        }
    }
}
