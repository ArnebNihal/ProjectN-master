// ProjectN Water2 core defaults (replaces Deep Waters mod settings).

using DaggerfallWorkshop.Game;
using UnityEngine;

namespace DaggerfallWorkshop
{
    public static class ProjectNWaterConfig
    {
        public const float WaterDepth = 200f;
        public const float UnderwaterFogStrength = 0.5f;
        public const float UnderwaterFogDensityMaxAtMidpoint = 0.014f;
        public const float UnderwaterVisionDistanceAtDefault = 95f;
        public const float MinimumUnderwaterVisionDistance = 22f;
        public const float MaximumUnderwaterVisionDistance = 360f;
        public const float FogDistanceMultiplier = 0.8f;
        public const float SwimSpeedMultiplier = 1f;
        public const bool EnableSwimStroke = false;

        // Surface presentation settings (ported from Deep Waters). The alphas
        // are final opacity values for the top sheet and underside. At 0.5,
        // DarkerSurfaceWater uses the ProjectN daytime tint RGB.
        public static float WaterSurfaceTopAlpha = 0.36f;
        public static float WaterSurfaceBottomAlpha = 0.25f;
        public static float DarkerSurfaceWater = 0.5f;

        private static readonly Color NightUnderwaterFogTint = new Color(0.035f, 0.065f, 0.075f, 1f);

        public static float UnderwaterVisionDistance
        {
            get
            {
                return Mathf.Clamp(UnderwaterVisionDistanceAtDefault * FogDistanceMultiplier,
                    MinimumUnderwaterVisionDistance, MaximumUnderwaterVisionDistance);
            }
        }

        public static float UnderwaterFogDensityMax
        {
            get { return UnderwaterFogDensityMaxAtMidpoint / FogDistanceMultiplier; }
        }

        public static Color GetUnderwaterFogColor()
        {
            Color fogColor = new Color32(14, 25, 21, 255);
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null && gm.PlayerEnterExit != null && gm.PlayerEnterExit.UnderwaterFog != null)
                fogColor = gm.PlayerEnterExit.UnderwaterFog.waterFogColor;

            Color nightTint = NightUnderwaterFogTint;
            nightTint.a = fogColor.a;
            return Color.Lerp(nightTint, fogColor, GetDaylightFactor());
        }

        public static float GetDaylightFactor()
        {
            DaggerfallUnity dfu = DaggerfallUnity.Instance;
            if (dfu != null && dfu.WorldTime != null && dfu.WorldTime.Now.IsNight)
                return 0f;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            SunlightManager sunlight = gm != null ? gm.SunlightManager : null;
            return sunlight != null ? Mathf.Clamp01(sunlight.DaylightScale) : 1f;
        }

        public static bool IsLoadGraceActive()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || !gm.IsPlayingGame())
                return true;
            DaggerfallWorkshop.Game.Serialization.SaveLoadManager sl = DaggerfallWorkshop.Game.Serialization.SaveLoadManager.Instance;
            if (sl != null && sl.LoadInProgress)
                return true;
            return false;
        }
    }
}
