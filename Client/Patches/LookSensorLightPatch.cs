using System.Reflection;
using BOT_Light_Laser_Vision.Configuration;
using BOT_Light_Laser_Vision.Models;
using BOT_Light_Laser_Vision.Services;
using EFT;
using HarmonyLib;
using SPT.Reflection.Patching;
using UnityEngine;

namespace BOT_Light_Laser_Vision.Patches;

public class LookSensorLightPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(EnemyInfo), nameof(EnemyInfo.CheckLookEnemy), new[] { typeof(LookAllDataClass), typeof(float) });
    }

    [PatchPrefix]
    private static bool PatchPrefix(EnemyInfo __instance)
    {
        if (!ModConfig.ModEnabled.Value || __instance?.Owner == null || __instance.Person == null || __instance.Person.IsAI)
        {
            return true;
        }

        BotOwner bot = __instance.Owner;

        // 1. If bot is currently suffering from NVG tube shutdown blackout, line of sight fails
        if (LightDetectionService.IsBotBlind(bot.Id))
        {
            __instance.SetCanShoot(false);
            __instance.SetVisible(false);
            return false; // Skip vanilla/SAIN vision check while blinded
        }

        return true;
    }

    [PatchPostfix]
    private static void PatchPostfix(EnemyInfo __instance)
    {
        if (!ModConfig.ModEnabled.Value || __instance?.Owner == null || __instance.Person == null || __instance.Person.IsAI)
        {
            return;
        }

        BotOwner bot = __instance.Owner;
        Player from = bot.GetPlayer;
        Player to = __instance.Person as Player;
        if (from == null || to == null)
        {
            return;
        }

        // Evaluate NVG Profile
        NVGProfile nvgProfile = NVGProfile.EvaluateBotNVG(bot);

        // Process Light and Laser Reaction even if target is not yet directly visible
        LightDetectionService.EvaluateBotLightReaction(bot, to, nvgProfile);

        // Distance clamps only need to clear visibility when bot currently sees or can shoot target
        if (!__instance.IsVisible && !__instance.CanShoot)
        {
            return;
        }

        float dist = Vector3.Distance(from.Position, to.Position);

        // 2. Weather & NVG Distance Clamping for Bots with NVG
        if (ModConfig.NvgDistanceScalingEnabled.Value && nvgProfile.Tier != NVGQualityTier.None)
        {
            // Severe rain / snow storm clamps ambient sight down to 15m
            if (AmbientLightService.IsSevereWeatherActive())
            {
                if (dist > ModConfig.RainSnowNvgDistanceCap.Value && !LightDetectionService.IsAnyDeviceActive())
                {
                    __instance.SetCanShoot(false);
                    __instance.SetVisible(false);
                    return;
                }
            }
            else if (dist > nvgProfile.AmbientVisionDistance && !LightDetectionService.IsAnyDeviceActive())
            {
                __instance.SetCanShoot(false);
                __instance.SetVisible(false);
                return;
            }
        }
        // 3. Naked Eye, Mounted Rogue, and Stationary Weapon Night Vision Clamping
        else if (nvgProfile.Tier == NVGQualityTier.None && AmbientLightService.IsNighttime())
        {
            bool isRogue = bot.Profile?.Info?.Settings?.Role == WildSpawnType.exUsec;
            bool isMounted = IsMountedOnStationaryWeapon(bot, from);

            // A. Hard ceiling for mounted Rogues at night (100m cap)
            if (isRogue && isMounted)
            {
                float rogueCap = ModConfig.MountedRogueVisionCap.Value;
                if (dist > rogueCap)
                {
                    __instance.SetCanShoot(false);
                    __instance.SetVisible(false);
                    return;
                }
            }
            // B. General stationary weapon night distance clamp for standard bots
            else if (isMounted && ModConfig.StationaryWeaponNightClampingEnabled.Value)
            {
                float stationaryCap = ModConfig.StationaryWeaponNightDistanceCap.Value;
                if (dist > stationaryCap)
                {
                    __instance.SetCanShoot(false);
                    __instance.SetVisible(false);
                    return;
                }
            }

            // C. Comparative ambient light check for naked-eye vision (scales with moonlight & glare)
            if (ModConfig.EnableComparativeLightCheck.Value && !LightDetectionService.IsAnyDeviceActive())
            {
                float baseCap = ModConfig.NakedEyeNightDistanceCap.Value;
                float hardCeiling = (isRogue && isMounted) ? ModConfig.MountedRogueVisionCap.Value : 85.0f;

                float maxAllowedSight = AmbientLightService.CalculateEffectiveSightDistance(
                    from.Position,
                    to.Position,
                    baseCap,
                    hardCeiling
                );

                if (dist > maxAllowedSight)
                {
                    __instance.SetCanShoot(false);
                    __instance.SetVisible(false);
                    return;
                }
            }
        }
    }

    private static bool IsMountedOnStationaryWeapon(BotOwner bot, Player player)
    {
        if (player == null)
        {
            return false;
        }

        try
        {
            if (player.OnHisWayToOperateStationaryWeapon)
            {
                return true;
            }

            if (player.HandsController != null)
            {
                string controllerName = player.HandsController.GetType().Name;
                if (controllerName.IndexOf("Stationary", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }

                if (player.HandsController is Player.ItemHandsController itemHands && itemHands.Item != null)
                {
                    string itemName = itemHands.Item.ShortName?.ToLower() ?? string.Empty;
                    string templateId = itemHands.Item.TemplateId.ToString();
                    if (templateId == "5d52cc5a86f77405c45388c4" || templateId == "5d52cc6b86f77405c45388c7" ||
                        itemName.Contains("nsv") || itemName.Contains("ags") || itemName.Contains("utes"))
                    {
                        return true;
                    }
                }
            }
        }
        catch
        {
            // Fall back
        }

        return false;
    }
}
