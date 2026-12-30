using System.Reflection;
using BOT_Light_Laser_Vision.Services;
using EFT;
using HarmonyLib;
using SPT.Reflection.Patching;

namespace BOT_Light_Laser_Vision.Patches;

public class RaidStartCleanupPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(GameWorld), nameof(GameWorld.OnGameStarted));
    }

    [PatchPostfix]
    private static void PatchPostfix()
    {
        BotRegistry.Clear();
        LightDetectionService.ClearAll();
        TriangulationService.ClearAll();
    }
}
