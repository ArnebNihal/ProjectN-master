// Project:         Daggerfall Unity
// Copyright:       Copyright (C) 2009-2022 Daggerfall Workshop
// Web Site:        http://www.dfworkshop.net
// License:         MIT License (http://www.opensource.org/licenses/mit-license.php)
// Source Code:     https://github.com/Interkarma/daggerfall-unity
// Original Author: Gavin Clayton (interkarma@dfworkshop.net)
// Contributors:    
// 
// Notes:
//

#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using DaggerfallConnect;
using DaggerfallConnect.Arena2;
using DaggerfallConnect.Utility;
using DaggerfallWorkshop.Utility;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Items;
using DaggerfallWorkshop.Game.Utility;
using DaggerfallWorkshop.Game.Utility.ModSupport;

namespace DaggerfallWorkshop
{
    /// <summary>
    /// DaggerfallUnity main class.
    /// </summary>
#if UNITY_EDITOR
    [ExecuteInEditMode]
#endif
    [RequireComponent(typeof(WorldTime))]
    [RequireComponent(typeof(MaterialReader))]
    [RequireComponent(typeof(MeshReader))]
    [RequireComponent(typeof(SoundReader))]
    public class DaggerfallUnity : MonoBehaviour
    {
        #region Fields

        public const string staticGeometryTag = "StaticGeometry";

        [System.NonSerialized] bool isReady = false;
        [System.NonSerialized] bool isPathValidated = false;
        [System.NonSerialized] ContentReader reader;

        WorldTime worldTime;
        MaterialReader materialReader;
        MeshReader meshReader;
        SoundReader soundReader;
        ItemHelper itemHelper;
        NameHelper nameHelper;
        ITerrainSampler terrainSampler = new DefaultTerrainSampler();
        ITerrainTexturing terrainTexturing = new DefaultTerrainTexturing();
        ITerrainMaterialProvider terrainMaterialProvider;
        ITerrainNature terrainNature = new DefaultTerrainNature();
        ITextProvider textProvider = new DefaultTextProvider();

        const ulong startingUID = 0x2000000;
        static ulong currentUID = startingUID;

        #endregion

        #region Public Fields

        // General (runtime-resolved ARENA2 paths, not serialized into scenes/prefabs)
        [System.NonSerialized] public string Arena2Path;
        [System.NonSerialized] public string MapsPath;
        [System.NonSerialized] public string BundledArena2Path;
        [System.NonSerialized] public string OfficialArena2Path;
        string manualOfficialArena2Path = string.Empty;
        [System.NonSerialized] public string TexturePath;
        [System.NonSerialized] public string LocationPath;
        [System.NonSerialized] public string RMBPath;
        [System.NonSerialized] public string RDBPath;
        [System.NonSerialized] public string RoadsignPath;
        [System.NonSerialized] public string TilesPath;
        [System.NonSerialized] public string TrailsPath;
        public int ModelImporter_ModelID = 456;
        public string BlockImporter_BlockName = "MAGEAA01.RMB";
        public string CityImporter_CityName = "Daggerfall/Daggerfall";
        public string Experimental_CityLayoutName = "Daggerfall/Aldcart";
        public string DungeonImporter_DungeonName = "Daggerfall/Privateer's Hold";

        // Performance options
        public bool Option_SetStaticFlags = true;
        public bool Option_CombineRMB = true;
        public bool Option_CombineRDB = true;
        public bool Option_BatchBillboards = true;

        // Import options
        public bool Option_AddMeshColliders = true;
        public bool Option_AddNavmeshAgents = true;
        public bool Option_RMBGroundPlane = true;

        // Prefab options
        public bool Option_ImportLightPrefabs = true;
        public Light Option_CityLightPrefab = null;
        public Light Option_DungeonLightPrefab = null;
        public Light Option_InteriorLightPrefab = null;
        public bool Option_ImportDoorPrefabs = true;
        public DaggerfallActionDoor Option_DungeonDoorPrefab = null;
        public DaggerfallActionDoor Option_InteriorDoorPrefab = null;
        public DaggerfallRMBBlock Option_CityBlockPrefab = null;
        public DaggerfallRDBBlock Option_DungeonBlockPrefab = null;
        public MobilePersonMotor Option_MobileNPCPrefab = null;
        public bool Option_ImportEnemyPrefabs = true;
        public DaggerfallEnemy Option_EnemyPrefab = null;
        public bool Option_ImportRandomTreasure = true;
        public DaggerfallLoot Option_LootContainerPrefab = null;
        public GameObject Option_DungeonWaterPrefab = null;
        public Vector3 Option_DungeonWaterPlaneSize = Vector3.one;
        public Vector3 Option_DungeonWaterPlaneOffset = Vector3.zero;

        // Time and space options
        public bool Option_AutomateTextureSwaps = true;
        public bool Option_AutomateSky = true;
        public bool Option_AutomateCityWindows = true;
        public bool Option_AutomateCityLights = true;
        public bool Option_AutomateCityGates = false;

        #endregion

        #region Class Properties

        /// <summary>
        /// Gets or sets current unique identifier counter.
        /// This property used for serialization/deserialization.
        /// Should not be changed any other time.
        /// UIDs 0-4095 are reserved.
        /// </summary>
        public static ulong CurrentUID
        {
            get { return currentUID; }
            set { currentUID = (value < startingUID) ? startingUID : value; }
        }

        /// <summary>
        /// Gets a new UID. Counter is incremented on each call.
        /// </summary>
        public static ulong NextUID
        {
            get { return GetNextUID(); }
        }

        public bool IsReady
        {
            get { return isReady; }
        }

        public bool IsPathValidated
        {
            get { return isPathValidated; }
        }

        public string OfficialDaggerfallPath
        {
            get { return Arena2Overlay.OfficialDaggerfallPath; }
        }

        public MaterialReader MaterialReader
        {
            get { return (materialReader != null) ? materialReader : materialReader = GetComponent<MaterialReader>(); }
        }

        public MeshReader MeshReader
        {
            get { return (meshReader != null) ? meshReader : meshReader = GetComponent<MeshReader>(); }
        }

        public SoundReader SoundReader
        {
            get { return (soundReader != null) ? soundReader : soundReader = GetComponent<SoundReader>(); }
        }

        public ItemHelper ItemHelper
        {
            get { return (itemHelper != null) ? itemHelper : itemHelper = new ItemHelper(); }
        }

        public NameHelper NameHelper
        {
            get { return (nameHelper != null) ? nameHelper : nameHelper = new NameHelper(); }
        }

        public WorldTime WorldTime
        {
            get { return (worldTime != null) ? worldTime : worldTime = GetComponent<WorldTime>(); }
        }

        public ContentReader ContentReader
        {
            get { return reader; }
        }

        public ITerrainSampler TerrainSampler
        {
            get { return terrainSampler; }
            set { terrainSampler = value; }
        }

        public ITerrainTexturing TerrainTexturing
        {
            get { return terrainTexturing; }
            set { terrainTexturing = value; }
        }

        public ITerrainNature TerrainNature
        {
            get { return terrainNature; }
            set { terrainNature = value; }
        }

        public ITerrainMaterialProvider TerrainMaterialProvider
        {
            get { return terrainMaterialProvider ?? (terrainMaterialProvider = DaggerfallWorkshop.TerrainMaterialProvider.Default); }
            set { terrainMaterialProvider = value; }
        }

        public ITextProvider TextProvider
        {
            get { return textProvider; }
            set { textProvider = value; }
        }

        static SettingsManager settingsManager;
        public static SettingsManager Settings
        {
            get { return (settingsManager != null) ? settingsManager : settingsManager = new SettingsManager(); }
        }

        #endregion

        #region Singleton

        static DaggerfallUnity instance = null;
        public static DaggerfallUnity Instance
        {
            get
            {
                if (instance == null)
                {
                    if (!FindDaggerfallUnity(out instance))
                    {
                        GameObject go = new GameObject();
                        go.name = "DaggerfallUnity";
                        instance = go.AddComponent<DaggerfallUnity>();
                    }
                }
                return instance;
            }
        }

        public static bool HasInstance
        {
            get
            {
                return (instance != null);
            }
        }

        #endregion

        #region Unity

        void Awake()
        {
            instance = null;
            SetupSingleton();
            SetupArena2Path();
            SetupContentReaders();
        }

        void Start()
        {
            // Allow external code to set their own interfaces at start
            RaiseOnSetTerrainSamplerEvent();
            RaiseOnSetTextProviderEvent();
        }

        void Update()
        {
#if UNITY_EDITOR
            // Check ready every update in editor as code changes can de-instantiate local objects
            if (!isReady || (isPathValidated && string.IsNullOrEmpty(Arena2Path))) SetupArena2Path();
            if (reader == null) SetupContentReaders();
#endif
        }

        #endregion

        #region Editor-Only Methods

#if UNITY_EDITOR
        public void EditorUpdate()
        {
            // Try to get ready
            if (!isReady || (isPathValidated && string.IsNullOrEmpty(Arena2Path)))
            {
                SetupSingleton();
                SetupArena2Path();
                SetupContentReaders();
            }
            else if (reader == null)
            {
                // Check content ready every update in editor as code changes can de-instantiate local objects
                SetupContentReaders();
            }
        }

        /// <summary>
        /// Setup path and content readers again.
        /// Used by editor when setting new Arena2Path.
        /// </summary>
        public void EditorResetArena2Path()
        {
            Settings.LoadSettings();
            manualOfficialArena2Path = string.Empty;
            SetupArena2Path();
            SetupContentReaders(true);
        }

        /// <summary>
        /// Clear Arena2 path in editor.
        /// Used when you wish to decouple from Arena2 for certain builds.
        /// </summary>
        public void EditorClearArena2Path()
        {
            Arena2Path = string.Empty;
            manualOfficialArena2Path = string.Empty;
            EditorResetArena2Path();
        }
#endif

        #endregion

        #region Startup and Shutdown

        /// <summary>
        /// Sets the selected official ARENA2 path and refreshes the overlay and content readers.
        /// When bundled data is present this path is used only as the missing-file fallback.
        /// </summary>
        /// <param name="arena2Path">Selected official arena2 path or parent folder containing arena2/ARENA2.</param>
        public void ChangeArena2Path(string arena2Path)
        {
            string normalized = string.IsNullOrEmpty(arena2Path) ? string.Empty : arena2Path;
            string child = TestArena2Exists(normalized);
            if (!string.IsNullOrEmpty(child))
                normalized = child;
            manualOfficialArena2Path = normalized;
            SetupArena2Path();
            SetupContentReaders(true);
        }

        static string NormalizePathForComparison(string path)
        {
            if (string.IsNullOrEmpty(path))
                return string.Empty;
            try
            {
                return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            catch
            {
                return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
        }

        static bool IsPathUnderRoot(string path, string root)
        {
            string normalizedPath = NormalizePathForComparison(path);
            string normalizedRoot = NormalizePathForComparison(root);
            if (string.IsNullOrEmpty(normalizedPath) || string.IsNullOrEmpty(normalizedRoot))
                return false;
            if (string.Equals(normalizedPath, normalizedRoot, StringComparison.OrdinalIgnoreCase))
                return true;
            return normalizedPath.StartsWith(normalizedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        static string FindBundledArena2Path()
        {
            string path = TestArena2Exists(Path.Combine(Application.dataPath, "..", "GameFiles"));
            if (Directory.Exists(path))
                return NormalizePathForComparison(path);

            path = TestArena2Exists(Path.Combine(Application.streamingAssetsPath, "GameFiles"));
            if (Directory.Exists(path))
                return NormalizePathForComparison(path);

            return string.Empty;
        }

        string ResolveOfficialArena2Path(string bundledPath)
        {
            string candidate = manualOfficialArena2Path;
            if (!string.IsNullOrEmpty(candidate) && ValidateArena2Path(candidate) && !IsPathUnderRoot(candidate, bundledPath))
                return NormalizePathForComparison(candidate);

            string selected = Settings.MyDaggerfallPath;
            candidate = TestArena2Exists(selected);
            if (string.IsNullOrEmpty(candidate) && !string.IsNullOrEmpty(selected) && ValidateArena2Path(selected))
                candidate = selected; // allow settings to point directly at an ARENA2 folder
            if (!string.IsNullOrEmpty(candidate) && ValidateArena2Path(candidate) && !IsPathUnderRoot(candidate, bundledPath))
                return NormalizePathForComparison(candidate);

            return string.Empty;
        }

        void SetArena2DerivedPaths(string root)
        {
            Arena2Path = NormalizePathForComparison(root);
            MapsPath = Path.Combine(Arena2Path, "Maps");
            TexturePath = Path.Combine(MapsPath, "Textures");
            LocationPath = Path.Combine(MapsPath, "Locations");
            RMBPath = Path.Combine(MapsPath, "RMB");
            RDBPath = Path.Combine(MapsPath, "RDB");
            RoadsignPath = Path.Combine(MapsPath, "RoadsignData");
            TilesPath = Path.Combine(MapsPath, "Tiles");
            TrailsPath = Path.Combine(MapsPath, "TrailData");
        }

        private void SetupArena2Path()
        {
            // Clear path validated flag
            isPathValidated = false;

            // Allow implementor to set own Arena2 path (e.g. from custom settings file)
            RaiseOnSetArena2SourceEvent();

            // Bundled custom data always has priority; official data is the missing-file fallback.
            string bundledPath = FindBundledArena2Path();
            string officialPath = ResolveOfficialArena2Path(bundledPath);
            BundledArena2Path = bundledPath;
            OfficialArena2Path = officialPath;

            if (!string.IsNullOrEmpty(bundledPath))
            {
                Arena2Overlay.Configure(bundledPath, officialPath);
                SetArena2DerivedPaths(bundledPath);

                DFValidator.ValidationResults results;
                DFValidator.ValidateArena2Folders(bundledPath, officialPath, out results, false);
                isReady = true;
                if (results.AppearsValid)
                {
                    isPathValidated = true;
                    LogMessage(string.Format("Arena2 overlay validated. Bundled='{0}', Official='{1}'.", bundledPath, string.IsNullOrEmpty(officialPath) ? "<not selected>" : officialPath), true);
                    GenerateDiagLog.PrintInfo(Settings.MyDaggerfallPath);
                    return;
                }

                LogMessage(string.Format("Arena2 overlay incomplete. Bundled='{0}', Official='{1}'. Select official Daggerfall game files.", bundledPath, string.IsNullOrEmpty(officialPath) ? "<not selected>" : officialPath), true);
                RaiseOnReadyEvent();
                return;
            }

            // Legacy single-folder mode when no bundled custom data exists.
            string legacyPath = officialPath;
            if (string.IsNullOrEmpty(legacyPath))
            {
                string[] candidates =
                {
                    TestArena2Exists(Settings.MyDaggerfallPath),
                    TestArena2Exists(Application.dataPath),
                    TestArena2Exists(Path.Combine(Application.dataPath, "..", "GameFiles")),
                    TestArena2Exists(Path.Combine(Application.streamingAssetsPath, "GameFiles")),
                };
                foreach (string candidate in candidates)
                {
                    if (!string.IsNullOrEmpty(candidate) && ValidateArena2Path(candidate))
                    {
                        legacyPath = candidate;
                        break;
                    }
                }
            }

            if (!string.IsNullOrEmpty(legacyPath) && ValidateArena2Path(legacyPath))
            {
                legacyPath = NormalizePathForComparison(legacyPath);
                Arena2Overlay.Configure(legacyPath, legacyPath);
                SetArena2DerivedPaths(legacyPath);
                isReady = true;
                isPathValidated = true;
                LogMessage(string.Format("Found valid arena2 path at '{0}'.", legacyPath), true);
                GenerateDiagLog.PrintInfo(Settings.MyDaggerfallPath);
                return;
            }

            Arena2Overlay.Configure(string.Empty, string.Empty);
            LogMessage("Could not find arena2 path. Try setting MyDaggerfallPath in settings.ini.", true);
            isReady = true;
            RaiseOnReadyEvent();
        }

        private void SetupContentReaders(bool force = false)
        {
            if (reader == null || force)
            {
                // Ensure content readers available even when path not valid
                if (isPathValidated && !string.IsNullOrEmpty(Arena2Path))
                {
                    DaggerfallUnity.LogMessage(string.Format("Setting up content readers with arena2 path '{0}'.", Arena2Path));
                    reader = new ContentReader(Arena2Path);
                }
                else
                {
                    DaggerfallUnity.LogMessage(string.Format("Setting up content readers without arena2 path. Not all features will be available."));
                    reader = new ContentReader(string.Empty);
                }
            }
        }

        #endregion

        #region Public Static Methods

        public static void LogMessage(string message, bool showInEditor = false)
        {
            if (showInEditor || Application.isPlaying) Debug.Log(string.Format("DFTFU {0}: {1}", VersionInfo.DaggerfallToolsForUnityVersion, message));
        }

        public static bool FindDaggerfallUnity(out DaggerfallUnity dfUnityOut)
        {
            dfUnityOut = GameObject.FindObjectOfType<DaggerfallUnity>();
            if (dfUnityOut == null)
            {
                LogMessage("Could not locate DaggerfallUnity GameObject instance in scene!", true);
                return false;
            }

            return true;
        }

        public static string TestArena2Exists(string parent)
        {
            if (string.IsNullOrEmpty(parent) || !Directory.Exists(parent))
                return string.Empty;

            try
            {
                foreach (string directory in Directory.EnumerateDirectories(parent))
                {
                    if (string.Equals(Path.GetFileName(directory), "arena2", StringComparison.OrdinalIgnoreCase))
                        return directory;
                }
            }
            catch
            {
            }

            return string.Empty;
        }

        public static bool ValidateArena2Path(string path)
        {
            DFValidator.ValidationResults results;
            DFValidator.ValidateArena2Folder(path, out results);

            return results.AppearsValid;
        }

        static ulong GetNextUID()
        {
            return currentUID++;
        }

        /// <summary>
        /// Resets UID back to starting state.
        /// Should only be used when starting a fresh new game (e.g. classic save import).
        /// </summary>
        public static void ResetUID()
        {
            currentUID = startingUID;
        }

        #endregion

        #region Internal Methods

        /// <summary>
        /// Removes from cache all assets that have not been accessed from the time in minutes defined by
        /// <see cref="SettingsManager.AssetCacheThreshold"/>. If equals to <c>0</c> assets are never removed from cache.
        /// </summary>
        internal void PruneCache()
        {
            if (Settings.AssetCacheThreshold == 0)
                return;

            float time = Time.realtimeSinceStartup;
            float threshold = Settings.AssetCacheThreshold * 60;

            MaterialReader.PruneCache(time, threshold);
            if (ModManager.Instance)
                ModManager.Instance.PruneCache(time, threshold);

            RaiseOnPruneCacheEvent(time, threshold);
        }

        #endregion

        #region Private Methods

        private void SetupSingleton()
        {
            if (instance == null)
                instance = this;
            else if (instance != this)
            {
                if (Application.isPlaying)
                {
                    LogMessage("Multiple DaggerfallUnity instances detected in scene!", true);
                    Destroy(gameObject);
                }
            }
        }

        #endregion

        #region Event Handlers

        // OnReady
        public delegate void OnReadyEventHandler();
        public static event OnReadyEventHandler OnReady;
        protected virtual void RaiseOnReadyEvent()
        {
            if (OnReady != null)
                OnReady();
        }

        // OnSetArena2Source
        public delegate void OnSetArena2SourceEventHandler();
        public static event OnSetArena2SourceEventHandler OnSetArena2Source;
        protected virtual void RaiseOnSetArena2SourceEvent()
        {
            if (OnSetArena2Source != null)
                OnSetArena2Source();
        }

        // OnSetTerrainSampler
        public delegate void OnSetTerrainSamplerEventHandler();
        public static event OnSetTerrainSamplerEventHandler OnSetTerrainSampler;
        protected virtual void RaiseOnSetTerrainSamplerEvent()
        {
            if (OnSetTerrainSampler != null)
                OnSetTerrainSampler();
        }

        // OnSetTextProvider
        public delegate void OnSetTextProviderEventHandler();
        public static event OnSetTextProviderEventHandler OnSetTextProvider;
        protected virtual void RaiseOnSetTextProviderEvent()
        {
            if (OnSetTextProvider != null)
                OnSetTextProvider();
        }

        public delegate void OnPruneCacheEventHandler(float time, float threshold);
        public event OnPruneCacheEventHandler OnPruneCache;
        private void RaiseOnPruneCacheEvent(float time, float threshold)
        {
            if (OnPruneCache != null)
                OnPruneCache(time, threshold);
        }

        #endregion
    }
}
