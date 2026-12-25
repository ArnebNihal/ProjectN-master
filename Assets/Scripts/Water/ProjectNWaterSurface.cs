// ProjectN Water2 core surface renderer.
// Shaders are derived from Deep Waters / Iliac Puddle No More (MIT, jet082).

using DaggerfallConnect.Arena2;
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

        static Material topMaterial;
        static Material undersideMaterial;
        static Mesh tileQuad;
        static Texture2D waterTexture;
        static bool installed;

        static readonly Color SurfaceTint = new Color(0.16f, 0.38f, 0.46f, 0.42f);
        static readonly Color WaterFogColor = new Color(0.035f, 0.085f, 0.10f, 1f);
        const float VisionDistance = 70f;
        const float WaterDepthSetting = 200f;
        const float FogDistanceMultiplier = 0.8f;
        const float TopAlpha = 0.36f;
        const float BottomAlpha = 0.25f;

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

            Color tint = SurfaceTint;
            tint.a = top ? TopAlpha : 1f;
            if (m.HasProperty(ColorId)) m.SetColor(ColorId, tint);
            if (m.HasProperty(UndersideAlphaId)) m.SetFloat(UndersideAlphaId, BottomAlpha);
            if (m.HasProperty(FogColorId)) m.SetColor(FogColorId, WaterFogColor);
            if (m.HasProperty(HorizonColorId)) m.SetColor(HorizonColorId, WaterFogColor);
            if (m.HasProperty(ColumnDepthId)) m.SetFloat(ColumnDepthId, WaterDepthSetting);
            if (m.HasProperty(FogDepthId)) m.SetFloat(FogDepthId, Mathf.Max(2f, WaterDepthSetting * FogDistanceMultiplier));
            if (m.HasProperty(FogStrengthId)) m.SetFloat(FogStrengthId, 1f);
            if (m.HasProperty(VisionDistanceId)) m.SetFloat(VisionDistanceId, VisionDistance);
            if (m.HasProperty(OpaqueStartId)) m.SetFloat(OpaqueStartId, 0f);
            if (m.HasProperty(OpaqueEndId)) m.SetFloat(OpaqueEndId, VisionDistance * 0.55f);
            if (m.HasProperty(DepthValidId)) m.SetFloat(DepthValidId, 1f);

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
            if (undersideMaterial != null && undersideMaterial.HasProperty(HorizonColorId))
                undersideMaterial.SetColor(HorizonColorId, color);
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
