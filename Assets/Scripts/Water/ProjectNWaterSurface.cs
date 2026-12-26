// ProjectN Water2 core surface renderer.
// Shaders are derived from Deep Waters / Iliac Puddle No More (MIT, jet082).

using DaggerfallConnect.Arena2;
using DaggerfallWorkshop.Game;
using UnityEngine;
using UnityEngine.Rendering;

namespace DaggerfallWorkshop
{
    /// <summary>
    /// Renders the ocean surface above the terrain-owned seabed. A single
    /// tile-sized quad per water-bearing tile is enough: where land is higher
    /// than sea level, the opaque terrain depth-occludes the water plane.
    /// </summary>
    public static class ProjectNWaterSurface
    {
        const string SurfaceRootName = "ProjectN_WaterSurface";
        const string TopName = "ProjectN_WaterSurface_Top";
        const string UndersideName = "ProjectN_WaterSurface_Underside";
        const float RenderYOffset = 0.03f;

        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int UndersideAlphaId = Shader.PropertyToID("_UndersideAlpha");
        static readonly int FogColorId = Shader.PropertyToID("_UnderwaterFogColor");
        static readonly int ColumnDepthId = Shader.PropertyToID("_WaterColumnDepth");
        static readonly int FogDepthId = Shader.PropertyToID("_WaterColumnFogDepth");
        static readonly int FogStrengthId = Shader.PropertyToID("_WaterColumnFogStrength");
        static readonly int VisionDistanceId = Shader.PropertyToID("_WaterSurfaceVisionDistance");
        static readonly int OpaqueStartId = Shader.PropertyToID("_SurfaceOpaqueFadeStart");
        static readonly int OpaqueEndId = Shader.PropertyToID("_SurfaceOpaqueFadeEnd");
        static readonly int DepthValidId = Shader.PropertyToID("_DeepWatersDepthValid");
        static readonly int UnderwaterGlobalId = Shader.PropertyToID("_DeepWatersUnderwater");
        static readonly int HorizonColorId = Shader.PropertyToID("_HorizonColor");
        static readonly int SrcBlendId = Shader.PropertyToID("_SrcBlend");
        static readonly int DstBlendId = Shader.PropertyToID("_DstBlend");
        static readonly int ZWriteId = Shader.PropertyToID("_ZWrite");
        static readonly int PlayerPositionId = Shader.PropertyToID("_DeepWatersPlayerPosition");
        static readonly int SceneTintId = Shader.PropertyToID("_DeepWatersSceneTint");

        static Material topMaterial;
        static Material undersideMaterial;
        static Mesh tileQuad;
        static Texture2D waterTexture;
        static bool installed;

        // Current ProjectN daytime tint at the DarkerSurfaceWater midpoint.
        static readonly Color SurfaceTint = new Color(0.16f, 0.38f, 0.46f, 1f);
        static readonly Color NightSurfaceTint = new Color(0.055f, 0.105f, 0.12f, 1f);
        static readonly Color LightSurfaceTint = new Color(0.622f, 0.721f, 0.757f, 1f);
        static readonly Color DarkSurfaceTint = new Color(0.088f, 0.209f, 0.253f, 1f);
        const float NightTopSurfaceAlphaBoost = 0.18f;
        const float MaximumUndersideVisionDistance = 36f;
        const float OpaqueTopSurfaceVisionDistance = 10000f;
        const float NearOpaqueTopSurfaceAlpha = 0.95f;

        public static void Install()
        {
            if (installed)
                return;
            installed = true;
            DaggerfallTerrain.OnPromoteTerrainData += HandlePromote;
            EnsureCameraDepth();
        }

        static void HandlePromote(DaggerfallTerrain sender, TerrainData terrainData)
        {
            if (sender == null || terrainData == null)
                return;

            Transform existing = sender.transform.Find(SurfaceRootName);
            if (!TileHasWater(sender))
            {
                if (existing != null)
                {
                    existing.gameObject.SetActive(false);
                    Object.Destroy(existing.gameObject);
                }
                return;
            }

            EnsureAssets();

            GameObject root = existing != null ? existing.gameObject : CreateSurfaceRoot(sender.transform);
            float oceanLocalY = (DaggerfallUnity.Instance.TerrainSampler.OceanElevation /
                                 DaggerfallUnity.Instance.TerrainSampler.MaxTerrainHeight) * terrainData.size.y;
            root.transform.localPosition = new Vector3(0f, oceanLocalY + RenderYOffset, 0f);
        }

        static bool TileHasWater(DaggerfallTerrain dfTerrain)
        {
            MapPixelData mapData = dfTerrain.MapData;
            if (mapData.heightmapSamples == null)
                return false;

            ITerrainSampler sampler = DaggerfallUnity.Instance.TerrainSampler;
            float threshold = sampler.OceanElevation / sampler.MaxTerrainHeight;
            float[,] heights = mapData.heightmapSamples;
            int h = heights.GetLength(0);
            int w = heights.GetLength(1);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (heights[y, x] <= threshold)
                        return true;
                }
            }
            return false;
        }

        static GameObject CreateSurfaceRoot(Transform terrainTransform)
        {
            float size = MapsFile.WorldMapTerrainDim * MeshReader.GlobalScale;
            if (tileQuad == null)
                tileQuad = BuildTileQuad(size);

            GameObject root = new GameObject(SurfaceRootName);
            root.transform.SetParent(terrainTransform, false);
            CreateRenderer(root.transform, TopName, topMaterial, true);
            CreateRenderer(root.transform, UndersideName, undersideMaterial, false);
            return root;
        }

        static void CreateRenderer(Transform parent, string name, Material material, bool top)
        {
            if (material == null)
                return;

            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = tileQuad;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        static Mesh BuildTileQuad(float size)
        {
            Mesh mesh = new Mesh { name = "ProjectN_WaterSurface_Quad" };
            // Slightly expand by half a render offset to avoid hairline seams.
            const float eps = 0.01f;
            mesh.vertices = new[]
            {
                new Vector3(-eps, 0f, -eps),
                new Vector3(size + eps, 0f, -eps),
                new Vector3(-eps, 0f, size + eps),
                new Vector3(size + eps, 0f, size + eps),
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(0f, 1f), new Vector2(1f, 1f),
            };
            // Winding faces up for the top (Cull Back) and is reversed by the
            // underside material's Cull Front.
            mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            mesh.RecalculateBounds();
            return mesh;
        }

        static void EnsureAssets()
        {
            if (topMaterial == null)
                topMaterial = CreateMaterial("DeepWaters/TransparentWaterSurfaceTop",
                    "Water/TransparentWaterSurfaceTop", true);
            if (undersideMaterial == null)
                undersideMaterial = CreateMaterial("DeepWaters/TransparentWaterSurfaceUnderside",
                    "Water/TransparentWaterSurfaceUnderside", false);
            EnsureCameraDepth();
        }

        static Material CreateMaterial(string shaderName, string resourcePath, bool top)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null)
                shader = Resources.Load<Shader>(resourcePath);
            if (shader == null)
            {
                Debug.LogError("[ProjectN Water] Shader not found: " + shaderName);
                return null;
            }

            Material m = new Material(shader) { name = "ProjectN.WaterSurface." + (top ? "Top" : "Underside") };
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
            if (m.HasProperty(SrcBlendId)) m.SetInt(SrcBlendId, (int)BlendMode.SrcAlpha);
            if (m.HasProperty(DstBlendId)) m.SetInt(DstBlendId, (int)BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty(ZWriteId)) m.SetInt(ZWriteId, 0);

            Color fogColor = ProjectNWaterConfig.GetUnderwaterFogColor();
            if (m.HasProperty(FogColorId)) m.SetColor(FogColorId, fogColor);
            if (m.HasProperty(HorizonColorId)) m.SetColor(HorizonColorId, fogColor);
            if (m.HasProperty(DepthValidId)) m.SetFloat(DepthValidId, 1f);
            ApplySharedWaterProperties(m);
            if (top)
                ApplyDynamicTopSettings(m);
            else
                ApplyDynamicUndersideSettings(m);

            // Do not use Daggerfall's archive-302 ocean texture. ProjectN
            // generates its own small ripple texture so the sea no longer reads
            // as the vanilla Daggerfall water sheet.
            if (waterTexture == null)
                waterTexture = BuildWaterTexture();
            if (waterTexture != null)
            {
                m.mainTexture = waterTexture;
                m.mainTextureScale = new Vector2(128f, 128f);
            }
            return m;
        }

        static Texture2D BuildWaterTexture()
        {
            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            tex.name = "ProjectN_WaterRipples";
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Bilinear;
            Color32[] pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    float v = (float)y / size;
                    float n = Mathf.PerlinNoise(u * 8f, v * 8f) * 0.55f +
                              Mathf.PerlinNoise(u * 23f + 4.7f, v * 23f + 1.3f) * 0.30f +
                              Mathf.PerlinNoise(u * 47f + 9.1f, v * 47f + 7.7f) * 0.15f;
                    n = Mathf.Clamp01(n);
                    float shade = Mathf.Lerp(0.62f, 1.08f, n);
                    pixels[y * size + x] = new Color(shade * 0.88f, shade, shade * 1.02f, 1f);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(true, true);
            return tex;
        }

        static void EnsureCameraDepth()
        {
            Camera cam = Camera.main;
            if (cam != null)
                cam.depthTextureMode |= DepthTextureMode.Depth;
        }

        public static void SetHorizonColor(Color color)
        {
            if (undersideMaterial == null)
                return;
            if (undersideMaterial.HasProperty(HorizonColorId))
                undersideMaterial.SetColor(HorizonColorId, color);
            ApplyDynamicUndersideSettings(undersideMaterial);
        }

        /// <summary>
        /// Per-frame surface presentation: daylight/night tint, top and
        /// underside opacity, shallow-water horizon fade, and the above-water
        /// scene tint global used by underwater billboards.
        /// </summary>
        public static void UpdatePresentation()
        {
            if (topMaterial == null && undersideMaterial == null)
                return;
            if (!GameManager.HasInstance)
            {
                Shader.SetGlobalColor(SceneTintId, new Color(1f, 1f, 1f, 0f));
                return;
            }

            ApplyDynamicTopSettings(topMaterial);
            ApplyDynamicUndersideSettings(undersideMaterial);
            ApplySceneTintGlobal();
        }

        static void ApplySharedWaterProperties(Material material)
        {
            if (material == null)
                return;

            if (material.HasProperty(FogColorId))
                material.SetColor(FogColorId, ProjectNWaterConfig.GetUnderwaterFogColor());
            if (material.HasProperty(ColumnDepthId))
                material.SetFloat(ColumnDepthId, Mathf.Max(1f, ProjectNWaterConfig.WaterDepth));
            if (material.HasProperty(FogDepthId))
                material.SetFloat(FogDepthId, Mathf.Max(2f,
                    ProjectNWaterConfig.WaterDepth * ProjectNWaterConfig.FogDistanceMultiplier));
            if (material.HasProperty(FogStrengthId))
                material.SetFloat(FogStrengthId, Mathf.Clamp01(ProjectNWaterConfig.UnderwaterFogStrength));
            if (material.HasProperty(PlayerPositionId))
                material.SetVector(PlayerPositionId, GetPlayerPositionForShader());
        }

        static void ApplyDynamicTopSettings(Material material)
        {
            if (material == null)
                return;

            ApplySharedWaterProperties(material);

            if (material.HasProperty(ColorId))
            {
                Color color = GetTimeAdjustedSurfaceTint();
                color.a = GetTimeAdjustedTopSurfaceAlpha();
                material.SetColor(ColorId, color);
            }
            if (material.HasProperty(ZWriteId))
                material.SetInt(ZWriteId, IsTopSurfaceNearOpaque() ? 1 : 0);
            if (material.HasProperty(VisionDistanceId))
                material.SetFloat(VisionDistanceId, GetTopSurfaceVisionDistanceForMaterial());
            if (material.HasProperty(OpaqueStartId))
                material.SetFloat(OpaqueStartId, 0f);
            if (material.HasProperty(OpaqueEndId))
                material.SetFloat(OpaqueEndId, GetTopSurfaceOpaqueFadeEnd());
        }

        static void ApplyDynamicUndersideSettings(Material material)
        {
            if (material == null)
                return;

            ApplySharedWaterProperties(material);

            if (material.HasProperty(ColorId))
            {
                Color color = GetTimeAdjustedSurfaceTint();
                color.a = 1f;
                material.SetColor(ColorId, color);
            }
            if (material.HasProperty(UndersideAlphaId))
                material.SetFloat(UndersideAlphaId, Mathf.Clamp01(ProjectNWaterConfig.WaterSurfaceBottomAlpha));

            // Near shore, pull the opaque horizon curtain outward so it does
            // not read as a hard dark strip at the waterline.
            float shallow = GetPlayerShallowWaterFactor();
            float curtainVision = GetTopSurfaceVisionDistance();
            if (material.HasProperty(OpaqueStartId))
                material.SetFloat(OpaqueStartId, curtainVision * Mathf.Lerp(1.7f, 4.0f, shallow));
            if (material.HasProperty(OpaqueEndId))
                material.SetFloat(OpaqueEndId, curtainVision * Mathf.Lerp(3.8f, 8.0f, shallow));
        }

        static float GetPlayerShallowWaterFactor()
        {
            GameManager gameManager = GameManager.HasInstance ? GameManager.Instance : null;
            if (gameManager == null || gameManager.PlayerObject == null)
                return 0f;

            Vector3 position = gameManager.PlayerObject.transform.position;
            ProjectNWaterColumn column;
            if (!ProjectNWaterWorld.TryGetWaterColumn(position.x, position.z, out column))
                return 0f;

            return 1f - Mathf.InverseLerp(3f, 12f, column.Depth);
        }

        static Color GetBaseSurfaceTint()
        {
            float d = Mathf.Clamp01(ProjectNWaterConfig.DarkerSurfaceWater);
            return d <= 0.5f
                ? Color.Lerp(LightSurfaceTint, SurfaceTint, d / 0.5f)
                : Color.Lerp(SurfaceTint, DarkSurfaceTint, (d - 0.5f) / 0.5f);
        }

        static Color GetTimeAdjustedSurfaceTint()
        {
            return Color.Lerp(NightSurfaceTint, GetBaseSurfaceTint(), ProjectNWaterConfig.GetDaylightFactor());
        }

        static float GetTimeAdjustedTopSurfaceAlpha()
        {
            return Mathf.Clamp01(ProjectNWaterConfig.WaterSurfaceTopAlpha +
                (1f - ProjectNWaterConfig.GetDaylightFactor()) * NightTopSurfaceAlphaBoost);
        }

        static float GetTopSurfaceVisionDistance()
        {
            return Mathf.Min(ProjectNWaterConfig.UnderwaterVisionDistance, MaximumUndersideVisionDistance);
        }

        static float GetTopSurfaceVisionDistanceForMaterial()
        {
            if (IsTopSurfaceNearOpaque())
                return OpaqueTopSurfaceVisionDistance;
            return ProjectNWaterConfig.UnderwaterVisionDistance;
        }

        static float GetTopSurfaceOpaqueFadeEnd()
        {
            return Mathf.Max(1f, ProjectNWaterConfig.UnderwaterVisionDistance * 0.55f);
        }

        static Vector4 GetPlayerPositionForShader()
        {
            GameManager gameManager = GameManager.HasInstance ? GameManager.Instance : null;
            Vector3 position;
            if (gameManager != null && gameManager.PlayerObject != null)
            {
                position = gameManager.PlayerObject.transform.position;
            }
            else
            {
                Camera camera = Camera.main;
                position = camera != null ? camera.transform.position : Vector3.zero;
            }
            return new Vector4(position.x, position.y, position.z, 1f);
        }

        static bool IsTopSurfaceNearOpaque()
        {
            return GetTimeAdjustedTopSurfaceAlpha() >= NearOpaqueTopSurfaceAlpha;
        }

        static void ApplySceneTintGlobal()
        {
            Color tint = new Color(1f, 1f, 1f, 0f);
            GameManager gameManager = GameManager.HasInstance ? GameManager.Instance : null;
            Camera camera = gameManager != null ? gameManager.MainCamera : null;
            float oceanY;
            if (gameManager != null && gameManager.IsPlayingGame() && camera != null &&
                ProjectNWaterWorld.TryGetCachedOceanSurfaceWorldY(out oceanY) &&
                camera.transform.position.y > oceanY)
            {
                tint = GetTimeAdjustedSurfaceTint();
                tint.a = 1f;
            }
            Shader.SetGlobalColor(SceneTintId, tint);
        }

        // Keep the depth texture and above/below flag current for any camera
        // that becomes active after startup.
        public static void UpdateGlobals(Camera cam, float oceanWorldY)
        {
            if (cam == null)
                return;
            cam.depthTextureMode |= DepthTextureMode.Depth;
            float underwater = cam.transform.position.y <= oceanWorldY + 0.03f ? 1f : 0f;
            Shader.SetGlobalFloat(UnderwaterGlobalId, underwater);
        }
    }
}
