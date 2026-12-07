using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Entities.CardRewardAlternatives;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Rewards;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Screens.CardSelection;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;

namespace SpireTrainer;

/// <summary>
/// Custom card reward + deck removal. The picking UI is purely local (the game's own screens, shown only
/// on this machine); only the final result is sent as a networked "card"/"remove_card" console command.
/// </summary>
public static class CardTools
{
    private static readonly Random _rng = new();
    private static bool _busy;

    public static bool Busy => _busy;

    /// <summary>True while our own reward screen is being created (so MpRewardSwap leaves it alone).</summary>
    public static bool ShowingOwnScreen { get; private set; }

    /// <summary>Cards of the local player's character that can appear as rewards in this run.</summary>
    private static List<CardModel> RewardPool(Player me)
    {
        return me.Character.CardPool
            .GetUnlockedCards(me.UnlockState, me.RunState.CardMultiplayerConstraint)
            .Where(c => c.IsAllowedInRun(me.RunState))
            .Where(c => c.Rarity is CardRarity.Common or CardRarity.Uncommon or CardRarity.Rare)
            .ToList();
    }

    /// <summary>Pick <paramref name="count"/> distinct cards using the trainer's rarity/type settings.</summary>
    public static List<CardModel> Roll(Player me, int count)
    {
        var pool = RewardPool(me);
        if (Settings.PowerOnly)
        {
            var powers = pool.Where(c => c.Type == CardType.Power).ToList();
            if (powers.Count > 0) pool = powers;
        }

        var picked = new List<CardModel>();
        for (int i = 0; i < count && pool.Count > 0; i++)
        {
            var rarity = RollRarity();
            var candidates = pool.Where(c => c.Rarity == rarity).ToList();
            if (candidates.Count == 0) candidates = pool; // fall back to anything left
            var card = candidates[_rng.Next(candidates.Count)];
            picked.Add(card);
            pool.Remove(card);
        }
        return picked;
    }

    private static CardRarity RollRarity()
    {
        // Rare chance from settings (0 => roughly vanilla ~3%); the rest split ~37/63 uncommon/common.
        int rare = Settings.RareChance > 0 ? Settings.RareChance : 3;
        int roll = _rng.Next(100);
        if (roll < rare) return CardRarity.Rare;
        return _rng.NextDouble() < 0.37 ? CardRarity.Uncommon : CardRarity.Common;
    }

    public static async Task OpenCustomReward()
    {
        if (_busy) return;
        var me = Net.Me;
        if (me == null || NOverlayStack.Instance == null) { TrainerUi.SetStatus("Start a run first."); return; }
        _busy = true;
        try
        {
            int count = 3 + Settings.ExtraRewardCards;
            while (true)
            {
                var models = Roll(me, count);
                if (models.Count == 0) { TrainerUi.SetStatus("No cards available."); return; }

                // Local display copies only — never added to the run state.
                var options = models.Select(c =>
                {
                    var m = c.ToMutable();
                    m.Owner = me;
                    return new CardCreationResult(m);
                }).ToList();

                var alternatives = new List<CardRewardAlternative>
                {
                    new("Skip", PostAlternateCardRewardAction.EndSelectionAndDoNotCompleteReward),
                    new("REROLL", PostAlternateCardRewardAction.DoNothing),
                };

                NCardRewardSelectionScreen? screen;
                ShowingOwnScreen = true;
                try { screen = NCardRewardSelectionScreen.ShowScreen(options, alternatives); }
                finally { ShowingOwnScreen = false; }
                if (screen == null) return;
                int? idx;
                try { idx = await screen.OptionSelected(); }
                catch (TaskCanceledException) { return; }
                finally { NOverlayStack.Instance?.Remove(screen); }

                if (idx.HasValue && idx.Value < options.Count)
                {
                    var chosen = options[idx.Value].Card;
                    Net.Send($"card {chosen.Id.Entry} Deck");
                    TrainerUi.SetStatus($"Added {chosen.Id.Entry} to deck.");
                    return;
                }
                if (idx == options.Count + 1) continue; // Reroll
                return; // Skip / closed
            }
        }
        catch (Exception e)
        {
            Log.Error($"[SpireTrainer] custom reward: {e}");
            TrainerUi.SetStatus("Card reward failed (see log).");
        }
        finally
        {
            _busy = false;
        }
    }

    public static async Task OpenRemoveCards()
    {
        if (_busy) return;
        var me = Net.Me;
        if (me == null || NOverlayStack.Instance == null) { TrainerUi.SetStatus("Start a run first."); return; }
        var deck = PileType.Deck.GetPile(me).Cards.ToList();
        if (deck.Count == 0) { TrainerUi.SetStatus("Deck is empty."); return; }

        _busy = true;
        try
        {
            var prefs = new CardSelectorPrefs(CardSelectorPrefs.RemoveSelectionPrompt, 1, deck.Count)
            {
                Cancelable = true,
                RequireManualConfirmation = true,
            };
            var screen = NDeckCardSelectScreen.Create(deck, prefs);
            NOverlayStack.Instance.Push(screen);
            IEnumerable<CardModel> selected;
            try { selected = (await screen.CardsSelected()).ToList(); }
            catch (TaskCanceledException) { return; }

            int n = 0;
            foreach (var card in selected)
            {
                // remove_card removes the first deck card with this id (on every peer identically).
                if (Net.Send($"remove_card {card.Id.Entry} Deck")) n++;
            }
            TrainerUi.SetStatus(n > 0 ? $"Removed {n} card(s)." : "Nothing removed.");
        }
        catch (Exception e)
        {
            Log.Error($"[SpireTrainer] remove cards: {e}");
            TrainerUi.SetStatus("Remove failed (see log).");
        }
        finally
        {
            _busy = false;
        }
    }
}
