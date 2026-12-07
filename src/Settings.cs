using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Godot;
using MegaCrit.Sts2.Core.Logging;

namespace SpireTrainer;

/// <summary>Trainer toggles. Persisted as simple key=value lines in the game's mod_configs folder.</summary>
public static class Settings
{
    // Combat
    public static bool InfiniteEnergy;
    public static int ExtraEnergyPerTurn;
    public static int ExtraDrawPerTurn;
    public static bool InfiniteHp;
    public static bool InfiniteBlock;
    public static bool InfiniteGold;

    // Card rewards
    public static int RareChance;          // 0 = vanilla odds, otherwise % chance each card is Rare
    public static int ExtraRewardCards;    // added on top of the normal 3
    public static bool PowerOnly;

    // Relics / map
    public static int ExtraRelics;         // extra random relics every time you obtain a relic
    public static bool FreeMapTravel;

    // Extras (WeMod-style)
    public static bool InfiniteStars;
    public static bool AlwaysPotion;
    public static bool UpgradeRewards;     // singleplayer only
    public static int StrengthBonus;       // applied at the start of every combat
    public static int DexterityBonus;
    public static bool WeakenEnemies;
    public static bool FreeShop;
    public static int GoldMultiplier = 1;
    public static double GameSpeed = 1.0;

    private static string FilePath =>
        Path.Combine(OS.GetUserDataDir(), "mod_configs", "SpireTrainer.cfg");

    public static void Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            var map = new Dictionary<string, string>();
            foreach (var line in File.ReadAllLines(FilePath))
            {
                int i = line.IndexOf('=');
                if (i > 0) map[line[..i].Trim()] = line[(i + 1)..].Trim();
            }
            InfiniteEnergy = B(map, nameof(InfiniteEnergy));
            ExtraEnergyPerTurn = I(map, nameof(ExtraEnergyPerTurn));
            ExtraDrawPerTurn = I(map, nameof(ExtraDrawPerTurn));
            InfiniteHp = B(map, nameof(InfiniteHp));
            InfiniteBlock = B(map, nameof(InfiniteBlock));
            InfiniteGold = B(map, nameof(InfiniteGold));
            RareChance = Math.Clamp(I(map, nameof(RareChance)), 0, 100);
            ExtraRewardCards = Math.Clamp(I(map, nameof(ExtraRewardCards)), 0, 7);
            PowerOnly = B(map, nameof(PowerOnly));
            ExtraRelics = Math.Clamp(I(map, nameof(ExtraRelics)), 0, 5);
            FreeMapTravel = B(map, nameof(FreeMapTravel));
            InfiniteStars = B(map, nameof(InfiniteStars));
            AlwaysPotion = B(map, nameof(AlwaysPotion));
            UpgradeRewards = B(map, nameof(UpgradeRewards));
            StrengthBonus = Math.Clamp(I(map, nameof(StrengthBonus)), 0, 9999);
            DexterityBonus = Math.Clamp(I(map, nameof(DexterityBonus)), 0, 9999);
            WeakenEnemies = B(map, nameof(WeakenEnemies));
            FreeShop = B(map, nameof(FreeShop));
            GoldMultiplier = Math.Clamp(I(map, nameof(GoldMultiplier)), 1, 10);
            GameSpeed = map.TryGetValue(nameof(GameSpeed), out var gs)
                        && double.TryParse(gs, NumberStyles.Float, CultureInfo.InvariantCulture, out var g)
                ? Math.Clamp(g, 0.25, 5.0) : 1.0;
        }
        catch (Exception e)
        {
            Log.Warn($"[SpireTrainer] Failed to load settings: {e.Message}");
        }
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllLines(FilePath, new[]
            {
                $"{nameof(InfiniteEnergy)}={InfiniteEnergy}",
                $"{nameof(ExtraEnergyPerTurn)}={ExtraEnergyPerTurn}",
                $"{nameof(ExtraDrawPerTurn)}={ExtraDrawPerTurn}",
                $"{nameof(InfiniteHp)}={InfiniteHp}",
                $"{nameof(InfiniteBlock)}={InfiniteBlock}",
                $"{nameof(InfiniteGold)}={InfiniteGold}",
                $"{nameof(RareChance)}={RareChance}",
                $"{nameof(ExtraRewardCards)}={ExtraRewardCards}",
                $"{nameof(PowerOnly)}={PowerOnly}",
                $"{nameof(ExtraRelics)}={ExtraRelics}",
                $"{nameof(FreeMapTravel)}={FreeMapTravel}",
                $"{nameof(InfiniteStars)}={InfiniteStars}",
                $"{nameof(AlwaysPotion)}={AlwaysPotion}",
                $"{nameof(UpgradeRewards)}={UpgradeRewards}",
                $"{nameof(StrengthBonus)}={StrengthBonus}",
                $"{nameof(DexterityBonus)}={DexterityBonus}",
                $"{nameof(WeakenEnemies)}={WeakenEnemies}",
                $"{nameof(FreeShop)}={FreeShop}",
                $"{nameof(GoldMultiplier)}={GoldMultiplier}",
                $"{nameof(GameSpeed)}={GameSpeed.ToString(CultureInfo.InvariantCulture)}",
            });
        }
        catch (Exception e)
        {
            Log.Warn($"[SpireTrainer] Failed to save settings: {e.Message}");
        }
    }

    private static bool B(Dictionary<string, string> m, string k) =>
        m.TryGetValue(k, out var v) && bool.TryParse(v, out var b) && b;

    private static int I(Dictionary<string, string> m, string k) =>
        m.TryGetValue(k, out var v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;
}
