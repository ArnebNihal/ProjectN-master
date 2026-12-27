// ProjectN Water2 core bootstrap. Terrain owns the seabed; no mod loading.

using System.IO;
using DaggerfallConnect.Arena2;
using UnityEngine;

namespace DaggerfallWorkshop
{
    /// <summary>
    /// Installs the core terrain-water systems before the streaming world
    /// starts generating terrain.
    /// </summary>
    public static class ProjectNWaterBootstrap
    {
        public static bool Initialized { get; private set; }
        public static ProjectNTerrainSampler Sampler { get; private set; }

        public static void Initialize()
        {
            DaggerfallUnity dfu = DaggerfallUnity.Instance;
            if (dfu == null)
                return;

            // The water core always owns the terrain sampler. If WOD is ported
            // later it replaces the base height provider inside this sampler.
            if (dfu.TerrainSampler is ProjectNTerrainSampler)
                Sampler = (ProjectNTerrainSampler)dfu.TerrainSampler;
            else
            {
                Sampler = new ProjectNTerrainSampler();
                dfu.TerrainSampler = Sampler;
            }

            ProjectNWodTerrain.Initialize();
            if (ProjectNWodTerrain.Enabled)
            {
                // The existing bake describes ProjectN's old coastline. Until a
                // WOD-conditioned bake exists, keep the provider-based coast
                // fallback instead of blending to a stale shelf field.
                ProjectNCoastDistance.Reset();
                Debug.Log("[ProjectN Water] Coarse coast bake disabled while WOD terrain is active.");
            }
            else if (!ProjectNCoastDistance.IsLoaded)
            {
                LoadCoastDistance(dfu);
            }

            ProjectNWaterWorld.ClearCaches();
            ProjectNWaterDriver.Install();

            if (Initialized)
                return;
            Initialized = true;

            Debug.Log("[ProjectN Water] Core initialized: sampler=" + dfu.TerrainSampler.GetType().Name +
                      " version=" + dfu.TerrainSampler.Version +
                      " world=" + MapsFile.WorldWidth + "x" + MapsFile.WorldHeight +
                      " oceanElevation=" + dfu.TerrainSampler.OceanElevation.ToString("F2") +
                      " maxHeight=" + dfu.TerrainSampler.MaxTerrainHeight.ToString("F2") +
                      " verticalRebase=" + ProjectNTerrainSampler.VerticalRebase.ToString("F1") +
                      " coastBake=" + ProjectNCoastDistance.IsLoaded +
                      " wod=" + ProjectNWodTerrain.Enabled + ".");
        }

        static void LoadCoastDistance(DaggerfallUnity dfu)
        {
            if (string.IsNullOrEmpty(dfu.MapsPath))
                return;

            string path = Path.Combine(dfu.MapsPath, "Water", "DistanceBake.bytes");
            if (!File.Exists(path))
            {
                Debug.LogWarning("[ProjectN Water] Missing " + path + "; far coast distance will use the fallback.");
                return;
            }

            ProjectNCoastDistance.TryLoadFile(path);
        }
    }
}
