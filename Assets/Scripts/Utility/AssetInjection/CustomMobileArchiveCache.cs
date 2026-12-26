// Project:         Daggerfall Unity / ProjectN
// License:         MIT License

using System;
using System.Collections.Generic;
using System.IO;
using DaggerfallConnect;
using DaggerfallConnect.Arena2;
using DaggerfallConnect.Utility;
using DaggerfallWorkshop;
using UnityEngine;

namespace DaggerfallWorkshop.Utility.AssetInjection
{
    public sealed class CustomMobileArchiveAsset
    {
        public Vector2[] RecordSizes;
        public int[] RecordFrames;
        public MobileBillboardImportedTextures Imported;
        public bool Failed;
    }

    public static partial class TextureReplacement
    {
        // Shared immutable custom-mobile data. PNGs are decoded once per path;
        // archive readiness is built incrementally so activation never does I/O
        // or ImageConversion.LoadImage on the main thread.
        static readonly Dictionary<string, Texture2D> customMobileTextureCache =
            new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, CustomMobileTextures> customMobileMetadataCache =
            new Dictionary<string, CustomMobileTextures>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, string> customMobileFramePathCache =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, string[]> customMobileFolderFilesCache =
            new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<int, CustomMobileArchiveAsset> customMobileArchiveAssetCache =
            new Dictionary<int, CustomMobileArchiveAsset>();
        static readonly Queue<CustomMobileArchivePrep> customMobilePrepQueue =
            new Queue<CustomMobileArchivePrep>();
        static readonly HashSet<int> customMobilePrepSet = new HashSet<int>();
        static readonly Dictionary<int, CustomMobileArchivePrep> customMobilePrepByArchive =
            new Dictionary<int, CustomMobileArchivePrep>();
        static int customMobileLastAdvanceFrame = -1;

        sealed class CustomMobileArchivePrep
        {
            public int Archive;
            public int ArchiveFolder;
            public string MetadataPath;
            public bool IsMobileNpc;
            public bool MetadataLoaded;
            public bool IsEmissive;
            public bool Failed;
            public bool Done;
            public CustomMobileTextures TextureFile;
            public Texture2D[][] Albedo;
            public Texture2D[][] Emission;
            public int CurrentRecord;
            public int CurrentFrame;
            public bool Cancelled;
            public bool Finalizing;
            public int FinalizeRecord;
            public Vector2[] PreparedSizes;
            public int[] PreparedFrames;
        }

        static string[] GetCustomMobileFolderFilesCached(string folderPath)
        {
            string[] files;
            if (customMobileFolderFilesCache.TryGetValue(folderPath, out files))
                return files;
            if (!Arena2Overlay.DirectoryExists(folderPath))
            {
                files = new string[0];
            }
            else
            {
                try
                {
                    files = Arena2Overlay.GetFiles(folderPath);
                    Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                }
                catch
                {
                    files = new string[0];
                }
            }
            customMobileFolderFilesCache[folderPath] = files;
            return files;
        }

        /// <summary>
        /// Queue a custom mobile archive for incremental preparation.
        /// Safe to call every tick; cached and already queued archives are no-ops.
        /// </summary>
        public static void RequestCustomMobileArchive(int archive)
        {
            if (archive < 100000)
                return;
            if (customMobileArchiveAssetCache.ContainsKey(archive) || customMobilePrepSet.Contains(archive))
                return;
            CustomMobileArchivePrep prep = new CustomMobileArchivePrep
            {
                Archive = archive,
                IsMobileNpc = archive >= 100000,
            };
            customMobilePrepSet.Add(archive);
            customMobilePrepByArchive[archive] = prep;
            customMobilePrepQueue.Enqueue(prep);
        }

        /// <summary>
        /// Advance incremental archive preparation by at most maxFrames PNG
        /// decodes this Unity frame. Call once per frame before activation.
        /// </summary>
        public static void AdvanceCustomMobilePreparations(int maxFrames)
        {
            if (maxFrames <= 0 || customMobilePrepQueue.Count == 0)
                return;
            if (Time.frameCount == customMobileLastAdvanceFrame)
                return;
            customMobileLastAdvanceFrame = Time.frameCount;

            int budget = maxFrames;
            while (budget > 0 && customMobilePrepQueue.Count > 0)
            {
                CustomMobileArchivePrep prep = customMobilePrepQueue.Peek();
                if (prep.Cancelled)
                {
                    customMobilePrepQueue.Dequeue();
                    continue;
                }
                if (!prep.MetadataLoaded)
                {
                    budget--;
                    if (!LoadPrepMetadata(prep))
                    {
                        FinishPrep(prep);
                        continue;
                    }
                    return;
                }

                if (!prep.Done)
                {
                    DecodePrepFrames(prep, 1);
                    if (prep.Failed)
                        FinishPrep(prep);
                    else if (prep.Done)
                    {
                        prep.Finalizing = true;
                        prep.FinalizeRecord = 0;
                        prep.PreparedSizes = new Vector2[prep.TextureFile.Records];
                        prep.PreparedFrames = new int[prep.TextureFile.Records];
                    }
                    return;
                }

                if (prep.Finalizing)
                {
                    budget--;
                    FinalizePrepRecord(prep);
                    if (prep.FinalizeRecord >= prep.TextureFile.Records)
                    {
                        prep.Finalizing = false;
                        FinishPrep(prep);
                    }
                    return;
                }

                FinishPrep(prep);
            }
        }

        /// <summary>
        /// Load every custom mobile NPC archive once during startup so town
        /// population never waits on incremental PNG decoding in gameplay.
        /// </summary>
        public static bool PreloadAllCustomMobileArchives()
        {
            DaggerfallUnity dfUnity = DaggerfallUnity.Instance;
            if (dfUnity == null || !dfUnity.IsReady)
                return false;

            string texturePath = WorldMaps.texturePath;
            if (string.IsNullOrEmpty(texturePath) || !Arena2Overlay.DirectoryExists(texturePath))
                return false;

            string[] files = Arena2Overlay.GetFiles(texturePath, "TEXTURE.*", SearchOption.TopDirectoryOnly);
            if (files == null || files.Length == 0)
                return false;

            List<int> archives = new List<int>();
            for (int i = 0; i < files.Length; i++)
            {
                string name = Path.GetFileName(files[i]);
                if (string.IsNullOrEmpty(name) ||
                    !name.StartsWith("TEXTURE.", StringComparison.OrdinalIgnoreCase) ||
                    name.Length <= 8)
                    continue;
                int archive;
                if (!int.TryParse(name.Substring(8), System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture, out archive))
                    continue;
                // These are the custom mobile NPC archives (guards and race outfits).
                if (archive >= 100000 && !archives.Contains(archive))
                    archives.Add(archive);
            }
            archives.Sort();

            for (int i = 0; i < archives.Count; i++)
            {
                int archive = archives[i];
                CustomMobileArchiveAsset existing;
                if (TryGetPreparedCustomMobileArchive(archive, out existing))
                    continue;

                // Skip placeholder/static metadata files that are not mobile sheets.
                string metadataPath;
                int archiveFolder;
                CustomMobileTextures tf;
                if (!ResolveCustomMobileTexturePath(archive, out metadataPath, out archiveFolder) ||
                    !LoadCustomMobileTexture(metadataPath, out tf))
                    continue;
                if (tf.Records <= 0 || tf.Frames == null || tf.Size == null || tf.Scale == null ||
                    tf.Frames.Length < tf.Records || tf.Size.Length < tf.Records * 2 ||
                    tf.Scale.Length < tf.Records * 2)
                    continue;

                EnsureCustomMobileArchivePreparedSync(archive);
            }
            return true;
        }

        public static bool TryGetPreparedCustomMobileArchive(int archive, out CustomMobileArchiveAsset asset)
        {
            if (customMobileArchiveAssetCache.TryGetValue(archive, out asset))
            {
                // Runtime textures are destroyed when leaving Play Mode; rebuild
                // if a stale cache entry survived with a disabled domain reload.
                if (!asset.Failed && asset.Imported.Albedo != null &&
                    asset.Imported.Albedo.Length > 0 &&
                    asset.Imported.Albedo[0] != null &&
                    asset.Imported.Albedo[0].Length > 0 &&
                    asset.Imported.Albedo[0][0] == null)
                {
                    customMobileArchiveAssetCache.Remove(archive);
                    customMobileTextureCache.Clear();
                    asset = null;
                    return false;
                }
                return true;
            }
            asset = null;
            return false;
        }

        static void EnsureCustomMobileArchivePreparedSync(int archive)
        {
            CustomMobileArchiveAsset existing;
            if (TryGetPreparedCustomMobileArchive(archive, out existing))
                return;

            CustomMobileArchivePrep prep;
            if (!customMobilePrepByArchive.TryGetValue(archive, out prep))
            {
                prep = new CustomMobileArchivePrep
                {
                    Archive = archive,
                    IsMobileNpc = archive >= 100000,
                };
            }
            else
            {
                prep.Cancelled = true;
            }
            if (LoadPrepMetadata(prep))
            {
                DecodePrepFrames(prep, int.MaxValue);
                if (prep.Done)
                {
                    prep.PreparedSizes = new Vector2[prep.TextureFile.Records];
                    prep.PreparedFrames = new int[prep.TextureFile.Records];
                    while (prep.FinalizeRecord < prep.TextureFile.Records)
                        FinalizePrepRecord(prep);
                }
            }
            customMobilePrepSet.Remove(archive);
            customMobilePrepByArchive.Remove(archive);
            customMobileArchiveAssetCache[archive] = BuildPreparedAsset(prep);
        }

        static bool LoadPrepMetadata(CustomMobileArchivePrep prep)
        {
            prep.MetadataLoaded = true;
            string metadataPath;
            int archiveFolder;
            if (!ResolveCustomMobileTexturePath(prep.Archive, out metadataPath, out archiveFolder) ||
                !LoadCustomMobileTexture(metadataPath, out prep.TextureFile))
            {
                prep.Failed = true;
                return false;
            }

            CustomMobileTextures tf = prep.TextureFile;
            if (tf.Records <= 0 || tf.Frames == null || tf.Size == null || tf.Scale == null ||
                tf.Frames.Length < tf.Records || tf.Size.Length < tf.Records * 2 ||
                tf.Scale.Length < tf.Records * 2)
            {
                prep.Failed = true;
                return false;
            }

            prep.ArchiveFolder = archiveFolder;
            prep.MetadataPath = metadataPath;
            prep.IsEmissive = tf.isEmissive;
            prep.Albedo = new Texture2D[tf.Records][];
            prep.Emission = tf.isEmissive ? new Texture2D[tf.Records][] : null;
            prep.CurrentRecord = 0;
            prep.CurrentFrame = 0;
            return true;
        }

        static int DecodePrepFrames(CustomMobileArchivePrep prep, int budget)
        {
            int decoded = 0;
            CustomMobileTextures tf = prep.TextureFile;
            while (budget > 0 && !prep.Done && !prep.Failed)
            {
                int record = prep.CurrentRecord;
                int frame = prep.CurrentFrame;
                int frameCount = tf.Frames[record] > 0 ? tf.Frames[record] : 1;
                if (prep.Albedo[record] == null)
                    prep.Albedo[record] = new Texture2D[frameCount];
                if (prep.Emission != null && prep.Emission[record] == null)
                    prep.Emission[record] = new Texture2D[frameCount];

                string albedoPath = ResolveCustomMobileFramePathCached(
                    prep.ArchiveFolder, prep.Archive, prep.IsMobileNpc, record, frame);
                if (albedoPath == null)
                {
                    if (frame == 0)
                    {
                        prep.Failed = true;
                        break;
                    }
                    prep.Albedo[record][frame] = prep.Albedo[record][frame - 1];
                    if (prep.Emission != null)
                        prep.Emission[record][frame] = prep.Emission[record][frame - 1];
                }
                else
                {
                    Texture2D albedo = LoadCustomMobileTextureCached(albedoPath);
                    if (albedo == null)
                    {
                        if (frame == 0)
                        {
                            prep.Failed = true;
                            break;
                        }
                        albedo = prep.Albedo[record][frame - 1];
                    }
                    else
                    {
                        decoded++;
                    }
                    prep.Albedo[record][frame] = albedo;

                    if (prep.IsEmissive)
                    {
                        string emissionPath = TextureFile.ResolveLooseFilePath(
                            Path.ChangeExtension(albedoPath, null) + "_Emission.png");
                        if (emissionPath == null)
                            emissionPath = albedoPath;
                        Texture2D emission = LoadCustomMobileTextureCached(emissionPath);
                        if (emission == null)
                            emission = albedo;
                        else if (!string.Equals(emissionPath, albedoPath, StringComparison.OrdinalIgnoreCase))
                            decoded++;
                        prep.Emission[record][frame] = emission;
                    }
                }

                prep.CurrentFrame++;
                if (prep.CurrentFrame >= frameCount)
                {
                    prep.CurrentFrame = 0;
                    prep.CurrentRecord++;
                    if (prep.CurrentRecord >= tf.Records)
                        prep.Done = true;
                }
            }
            return decoded;
        }

        static Texture2D LoadCustomMobileTextureCached(string path)
        {
            if (string.IsNullOrEmpty(path))
                return null;
            Texture2D cached;
            if (customMobileTextureCache.TryGetValue(path, out cached) && cached != null)
                return cached;

            byte[] bytes = Arena2Overlay.ReadAllBytes(path);
            if (bytes == null || bytes.Length == 0)
                return null;
            Texture2D texture = new Texture2D(1, 1);
            if (!ImageConversion.LoadImage(texture, bytes))
            {
                UnityEngine.Object.Destroy(texture);
                return null;
            }
            texture.filterMode = FilterMode.Point;
            customMobileTextureCache[path] = texture;
            return texture;
        }

        static string ResolveCustomMobileFramePathCached(int archiveFolder, int archive, bool isMobileNpc, int record, int frame)
        {
            string key = archiveFolder + "|" + archive + "|" + (isMobileNpc ? 1 : 0) + "|" + record + "|" + frame;
            string resolved;
            if (customMobileFramePathCache.TryGetValue(key, out resolved))
                return resolved;
            resolved = ResolveCustomMobileFramePath(archiveFolder, archive, isMobileNpc, record, frame);
            customMobileFramePathCache[key] = resolved;
            return resolved;
        }

        static void FinishPrep(CustomMobileArchivePrep prep)
        {
            if (customMobilePrepQueue.Count > 0 && customMobilePrepQueue.Peek() == prep)
                customMobilePrepQueue.Dequeue();
            customMobilePrepSet.Remove(prep.Archive);
            CustomMobileArchivePrep mapped;
            if (customMobilePrepByArchive.TryGetValue(prep.Archive, out mapped) && mapped == prep)
                customMobilePrepByArchive.Remove(prep.Archive);
            if (!customMobileArchiveAssetCache.ContainsKey(prep.Archive))
                customMobileArchiveAssetCache[prep.Archive] = BuildPreparedAsset(prep);
        }

        static void FinalizePrepRecord(CustomMobileArchivePrep prep)
        {
            int i = prep.FinalizeRecord;
            CustomMobileTextures tf = prep.TextureFile;
            if (i < 0 || i >= tf.Records)
                return;
            prep.PreparedFrames[i] = tf.Frames[i] > 0 ? tf.Frames[i] : 1;
            DFSize size = new DFSize(tf.Size[i * 2], tf.Size[i * 2 + 1]);
            DFSize scale = new DFSize((int)tf.Scale[i * 2], (int)tf.Scale[i * 2 + 1]);
            Vector2 finalSize = new Vector2(size.Width, size.Height);
            finalSize.x += (int)(size.Width * (scale.Width / (float)BlocksFile.ScaleDivisor));
            finalSize.y += (int)(size.Height * (scale.Height / (float)BlocksFile.ScaleDivisor));
            SetBillboardScale(prep.Archive, i, ref finalSize);
            prep.PreparedSizes[i] = finalSize * MeshReader.GlobalScale;
            prep.FinalizeRecord = i + 1;
        }

        static CustomMobileArchiveAsset BuildPreparedAsset(CustomMobileArchivePrep prep)
        {
            CustomMobileArchiveAsset asset = new CustomMobileArchiveAsset();
            if (prep.Failed || !prep.Done || prep.TextureFile.Size == null)
            {
                asset.Failed = true;
                asset.RecordSizes = new Vector2[0];
                asset.RecordFrames = new int[0];
                asset.Imported = default(MobileBillboardImportedTextures);
                Debug.LogWarningFormat("Invalid custom mobile NPC texture archive: {0} ({1})",
                    prep.Archive, prep.MetadataPath ?? "metadata not found");
                return asset;
            }

            CustomMobileTextures tf = prep.TextureFile;
            Vector2[] recordSizes = prep.PreparedSizes;
            int[] recordFrames = prep.PreparedFrames;
            if (recordSizes == null || recordSizes.Length != tf.Records)
                recordSizes = new Vector2[tf.Records];
            if (recordFrames == null || recordFrames.Length != tf.Records)
                recordFrames = new int[tf.Records];

            MobileBillboardImportedTextures imported = new MobileBillboardImportedTextures();
            imported.HasImportedTextures = true;
            imported.IsEmissive = tf.isEmissive;
            imported.Albedo = prep.Albedo;
            imported.EmissionMaps = tf.isEmissive ? prep.Emission : null;

            asset.RecordSizes = recordSizes;
            asset.RecordFrames = recordFrames;
            asset.Imported = imported;
            return asset;
        }

        static Material CreateCustomMobileBillboardMaterial(MobileBillboardImportedTextures imported)
        {
            Material material = MakeBillboardMaterial(null);
            ToggleEmission(material, imported.IsEmissive);
            if (imported.Albedo != null && imported.Albedo.Length > 0 &&
                imported.Albedo[0] != null && imported.Albedo[0].Length > 0 &&
                imported.Albedo[0][0] != null)
            {
                material.mainTexture = imported.Albedo[0][0];
            }
            return material;
        }


    /// <summary>
    /// Advances custom mobile archive preparation outside PopulationManager so
    /// activation and population updates never carry texture loading work.
    /// </summary>
    internal class CustomMobileAssetPreparer : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (FindObjectOfType<CustomMobileAssetPreparer>() != null)
                return;
            GameObject go = new GameObject("ProjectN_CustomMobileAssetPreparer");
            DontDestroyOnLoad(go);
            go.AddComponent<CustomMobileAssetPreparer>();
        }

        System.Collections.IEnumerator Start()
        {
            // Wait until gameplay is active. Touching WorldMaps.texturePath
            // earlier runs the WorldMaps static constructor before the Player
            // exists, which permanently poisons that type for the session.
            while (DaggerfallUnity.Instance == null || !DaggerfallUnity.Instance.IsReady)
                yield return null;
            while (!DaggerfallWorkshop.Game.GameManager.HasInstance ||
                   DaggerfallWorkshop.Game.GameManager.Instance == null ||
                   !DaggerfallWorkshop.Game.GameManager.Instance.IsPlayingGame())
                yield return null;

            // Texture2D creation must happen on the Unity main thread, so do
            // the one-time decode when gameplay first begins instead of one
            // PNG per frame while walking around town.
            try
            {
                TextureReplacement.PreloadAllCustomMobileArchives();
            }
            catch (Exception ex)
            {
                Debug.LogError("ProjectN: custom mobile preload failed: " + ex);
                enabled = false;
            }
        }

        void Update()
        {
            TextureReplacement.AdvanceCustomMobilePreparations(1);
        }
    }
    }
}
