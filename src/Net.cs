using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Runs;

namespace SpireTrainer;

/// <summary>
/// Sends cheats through the game's own networked dev-console action (ConsoleCmdGameAction).
/// That action is executed by EVERY peer's vanilla code, so game state stays identical on all
/// machines (no checksum divergence) and the other players don't need this mod.
/// </summary>
public static class Net
{
    private static readonly Dictionary<string, ulong> _cooldowns = new();

    public static RunState? Run => RunManager.Instance.IsInProgress ? RunManager.Instance.DebugOnlyGetState() : null;

    public static Player? Me
    {
        get
        {
            var run = Run;
            return run == null ? null : LocalContext.GetMe(run);
        }
    }

    public static bool InCombat => CombatManager.Instance.IsInProgress;

    /// <summary>True while it's the players' turn and actions can be played.</summary>
    public static bool InPlayPhase =>
        InCombat && RunManager.Instance.ActionQueueSynchronizer?.CombatState == ActionSynchronizerCombatState.PlayPhase;

    public static bool IsMultiplayer => RunManager.Instance.IsInProgress && !RunManager.Instance.IsSingleplayerOrFakeMultiplayer;

    public static bool Send(string cmd)
    {
        try
        {
            var me = Me;
            if (me == null) return false;
            var sync = RunManager.Instance.ActionQueueSynchronizer;
            if (sync == null) return false;
            sync.RequestEnqueue(new ConsoleCmdGameAction(me, cmd, InCombat));
            Log.Info($"[SpireTrainer] sent: {cmd}");
            return true;
        }
        catch (Exception e)
        {
            Log.Error($"[SpireTrainer] failed to send '{cmd}': {e}");
            return false;
        }
    }

    /// <summary>Send at most once per <paramref name="cooldownMs"/> for the given key (prevents spamming while the action is in flight).</summary>
    public static bool SendThrottled(string key, string cmd, ulong cooldownMs = 2500) =>
        TryCooldown(key, cooldownMs) && Send(cmd);

    /// <summary>Returns true (and starts the cooldown) if <paramref name="key"/> is not cooling down.</summary>
    public static bool TryCooldown(string key, ulong cooldownMs)
    {
        ulong now = Time.GetTicksMsec();
        if (_cooldowns.TryGetValue(key, out var until) && now < until) return false;
        _cooldowns[key] = now + cooldownMs;
        return true;
    }

    public static void ResetCooldowns() => _cooldowns.Clear();
}
