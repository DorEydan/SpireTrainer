using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Nodes.Screens.CardSelection;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;

namespace SpireTrainer;

/// <summary>
/// Relic features, card upgrade, potion slots and free map travel, all through synced console commands.
///
/// Upgrade and potion slots use "temporary relics": the game's own relic is added with
/// "relic ID" (its pickup effect runs on every peer, and any card choice goes through the game's
/// normal synced choice system), then removed again with "relic remove ID" once the effect is done.
///   Pomander    -> choose 1 card in your deck to upgrade
///   Potion Belt -> +2 potion slots (removing the relic does not take the slots away)
/// </summary>
public static class Relics
{
    private sealed class TempRelic
    {
        public string Id = "";
        public ulong SentAt;
        public bool Seen;
        public ulong QuietSince;
    }

    private static readonly List<TempRelic> _temps = new();
    // Relic ids the trainer added itself; "extra relics" ignores these so it doesn't loop.
    private static readonly List<string> _suppress = new();
    private static readonly Random _rng = new();
    private static Player? _hooked;

    public static string Id<T>() where T : RelicModel => ModelDb.AllRelics.First(r => r is T).Id.Entry;

    // ---------------- buttons ----------------

    public static void UpgradeCard()
    {
        if (Net.Me == null) { TrainerUi.SetStatus("Start a run first."); return; }
        if (Net.Me.Deck().All(c => !c.IsUpgradable)) { TrainerUi.SetStatus("No upgradable cards."); return; }
        AddTemp(Id<Pomander>());
        TrainerUi.SetStatus("Choose a card to upgrade.");
    }

    public static void AddPotionSlots()
    {
        if (Net.Me == null) { TrainerUi.SetStatus("Start a run first."); return; }
        AddTemp(Id<PotionBelt>());
        TrainerUi.SetStatus("+2 potion slots.");
    }

    public static void Give(RelicModel relic)
    {
        if (Net.Me == null) { TrainerUi.SetStatus("Start a run first."); return; }
        _suppress.Add(relic.Id.Entry);
        Net.Send($"relic {relic.Id.Entry}");
        TrainerUi.SetStatus($"Added relic {Name(relic)}.");
    }

    public static void GiveRandom()
    {
        var me = Net.Me;
        if (me == null) { TrainerUi.SetStatus("Start a run first."); return; }
        var r = RandomRelics(me, 1).FirstOrDefault();
        if (r == null) { TrainerUi.SetStatus("No relics left to give."); return; }
        Give(r);
    }

    // ---------------- relic list for the picker ----------------

    public static List<RelicModel> AllForPicker()
    {
        return ModelDb.AllRelics
            .Where(r => r.Rarity != RelicRarity.None)
            .OrderBy(r => Name(r), StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static string Name(RelicModel r)
    {
        try
        {
            var t = r.Title.GetFormattedText();
            if (!string.IsNullOrWhiteSpace(t)) return t;
        }
        catch { /* fall back to id */ }
        return r.Id.Entry;
    }

    private static List<RelicModel> RandomRelics(Player me, int count)
    {
        var owned = me.Relics.Select(x => x.Id).ToHashSet();
        var pool = ModelDb.AllRelics
            .Where(r => r.Rarity is RelicRarity.Common or RelicRarity.Uncommon or RelicRarity.Rare or RelicRarity.Shop)
            .Where(r => !owned.Contains(r.Id))
            .Where(r =>
            {
                try { return r.IsAllowed(me.RunState); } catch { return true; }
            })
            .ToList();
        var result = new List<RelicModel>();
        for (int i = 0; i < count && pool.Count > 0; i++)
        {
            var r = pool[_rng.Next(pool.Count)];
            pool.Remove(r);
            result.Add(r);
        }
        return result;
    }

    // ---------------- extra relics on pickup ----------------

    private static void OnRelicObtained(RelicModel relic)
    {
        try
        {
            string id = relic.Id.Entry;
            int i = _suppress.IndexOf(id);
            if (i >= 0) { _suppress.RemoveAt(i); return; }
            if (Settings.ExtraRelics <= 0) return;

            var me = Net.Me;
            if (me == null) return;
            foreach (var extra in RandomRelics(me, Settings.ExtraRelics))
            {
                _suppress.Add(extra.Id.Entry);
                Net.Send($"relic {extra.Id.Entry}");
            }
        }
        catch (Exception e)
        {
            Log.Error($"[SpireTrainer] extra relics: {e}");
        }
    }

    // ---------------- per-frame ----------------

    public static void Tick(ulong now)
    {
        var me = Net.Me;

        // Hook RelicObtained on the current local player (player object changes per run).
        if (!ReferenceEquals(me, _hooked))
        {
            if (_hooked != null) _hooked.RelicObtained -= OnRelicObtained;
            _hooked = me;
            if (me != null) me.RelicObtained += OnRelicObtained;
            _temps.Clear();
            _suppress.Clear();
        }
        if (me == null) return;

        // Free map travel: the "travel" command toggles debug travel on every peer.
        var map = NMapScreen.Instance;
        if (map != null && map.IsDebugTravelEnabled != Settings.FreeMapTravel)
            Net.SendThrottled("travel", "travel", 4000);

        // Remove temporary relics once their pickup effect (and any card choice) is finished.
        for (int i = _temps.Count - 1; i >= 0; i--)
        {
            var t = _temps[i];
            bool owned = me.Relics.Any(r => r.Id.Entry == t.Id);
            if (!t.Seen)
            {
                if (owned) { t.Seen = true; t.QuietSince = now; }
                else if (now - t.SentAt > 30000) _temps.RemoveAt(i); // never arrived
                continue;
            }
            if (!owned) { _temps.RemoveAt(i); continue; }
            if (NOverlayStack.Instance?.Peek() is NCardGridSelectionScreen) { t.QuietSince = now; continue; }
            if (now - t.QuietSince < 1500) continue;
            if (Net.SendThrottled("rm_" + t.Id, $"relic remove {t.Id}", 3000)) _temps.RemoveAt(i);
        }
    }

    private static void AddTemp(string id)
    {
        _suppress.Add(id);
        if (Net.Send($"relic {id}"))
            _temps.Add(new TempRelic { Id = id, SentAt = Godot.Time.GetTicksMsec() });
    }

    private static IEnumerable<CardModel> Deck(this Player p) =>
        PileType.Deck.GetPile(p).Cards;
}
