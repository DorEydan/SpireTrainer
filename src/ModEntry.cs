using System;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;

namespace SpireTrainer;

[ModInitializer(nameof(Init))]
public static class ModEntry
{
    private static bool _uiBuilt;

    public static void Init()
    {
        try
        {
            Settings.Load();
            Hotkeys.Load();
            var harmony = new Harmony("dor.spiretrainer");
            RewardPatches.Apply(harmony);
            MpRewardSwap.Apply(harmony);
            Cheats.Init();
            Extras.Init();

            if (Engine.GetMainLoop() is SceneTree tree)
                tree.ProcessFrame += OnFrame;
            else
                Log.Error("[SpireTrainer] No SceneTree found; F1 menu disabled.");

            Log.Info("[SpireTrainer] loaded. Press F1 in game.");
        }
        catch (Exception e)
        {
            Log.Error($"[SpireTrainer] init failed: {e}");
        }
    }

    private static void OnFrame()
    {
        try
        {
            var tree = Engine.GetMainLoop() as SceneTree;
            if (!_uiBuilt && tree?.Root != null)
            {
                _uiBuilt = true;
                TrainerUi.Build(tree.Root);
            }

            Hotkeys.Tick(tree?.Root);

            ulong now = Time.GetTicksMsec();
            TrainerUi.TickToast(now);
            Cheats.Tick(now);
            Relics.Tick(now);
            Extras.Tick(now);
        }
        catch (Exception e)
        {
            Log.Error($"[SpireTrainer] frame: {e}");
        }
    }
}
