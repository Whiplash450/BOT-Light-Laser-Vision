using System.Collections.Generic;
using System.Reflection;
using BOT_Light_Laser_Vision.Configuration;
using BOT_Light_Laser_Vision.Services;
using EFT;
using HarmonyLib;
using SPT.Reflection.Patching;
using UnityEngine;

namespace BOT_Light_Laser_Vision.Patches;

public class BotSoundStimulusPatch : ModulePatch
{
    private static readonly List<BotOwner> s_BotBuffer = new(64);
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotEventHandler), nameof(BotEventHandler.PlaySound));
    }

    [PatchPrefix]
    private static void PatchPrefix(IPlayer person, Vector3 position, ref float power, AISoundType type)
    {
        if (!ModConfig.ModEnabled.Value || !ModConfig.MultiSensoryBoostEnabled.Value || person == null || person.IsAI)
        {
            return;
        }

        // Auditory cues reduce triangulation error for bots within hearing range
        int cueWeight = 1;
        if (type == AISoundType.gun)
        {
            cueWeight = 3; // Loud unsuppressed gunfire provides maximum acoustic cue
        }
        else if (type == AISoundType.silencedGun)
        {
            cueWeight = 2;
        }
        else if (type == AISoundType.step)
        {
            cueWeight = 1;
        }

        // Iterate over a thread-safe snapshot of active bots (zero scene hierarchy traversal)
        float rangeSqr = power * power;
        BotRegistry.CopyActiveBots(s_BotBuffer);
        for (int i = 0; i < s_BotBuffer.Count; i++)
        {
            var bot = s_BotBuffer[i];
            if (bot != null && (bot.Position - position).sqrMagnitude <= rangeSqr)
            {
                TriangulationService.RegisterSensoryCue(bot, cueWeight);
            }
        }
        s_BotBuffer.Clear();
    }
}
