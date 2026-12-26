// ProjectN Water2 underwater fog / camera hook.
// Derived from Deep Waters / Iliac Puddle No More (MIT, jet082).

using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using UnityEngine;

namespace DeepWaters
{
    /// <summary>
    /// Owns the per-camera underwater presentation and the image effect that
    /// fogs exterior scenes below the ocean surface.
    /// </summary>
    internal class ProjectNUnderwaterFogDriver : MonoBehaviour
    {
        static readonly int GlobalUnderwaterProperty = Shader.PropertyToID("_DeepWatersUnderwater");
        static readonly int GlobalWaterSurfaceYProperty = Shader.PropertyToID("_DeepWatersWaterSurfaceY");
        static readonly int ProjectNOceanYProperty = Shader.PropertyToID("_ProjectNOceanY");

        Camera hookedCamera;
        ProjectNUnderwaterFogEffect hookedEffect;
        WaterSurfaceDepthTextureEnabler hookedDepthEnabler;
        bool addedMainDepth;
        const float WaterDepthRelevanceHeightMeters = 30f;
        const float CliffWaterDepthMaxHeightMeters = 120f;
        const int WaterProximityTileRadius = 3;

        void LateUpdate()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.MainCamera == null)
            {
                SetGlobals(false, 0f);
                Shader.SetGlobalFloat(ProjectNOceanYProperty, -99999f);
                if (hookedEffect != null)
                    hookedEffect.enabled = false;
                addedMainDepth = false;
                return;
            }

            float globalOceanY;
            if (!ProjectNWaterWorld.TryGetCachedOceanSurfaceWorldY(out globalOceanY))
                globalOceanY = -99999f;
            Shader.SetGlobalFloat(ProjectNOceanYProperty, globalOceanY);

            // Presentation (day/night tint and scene globals) is independent of
            // depth usage and must keep updating even in high inland towns.
            ProjectNWaterSurface.UpdatePresentation();

            bool waterRelevant = ShouldRequireDepthTexture(gm);
            if (waterRelevant)
            {
                EnsureCameraHooks(gm.MainCamera);
                EnsureAllCameraHooks(gm.MainCamera);

                float oceanY;
                bool underwater = TryGetUnderwaterPresentation(gm, gm.MainCamera, out oceanY);
                if ((gm.MainCamera.depthTextureMode & DepthTextureMode.Depth) == 0)
                {
                    gm.MainCamera.depthTextureMode |= DepthTextureMode.Depth;
                    addedMainDepth = true;
                }
                else
                {
                    addedMainDepth = false;
                }
                if (hookedEffect != null)
                    hookedEffect.enabled = underwater;

                if (underwater)
                    ProjectNWaterSurface.SetHorizonColor(ProjectNUnderwaterFogEffect.ComputeHorizonAmbientColor(oceanY, gm.MainCamera.transform.position.y));
                else
                    ProjectNWaterSurface.SetHorizonColor(ProjectNWaterConfig.GetUnderwaterFogColor());
            }
            else
            {
                // Only release the depth bit if this driver added it. Other
                // camera effects may legitimately own DepthTextureMode.Depth.
                if (addedMainDepth)
                {
                    gm.MainCamera.depthTextureMode &= ~DepthTextureMode.Depth;
                    addedMainDepth = false;
                }
                if (hookedEffect != null)
                    hookedEffect.enabled = false;
            }
        }

        void EnsureCameraHooks(Camera camera)
        {
            if (hookedCamera == camera && hookedEffect != null && hookedDepthEnabler != null)
                return;
            hookedCamera = camera;
            EnsureCameraHook(camera);
            hookedDepthEnabler = camera.GetComponent<WaterSurfaceDepthTextureEnabler>();
            hookedEffect = camera.GetComponent<ProjectNUnderwaterFogEffect>();
        }

        static void EnsureAllCameraHooks(Camera mainCamera)
        {
            Camera[] cameras = Camera.allCameras;
            for (int i = 0; i < cameras.Length; i++)
            {
                Camera camera = cameras[i];
                if (camera == null || camera == mainCamera || !camera.isActiveAndEnabled)
                    continue;
                if (camera.cullingMask == 0)
                    continue; // DFU sky camera must not go through an image effect
                EnsureCameraHook(camera);
            }
        }

        static void EnsureCameraHook(Camera camera)
        {
            if (camera == null)
                return;
            if (camera.GetComponent<WaterSurfaceDepthTextureEnabler>() == null)
                camera.gameObject.AddComponent<WaterSurfaceDepthTextureEnabler>();
            if (camera.GetComponent<ProjectNUnderwaterFogEffect>() == null)
                camera.gameObject.AddComponent<ProjectNUnderwaterFogEffect>();
        }

        internal static bool ShouldRequireDepthTexture(GameManager gm)
        {
            if (gm == null || !gm.IsPlayingGame() ||
                gm.PlayerEnterExit == null || gm.PlayerEnterExit.IsPlayerInside)
                return false;

            Camera camera = gm.MainCamera;
            if (camera == null)
                return false;

            if (TryGetUnderwaterPresentation(gm, camera, out _))
                return true;

            float oceanY;
            if (!ProjectNWaterWorld.TryGetCachedOceanSurfaceWorldY(out oceanY))
                return false;

            // Only pay for the depth-texture copy when actually underwater or
            // near sea level at the coast. Inland/high-elevation towns do not
            // need it even though the camera uses deferred shading.
            float heightAboveOcean = camera.transform.position.y - oceanY;
            if (heightAboveOcean <= WaterDepthRelevanceHeightMeters)
                return true;

            // A cliff town can still look down on the ocean. Keep depth for
            // moderately high viewpoints when a water tile is within streaming
            // range, but avoid re-enabling it for very high inland cities.
            return heightAboveOcean <= CliffWaterDepthMaxHeightMeters &&
                   HasWaterTerrainNearby(gm, WaterProximityTileRadius);
        }

        static bool HasWaterTerrainNearby(GameManager gm, int radius)
        {
            StreamingWorld sw = gm != null ? gm.StreamingWorld : null;
            if (sw == null)
                return false;

            int centerX = sw.MapPixelX;
            int centerY = sw.MapPixelY;
            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    GameObject terrainObject = sw.GetTerrainFromPixel(centerX + dx, centerY + dy);
                    if (terrainObject == null)
                        continue;
                    DaggerfallTerrain dfTerrain = terrainObject.GetComponent<DaggerfallTerrain>();
                    if (dfTerrain != null && dfTerrain.MapData.hasOceanBathymetry)
                        return true;
                }
            }
            return false;
        }

        internal static bool TryGetUnderwaterPresentation(GameManager gm, Camera camera, out float oceanSurfaceY)
        {
            oceanSurfaceY = 0f;
            if (gm == null || !gm.IsPlayingGame() || gm.PlayerEnterExit == null || gm.PlayerEnterExit.IsPlayerInside)
                return false;
            if (camera != null &&
                ProjectNWaterWorld.TryGetWaterSurfaceWorldY(camera.transform.position.x,
                    camera.transform.position.z, out oceanSurfaceY))
            {
                // ocean surface
            }
            else if (!ProjectNWaterWorld.TryGetCachedOceanSurfaceWorldY(out oceanSurfaceY))
                return false;

            // Match the surface shaders' geometric clip plane (quad sits at
            // ocean + 0.03 with a 0.02 clip margin).
            if (camera != null && camera.transform.position.y <= oceanSurfaceY + 0.03f)
                return true;

            Vector3 head;
            if (IsExteriorSwimming(gm) && TryGetPlayerHeadPosition(gm, out head) &&
                head.y <= oceanSurfaceY - 0.15f)
                return true;

            if (TryGetPlayerHeadPosition(gm, out head) && head.y <= oceanSurfaceY - 0.25f)
            {
                ProjectNWaterColumn column;
                if (ProjectNWaterWorld.TryGetWaterColumn(head.x, head.z, out column) &&
                    column.Depth > 0.25f)
                    return true;
            }
            return false;
        }

        internal static bool IsExteriorSwimming(GameManager gm)
        {
            if (gm == null)
                return false;
            if (gm.PlayerEnterExit != null && gm.PlayerEnterExit.IsPlayerSwimming)
                return true;
            PlayerMotor motor = gm.PlayerMotor;
            return motor != null &&
                   (motor.IsSwimming || motor.OnExteriorWater == PlayerMotor.OnExteriorWaterMethod.Swimming);
        }

        static bool TryGetPlayerHeadPosition(GameManager gm, out Vector3 head)
        {
            head = Vector3.zero;
            GameObject player = gm != null ? gm.PlayerObject : null;
            if (player == null)
                return false;
            head = player.transform.position;
            head.y += (76 * MeshReader.GlobalScale) - 0.95f;
            return true;
        }

        static void SetGlobals(bool underwater, float oceanY)
        {
            Shader.SetGlobalFloat(GlobalUnderwaterProperty, underwater ? 1f : 0f);
            Shader.SetGlobalFloat(GlobalWaterSurfaceYProperty, oceanY);
        }

        internal static void ApplyUnderwaterGlobalsForCamera(GameManager gm, Camera camera)
        {
            float oceanY;
            bool underwater = TryGetUnderwaterPresentation(gm, camera, out oceanY);
            SetGlobals(underwater, oceanY);
        }
    }

    [RequireComponent(typeof(Camera))]
    internal class ProjectNUnderwaterFogEffect : MonoBehaviour
    {
        static readonly int FogColorProperty = Shader.PropertyToID("_UnderwaterFogColor");
        static readonly int FogStrengthProperty = Shader.PropertyToID("_FogStrength");
        static readonly int VisionDistanceProperty = Shader.PropertyToID("_VisionDistance");
        static readonly int DepthDarkeningStartProperty = Shader.PropertyToID("_DepthDarkeningStart");
        static readonly int DepthDarkeningEndProperty = Shader.PropertyToID("_DepthDarkeningEnd");
        static readonly int WaterSurfaceYProperty = Shader.PropertyToID("_WaterSurfaceY");
        static readonly int CameraUnderwaterProperty = Shader.PropertyToID("_CameraUnderwater");
        static readonly int RayBottomLeftProperty = Shader.PropertyToID("_DeepWatersRayBL");
        static readonly int RayBottomRightProperty = Shader.PropertyToID("_DeepWatersRayBR");
        static readonly int RayTopLeftProperty = Shader.PropertyToID("_DeepWatersRayTL");
        static readonly int RayTopRightProperty = Shader.PropertyToID("_DeepWatersRayTR");
        static readonly int AbsorptionColorProperty = Shader.PropertyToID("_AbsorptionColor");
        static readonly int ScatterColorProperty = Shader.PropertyToID("_ScatterColor");
        static readonly int ScatterStrengthProperty = Shader.PropertyToID("_ScatterStrength");
        static readonly int DeepWaterColorProperty = Shader.PropertyToID("_DeepWaterColor");

        const float DepthDarkeningStart = 6f;
        const float DepthDarkeningEndMin = 55f;
        const float DepthDarkeningEndMax = 110f;
        const float MaximumVisionDistance = 360f;

        static readonly Color DefaultAbsorption = new Color(1.80f, 1.25f, 1.05f, 1f);
        static readonly Color DefaultScatter = new Color(0.090f, 0.165f, 0.155f, 1f);
        static readonly Color DefaultDeepWaterColor = new Color(0.012f, 0.022f, 0.026f, 1f);
        static readonly Color NightScatter = new Color(0.020f, 0.040f, 0.045f, 1f);
        static readonly Color NightDeepWaterColor = new Color(0.003f, 0.006f, 0.009f, 1f);

        Camera targetCamera;
        Material material;

        internal static Color ComputeHorizonAmbientColor(float oceanSurfaceY, float cameraY)
        {
            float fogStrength = Mathf.Clamp01(ProjectNWaterConfig.UnderwaterFogStrength);
            Color dfuWater = ProjectNWaterConfig.GetUnderwaterFogColor();
            float dfuLuma = dfuWater.r * 0.299f + dfuWater.g * 0.587f + dfuWater.b * 0.114f;
            Color dfuTeal = new Color(dfuLuma * 0.60f, dfuLuma * 0.95f, dfuLuma * 0.85f, 1f);
            Color scatter = Color.Lerp(DefaultScatter, dfuTeal, 0.25f);
            Color deepWater = DefaultDeepWaterColor;
            float daylight = ProjectNWaterConfig.GetDaylightFactor();
            scatter = Color.Lerp(NightScatter, scatter, daylight);
            deepWater = Color.Lerp(NightDeepWaterColor, deepWater, daylight);

            float cameraDepthBelow = Mathf.Max(0f, oceanSurfaceY - cameraY);
            float depthDarkeningEnd = Mathf.Clamp(ProjectNWaterConfig.WaterDepth * 0.75f,
                DepthDarkeningEndMin, DepthDarkeningEndMax);
            float t = Mathf.Clamp01((cameraDepthBelow - DepthDarkeningStart) /
                                    Mathf.Max(0.001f, depthDarkeningEnd - DepthDarkeningStart));
            float depthDarkening = t * t * (3f - 2f * t);
            return Color.Lerp(scatter, deepWater, Mathf.Clamp01(depthDarkening * 0.85f + fogStrength * 0.18f));
        }

        void OnEnable()
        {
            targetCamera = GetComponent<Camera>();
        }

        void OnDestroy()
        {
            if (material != null)
            {
                Destroy(material);
                material = null;
            }
        }

        void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            float oceanSurfaceY;
            if (!ShouldApply(out oceanSurfaceY))
            {
                Graphics.Blit(source, destination);
                return;
            }
            Material fogMaterial = GetMaterial();
            if (fogMaterial == null)
            {
                Graphics.Blit(source, destination);
                return;
            }
            ConfigureMaterial(fogMaterial, oceanSurfaceY);
            Graphics.Blit(source, destination, fogMaterial);
        }

        bool ShouldApply(out float oceanSurfaceY)
        {
            oceanSurfaceY = 0f;
            GameManager gm = GameManager.Instance;
            if (gm == null || !gm.IsPlayingGame() || gm.PlayerEnterExit == null || gm.PlayerEnterExit.IsPlayerInside)
                return false;
            return ProjectNUnderwaterFogDriver.TryGetUnderwaterPresentation(gm, targetCamera, out oceanSurfaceY);
        }

        Material GetMaterial()
        {
            if (material != null)
                return material;
            Shader shader = Shader.Find("DeepWaters/UnderwaterDistanceFog");
            if (shader == null)
                shader = Resources.Load<Shader>("Water/UnderwaterDistanceFog");
            if (shader == null)
            {
                Debug.LogError("[ProjectN Water] DeepWaters/UnderwaterDistanceFog shader not found.");
                enabled = false;
                return null;
            }
            material = new Material(shader) { name = "ProjectN.UnderwaterDistanceFog" };
            material.hideFlags = HideFlags.HideAndDontSave;
            return material;
        }

        void ConfigureMaterial(Material m, float oceanSurfaceY)
        {
            float fogStrength = Mathf.Clamp01(ProjectNWaterConfig.UnderwaterFogStrength);
            float visionDistance = Mathf.Clamp(ProjectNWaterConfig.UnderwaterVisionDistance,
                ProjectNWaterConfig.MinimumUnderwaterVisionDistance, MaximumVisionDistance);
            float depthDarkeningEnd = Mathf.Clamp(ProjectNWaterConfig.WaterDepth * 0.75f,
                DepthDarkeningEndMin, DepthDarkeningEndMax);

            m.SetColor(FogColorProperty, ProjectNWaterConfig.GetUnderwaterFogColor());
            m.SetFloat(FogStrengthProperty, fogStrength);
            m.SetFloat(VisionDistanceProperty, visionDistance);
            m.SetFloat(DepthDarkeningStartProperty, DepthDarkeningStart);
            m.SetFloat(DepthDarkeningEndProperty, depthDarkeningEnd);
            m.SetFloat(WaterSurfaceYProperty, oceanSurfaceY);
            m.SetFloat(CameraUnderwaterProperty, 1f);

            m.SetColor(AbsorptionColorProperty, DefaultAbsorption);
            Color dfuWater = ProjectNWaterConfig.GetUnderwaterFogColor();
            float dfuLuma = dfuWater.r * 0.299f + dfuWater.g * 0.587f + dfuWater.b * 0.114f;
            Color dfuTeal = new Color(dfuLuma * 0.60f, dfuLuma * 0.95f, dfuLuma * 0.85f, 1f);
            Color scatter = Color.Lerp(DefaultScatter, dfuTeal, 0.25f);
            float daylight = ProjectNWaterConfig.GetDaylightFactor();
            scatter = Color.Lerp(NightScatter, scatter, daylight);
            m.SetColor(ScatterColorProperty, scatter);
            m.SetFloat(ScatterStrengthProperty, Mathf.Lerp(0.85f, 1.30f, fogStrength));
            m.SetColor(DeepWaterColorProperty, Color.Lerp(NightDeepWaterColor, DefaultDeepWaterColor, daylight));
            SetCameraRays(m);
        }

        void SetCameraRays(Material m)
        {
            if (targetCamera == null)
                return;
            float fovY = targetCamera.fieldOfView * Mathf.Deg2Rad;
            float halfHeight = Mathf.Tan(fovY * 0.5f);
            float halfWidth = halfHeight * targetCamera.aspect;
            Transform t = targetCamera.transform;
            Vector3 forward = t.forward, right = t.right, up = t.up;
            m.SetVector(RayBottomLeftProperty, RayVector(forward + right * (-halfWidth) + up * (-halfHeight)));
            m.SetVector(RayBottomRightProperty, RayVector(forward + right * (+halfWidth) + up * (-halfHeight)));
            m.SetVector(RayTopLeftProperty, RayVector(forward + right * (-halfWidth) + up * (+halfHeight)));
            m.SetVector(RayTopRightProperty, RayVector(forward + right * (+halfWidth) + up * (+halfHeight)));
        }

        static Vector4 RayVector(Vector3 r)
        {
            return new Vector4(r.x, r.y, r.z, 0f);
        }
    }

    [RequireComponent(typeof(Camera))]
    internal class WaterSurfaceDepthTextureEnabler : MonoBehaviour
    {
        Camera targetCamera;
        bool addedDepth;

        void Awake()
        {
            targetCamera = GetComponent<Camera>();
        }

        void OnPreCull()
        {
            if (targetCamera == null)
                targetCamera = GetComponent<Camera>();
            GameManager gm = GameManager.Instance;
            if (targetCamera == null || gm == null)
                return;
            if (ProjectNUnderwaterFogDriver.ShouldRequireDepthTexture(gm))
            {
                if ((targetCamera.depthTextureMode & DepthTextureMode.Depth) == 0)
                {
                    targetCamera.depthTextureMode |= DepthTextureMode.Depth;
                    addedDepth = true;
                }
            }
            else if (addedDepth)
            {
                targetCamera.depthTextureMode &= ~DepthTextureMode.Depth;
                addedDepth = false;
            }
            ProjectNUnderwaterFogDriver.ApplyUnderwaterGlobalsForCamera(gm, targetCamera);
        }
    }
}
