using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.CardRewardAlternatives;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Screens.CardSelection;

namespace SpireTrainer;

/// <summary>
/// MULTIPLAYER-safe version of the reward tweaks (rare chance / power only / extra cards).
///
/// The real CardReward is left untouched, so every peer still generates the identical vanilla options.
/// Only the reward *screen* on this machine shows trainer-rolled cards instead. When you pick one:
///   1. the real reward receives "Skip" (synced as a normal choice, identical on all peers), and
///   2. the picked card is added with the networked "card &lt;ID&gt; Deck" console action.
/// Result: game state stays identical everywhere and nobody else needs the mod.
/// </summary>
public static class MpRewardSwap
{
    private sealed class Swap
    {
        public int RealCount;
        public int SkipIndex;
        public List<CardCreationResult> Mine = new();
    }

    private static readonly ConditionalWeakTable<NCardRewardSelectionScreen, Swap> _swaps = new();
    private static FieldInfo? _tcsField;

    private static bool Active =>
        Net.IsMultiplayer && !CardTools.ShowingOwnScreen &&
        (Settings.RareChance > 0 || Settings.PowerOnly || Settings.ExtraRewardCards > 0);

    public static void Apply(Harmony h)
    {
        var t = typeof(NCardRewardSelectionScreen);
        _tcsField = AccessTools.Field(t, "_completionSource");
        var show = AccessTools.Method(t, nameof(NCardRewardSelectionScreen.ShowScreen));
        var refresh = AccessTools.Method(t, nameof(NCardRewardSelectionScreen.RefreshOptions));
        var selected = AccessTools.Method(t, nameof(NCardRewardSelectionScreen.OptionSelected));
        if (_tcsField == null || show == null || refresh == null || selected == null)
        {
            Log.Warn("[SpireTrainer] Reward screen members not found; multiplayer reward tweaks disabled.");
            return;
        }
        h.Patch(show, prefix: new HarmonyMethod(typeof(MpRewardSwap), nameof(ShowPrefix)),
                      postfix: new HarmonyMethod(typeof(MpRewardSwap), nameof(ShowPostfix)));
        h.Patch(refresh, prefix: new HarmonyMethod(typeof(MpRewardSwap), nameof(RefreshPrefix)));
        h.Patch(selected, prefix: new HarmonyMethod(typeof(MpRewardSwap), nameof(SelectedPrefix)));
    }

    private static List<CardCreationResult>? RollDisplay(int realCount)
    {
        var me = Net.Me;
        if (me == null) return null;
        var cards = CardTools.Roll(me, realCount + Settings.ExtraRewardCards);
        if (cards.Count == 0) return null;
        return cards.Select(c =>
        {
            var m = c.ToMutable(); // local display copy, never added to run state
            m.Owner = me;
            return new CardCreationResult(m);
        }).ToList();
    }

    private static void ShowPrefix(ref IReadOnlyList<CardCreationResult> options,
        IReadOnlyList<CardRewardAlternative> extraOptions, out Swap? __state)
    {
        __state = null;
        try
        {
            if (!Active) return;
            int skip = extraOptions.ToList().FindIndex(a => a.OptionId == "Skip");
            if (skip < 0) return; // reward can't be skipped -> leave it vanilla
            var mine = RollDisplay(options.Count);
            if (mine == null) return;
            __state = new Swap { RealCount = options.Count, SkipIndex = skip, Mine = mine };
            options = mine;
        }
        catch (Exception e)
        {
            Log.Error($"[SpireTrainer] reward swap (show): {e}");
            __state = null;
        }
    }

    private static void ShowPostfix(NCardRewardSelectionScreen? __result, Swap? __state)
    {
        if (__result != null && __state != null) _swaps.AddOrUpdate(__result, __state);
    }

    // Called after a vanilla Reroll: substitute a fresh trainer roll again.
    private static void RefreshPrefix(NCardRewardSelectionScreen __instance,
        ref IReadOnlyList<CardCreationResult> options, IReadOnlyList<CardRewardAlternative> extraOptions)
    {
        if (!_swaps.TryGetValue(__instance, out var s)) return;
        try
        {
            int skip = extraOptions.ToList().FindIndex(a => a.OptionId == "Skip");
            var mine = RollDisplay(options.Count);
            if (skip < 0 || mine == null) { _swaps.Remove(__instance); return; }
            s.RealCount = options.Count;
            s.SkipIndex = skip;
            s.Mine = mine;
            options = mine;
        }
        catch (Exception e)
        {
            Log.Error($"[SpireTrainer] reward swap (refresh): {e}");
            _swaps.Remove(__instance);
        }
    }

    private static bool SelectedPrefix(NCardRewardSelectionScreen __instance, ref Task<int?> __result)
    {
        if (!_swaps.TryGetValue(__instance, out var s)) return true;
        __result = WaitAndTranslate(__instance, s);
        return false;
    }

    private static async Task<int?> WaitAndTranslate(NCardRewardSelectionScreen screen, Swap s)
    {
        var tcs = new TaskCompletionSource<int?>();
        _tcsField!.SetValue(screen, tcs);
        int? r = await tcs.Task;
        if (!r.HasValue) return null;

        int mineCount = s.Mine.Count;
        if (r.Value < mineCount)
        {
            var card = s.Mine[r.Value].Card;
            Net.Send($"card {card.Id.Entry} Deck");
            TrainerUi.SetStatus($"Added {card.Id.Entry} (real reward skipped to stay in sync).");
            return s.RealCount + s.SkipIndex; // tell the real reward "Skip"
        }
        // Skip / Reroll buttons: shift the index from our list size to the real one.
        return s.RealCount + (r.Value - mineCount);
    }
}
