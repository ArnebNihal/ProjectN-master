// Project:         Daggerfall Unity
// Copyright:       Copyright (C) 2009-2022 Daggerfall Workshop
// Web Site:        http://www.dfworkshop.net
// License:         MIT License (http://www.opensource.org/licenses/mit-license.php)
// Source Code:     https://github.com/Interkarma/daggerfall-unity
// Original Author: Lypyl (lypyl@dfworkshop.net), Gavin Clayton (interkarma@dfworkshop.net)
// Contributors:    Hazelnut, TheLacus, Arneb
// 
// Notes:
//

using UnityEngine;
using System;
using System.Collections;
using System.Linq;
using System.IO;
using System.Globalization;
using System.Text;
using DaggerfallConnect;
using DaggerfallConnect.Utility;
using DaggerfallConnect.Arena2;
using DaggerfallWorkshop.Utility;
using DaggerfallWorkshop.Game.UserInterface;
using System.Collections.Generic;
using Wenzil.Console;
using Wenzil.Console.Commands;
using DaggerfallWorkshop.Game.Utility;
using DaggerfallWorkshop.Game.Serialization;
using DaggerfallWorkshop.Utility.AssetInjection;
using DaggerfallWorkshop.Game.Questing;
using Newtonsoft.Json;

namespace DaggerfallWorkshop.Game.UserInterfaceWindows
{
    /// <summary>
    /// Implements Daggerfall's travel map.
    /// </summary>
    public class DaggerfallTravelMapWindow : DaggerfallPopupWindow
    {
        #region Fields

        protected const int betonyIndex = 19;

        protected const string overworldImgName                       = "TRAV0I00.IMG";
        protected const string regionPickerImgName                    = "TRAV0I01.IMG";
        protected const string findAtButtonImgName                    = "TRAV0I03.IMG";
        protected const string locationFilterButtonEnabledImgName     = "TRAV01I0.IMG";
        protected const string locationFilterButtonDisabledImgName    = "TRAV01I1.IMG";
        protected const string downArrowImgName                       = "TRAVAI05.IMG";
        protected const string upArrowImgName                         = "TRAVBI05.IMG";
        protected const string rightArrowImgName                      = "TRAVCI05.IMG";
        protected const string leftArrowImgName                       = "TRAVDI05.IMG";
        protected const string regionBorderImgName                    = "MBRD00I0.IMG";
        protected const string colorPaletteColName                    = "FMAP_PAL.COL";
        protected const string toggleRegionName                       = "politicToggle";
        protected const string toggleClimateName                      = "climateToggle";
        protected const int regionPanelOffset                         = 12;
        protected const int identifyFlashCount                        = 4;
        protected const int identifyFlashCountSelected                = 2;
        protected const float identifyFlashInterval                   = 0.5f;
        protected const int dotsOutlineThickness                      = 1;
        protected const int mapAlphaChannel                           = 180;
        protected Color32 dotOutlineColor                             = new Color32(0, 0, 0, 128);
        protected Vector2[] outlineDisplacements =
        {
            new Vector2(-0.5f, -0f),
            new Vector2(0f, -0.5f),
            new Vector2(0f, 0.5f),
            new Vector2(0.5f, 0f)
        };

        protected DaggerfallTravelPopUp popUp;

        protected Dictionary<string, Vector2> offsetLookup = new Dictionary<string, Vector2>();
        protected string[] selectedRegionMapNames;

        protected Place gotoPlace; // Used by journal click-through to fast travel to a specific quest location

        protected DFBitmap regionPickerBitmap;
        protected Color32[] dynamicTravelMap;
        protected int[] borderGroupBuffer;
        protected bool[] borderLandBuffer;
        protected int[] provinceGroupByRegion;
        protected const int travelMapWidth = 320;
        protected const int travelMapHeight = 200;
        protected const int mapViewHeight = 200;
        protected const int tileCacheCapacity = 1152;
        protected const int regionTileCacheCapacity = 16;
        protected const int tilePrefetchMargin = 3;
        protected const int tilePrefetchBudgetPerFrame = 8;
        // At this zoom individual regions are too small to read as borders, so
        // the border pass groups them by province instead.
        protected const float provinceBorderScale = 12f;
        protected const int mapLabelPoolSize = 256;
        protected const float mapLabelRegionScale = 0.7f;
        protected const float mapLabelProvinceScale = 0.9f;
        protected const int detailTileColumnsCapacity = 32;
        protected const int detailTileRowsCapacity = 24;
        protected DFRegion mouseRegion;
        protected int mouseRegionTileX = -1;
        protected int mouseRegionTileY = -1;
        protected DFRegion searchRegion;
        protected int searchRegionIndex = -1;
        protected int currentDFRegionIndex = -1;
        protected int lastQueryLocationIndex = -1;
        protected int lastQueryLocationTile = -1;
        protected string lastQueryLocationName;
        protected MapSummary locationSummary;
        protected readonly Dictionary<int, MapSummary> screenLocationIndex = new Dictionary<int, MapSummary>();

        // Detailed terrain tile cache. Only the tiles under the viewport are loaded.
        // Merged location data is kept out of this cache and loaded lazily by search/labels.
        protected readonly Dictionary<int, TravelMapTileData> tileCache = new Dictionary<int, TravelMapTileData>();
        protected readonly Dictionary<int, CachedRegionTileData> regionTileCache = new Dictionary<int, CachedRegionTileData>();
        protected long tileAccessCounter;
        protected long regionTileAccessCounter;
        protected Texture2D tileDecodeTexture;
        protected readonly Queue<int> tilePrefetchQueue = new Queue<int>();
        protected int prefetchViewMinX = int.MinValue;
        protected int prefetchViewMaxX = int.MinValue;
        protected int prefetchViewMinY = int.MinValue;
        protected int prefetchViewMaxY = int.MinValue;

        // Per-frame viewport sampling grid reused by the base map and overlays.
        protected readonly int[] renderWorldX = new int[travelMapWidth];
        protected readonly int[] renderWorldY = new int[mapViewHeight];
        protected readonly int[] renderOverviewColumnX = new int[travelMapWidth];
        protected readonly int[] renderOverviewRowOffset = new int[mapViewHeight];
        protected readonly int[] renderTileColumnOffset = new int[travelMapWidth];
        protected readonly int[] renderTileRowOffset = new int[mapViewHeight];
        protected readonly byte[] renderTileLocalX = new byte[travelMapWidth];
        protected readonly byte[] renderTileLocalY = new byte[mapViewHeight];
        protected readonly bool[] renderColumnInWorld = new bool[travelMapWidth];
        protected readonly bool[] renderRowInWorld = new bool[mapViewHeight];
        protected readonly TravelMapTileData[][] renderTileRows = CreateRenderTileRows();
        protected bool renderSamplesValid;
        protected int renderSamplesOriginX;
        protected int renderSamplesOriginY;
        protected float renderSamplesScale;
        protected bool renderSamplesOverview;

        protected class CachedRegionTileData
        {
            public DFRegion Region;
            public long LastAccess;
        }

        static TravelMapTileData[][] CreateRenderTileRows()
        {
            TravelMapTileData[][] rows = new TravelMapTileData[detailTileRowsCapacity][];
            for (int i = 0; i < rows.Length; i++)
                rows[i] = new TravelMapTileData[detailTileColumnsCapacity];
            return rows;
        }

        // Cached low-resolution overview sampled at zoomed-out scales.
        protected Color32[] overviewPoliticPixels;
        protected Color32[] overviewClimatePixels;
        protected Color32[] overviewHeightPixels;
        protected int overviewWidth;
        protected int overviewHeight;
        protected bool overviewAvailable;

        // Global location index used to draw dots without scanning every screen pixel.
        protected Dictionary<ulong, MapSummary> globalLocationIndex;
        protected bool globalLocationIndexLoaded;
        protected bool globalLocationIndexComplete;

        // Index entries bucketed by world tile so close-zoom redraws only inspect nearby locations.
        // The flat list preserves original dictionary iteration order for overlapping dots.
        protected struct TravelMapLocationDot
        {
            public MapSummary Summary;
            public int X;
            public int Y;
        }
        protected List<TravelMapLocationDot> globalLocationDots;
        protected Dictionary<int, List<int>> globalLocationDotsByTile;
        protected readonly List<int> locationDotCandidates = new List<int>();

        protected struct GlobalSearchLocation
        {
            public string Name;
            public MapSummary Summary;
        }
        protected string[] globalSearchNames;
        protected readonly Dictionary<string, int> globalSearchNameLookup = new Dictionary<string, int>();
        protected readonly List<GlobalSearchLocation> globalSearchLocations = new List<GlobalSearchLocation>();
        protected readonly Dictionary<string, MapSummary> lastPickerSummaries = new Dictionary<string, MapSummary>();
        protected bool globalSearchDictionaryBuilt;

        // View state. mapScale is world pixels per screen pixel.
        protected float mapScale = 0.5f;
        protected float minMapScale = 0.125f;
        protected float maxMapScale = 30.72f;
        protected float zoomStep = 1.25f;
        protected bool mapDirty = true;
        protected bool lastRevealState;
        protected bool isPanning;
        protected bool panMoved;
        protected Vector2 panStartMouse;
        protected Vector2 panLastMouse;
        protected bool lastMapWasOverview;

        protected KeyCode toggleClosedBinding;

        protected Panel borderPanel;
        protected Panel regionTextureOverlayPanel;
        protected Panel[] regionLocationDotsOutlinesOverlayPanel;
        protected Panel regionLocationDotsOverlayPanel;
        protected Panel regionPanel;
        protected Panel climatePanel;
        protected Panel playerRegionOverlayPanel;
        protected Panel identifyOverlayPanel;
        protected Panel mapLabelsPanel;

        protected TextLabel regionLabel;
        protected string lastRegionLabelText;

        protected TextLabel[] mapLabelPool;
        protected int[] mapLabelVisited;
        protected int[] mapLabelQueue;
        protected int[] mapLabelBestComponent;
        protected Rect[] mapLabelPlacedRects;
        protected struct MapLabelComponent
        {
            public int Group;
            public int Area;
            public int SumX;
            public int SumY;
            public int MinX;
            public int MaxX;
            public int MinY;
            public int MaxY;
        }
        protected readonly List<MapLabelComponent> mapLabelComponents = new List<MapLabelComponent>();
        protected readonly List<int> mapLabelCandidates = new List<int>();

        protected Texture2D overworldTexture;
        protected Texture2D identifyTexture;
        protected Texture2D locationDotsTexture;
        protected Texture2D locationDotsOutlineTexture;
        protected Texture2D findButtonTexture;
        protected Texture2D atButtonTexture;
        protected Texture2D dungeonFilterButtonEnabled;
        protected Texture2D dungeonFilterButtonDisabled;
        protected Texture2D templesFilterButtonEnabled;
        protected Texture2D templesFilterButtonDisabled;
        protected Texture2D homesFilterButtonEnabled;
        protected Texture2D homesFilterButtonDisabled;
        protected Texture2D townsFilterButtonEnabled;
        protected Texture2D townsFilterButtonDisabled;
        protected Texture2D upArrowTexture;
        protected Texture2D downArrowTexture;
        protected Texture2D leftArrowTexture;
        protected Texture2D rightArrowTexture;
        protected Texture2D borderTexture;
        protected Texture2D toggleRegionTexture;
        protected Texture2D toggleClimateTexture;
        protected Texture2D regionTexture;
        protected Texture2D climateTexture;

        protected Button findButton;
        protected Button atButton;
        protected Button exitButton;
        protected Button upArrowButton    = new Button();
        protected Button downArrowButton      = new Button();
        protected Button dungeonsFilterButton     = new Button();
        protected Button templesFilterButton      = new Button();
        protected Button homesFilterButton        = new Button();
        protected Button townsFilterButton        = new Button();
        protected Button regionToggleButton       = new Button();
        protected Button climateToggleButton       = new Button();

        protected Rect playerRegionOverlayPanelRect   = new Rect(0, 0, 320, 200);
        protected Rect regionTextureOverlayPanelRect  = new Rect(0, 0, 320, 200);
        protected Rect regionPanelRect                = new Rect(0, 0, 320, 200);
        protected Rect climatePanelRect               = new Rect(0, 0, 320, 200);
        protected Rect dungeonsFilterButtonSrcRect    = new Rect(0, 0, 99, 11);
        protected Rect templesFilterButtonSrcRect     = new Rect(0, 11, 99, 11);
        protected Rect homesFilterButtonSrcRect       = new Rect(99, 0, 80, 11);
        protected Rect townsFilterButtonSrcRect       = new Rect(99, 11, 80, 11);
        protected Rect findButtonRect                 = new Rect(0, 0, 45, 11);
        protected Rect atButtonRect                   = new Rect(0, 11, 45, 11);
        protected Rect politicButtonRect              = new Rect(0, 0, 42, 9);
        protected Rect climateButtonRect              = new Rect(0, 0, 42, 9);

        protected Color32[] identifyPixelBuffer;
        protected Color32[] locationDotsPixelBuffer;
        protected Color32[] locationDotsOutlinePixelBuffer;
        protected Color32[] locationPixelColors;              // Pixel colors for different location types
        protected Color identifyFlashColor;
        protected Color32[] regionBuffer;
        protected Color32[] climateBuffer;
        protected Color32[] regionColourLut;
        protected Color32[] climateColourLut;

        protected DFPosition mapCenter;
        protected int mouseOverRegion             = -1;
        protected int selectedRegion              = -1;
        protected int mapIndex                    = 0;        // Current index of loaded map from selectedRegionMapNames
        protected float scale                     = 1.0f;
        protected float identifyLastChangeTime    = 0;
        protected float identifyChanges           = 0;

        protected bool identifyState          = false;
        protected bool identifying            = false;
        protected bool locationSelected       = false;
        protected bool findingLocation        = false;
        protected bool zoom                   = false;        // Toggles zoom mode
        protected bool teleportationTravel    = false;        // Indicates travel should be by teleportation
        protected static bool revealUndiscoveredLocations;    // Flag used to indicate cheat/debugging mode for revealing undiscovered locations

        protected bool filterDungeons = false;
        protected bool filterTemples = false;
        protected bool filterHomes = false;
        protected bool filterTowns = false;
        protected bool regionToggle = false;
        protected bool climateToggle = false;

        protected Vector2 lastMousePos = Vector2.zero;
        protected Vector2 zoomOffset = Vector2.zero;
        protected Vector2 zoomPosition = Vector2.zero;

        protected readonly Dictionary<string, Texture2D> regionTextures = new Dictionary<string, Texture2D>();
        protected readonly Dictionary<int, Texture2D> importedOverlays = new Dictionary<int, Texture2D>();

        protected readonly int maxMatchingResults = 1000;
        protected string distanceRegionName = null;
        protected IDistance distance;

        // Populated with localized names whenever player searches or lists inside this region
        // Used to complete search and list on localized names over canonical names
        protected Dictionary<string, int> localizedMapNameLookup = new Dictionary<string, int>();

        #endregion

        #region Properties

        protected string RegionImgName { get; set; }

        protected bool HasMultipleMaps
        {
            get { return (selectedRegionMapNames.Length > 1) ? true : false; }
        }

        protected bool HasVerticalMaps
        {
            get { return (selectedRegionMapNames.Length > 2) ? true : false; }
        }

        protected bool RegionSelected
        {
            get { return selectedRegion != -1; }
        }

        protected bool MouseOverRegion
        {
            get { return mouseOverRegion != -1; }
        }

        protected bool MouseOverOtherRegion
        {
            get { return RegionSelected && (selectedRegion != mouseOverRegion); }
        }

        protected bool FindingLocation
        {
            get { return identifying && findingLocation; }
        }

        public MapSummary LocationSummary { get => locationSummary; }

        public void ActivateTeleportationTravel()
        {
            teleportationTravel = true;
        }

        public void GotoPlace(Place place)
        {
            gotoPlace = place;
        }

        #endregion

        #region Constructors

        public DaggerfallTravelMapWindow(IUserInterfaceManager uiManager)
            : base(uiManager)
        {
            // Register console commands
            try
            {
                TravelMapConsoleCommands.RegisterCommands();
            }
            catch (Exception ex)
            {
                // Debug.LogError(string.Format("Error Registering Travelmap Console commands: {0}", ex.Message));
            }

            // Prevent duplicate close calls with base class's exitKey (Escape)
            AllowCancel = false;
        }

        #endregion

        #region User Interface

        protected override void Setup()
        {
            ParentPanel.BackgroundColor = Color.black;

            // Set location pixel colors and identify flash color from palette file
            DFPalette colors = new DFPalette();
            if (!colors.Load(Arena2Overlay.Resolve(Path.Combine(DaggerfallUnity.Instance.Arena2Path, colorPaletteColName))))
                throw new Exception("DaggerfallTravelMap: Could not load color palette.");

            locationPixelColors = new Color32[]
            {
                new Color32(colors.GetRed(237), colors.GetGreen(237), colors.GetBlue(237), 255),  //dunglab (R215, G119, B39)
                new Color32(colors.GetRed(240), colors.GetGreen(240), colors.GetBlue(240), 255),  //dungkeep (R191, G87, B27)
                new Color32(colors.GetRed(243), colors.GetGreen(243), colors.GetBlue(243), 255),  //dungruin (R171, G51, B15)
                new Color32(colors.GetRed(246), colors.GetGreen(246), colors.GetBlue(246), 255),  //dungminor (R147, G15, B7)
                new Color32(colors.GetRed(0), colors.GetGreen(0), colors.GetBlue(0), 255),        //coven (R15, G15, B15)
                new Color32(colors.GetRed(53), colors.GetGreen(53), colors.GetBlue(53), 255),     //farms (R165, G100, B70)
                new Color32(colors.GetRed(51), colors.GetGreen(51), colors.GetBlue(51), 255),     //wealthy (R193, G133, B100)
                new Color32(colors.GetRed(55), colors.GetGreen(55), colors.GetBlue(55), 255),     //poor (R140, G86, B55)
                new Color32(colors.GetRed(96), colors.GetGreen(96), colors.GetBlue(96), 255),     //temple (R176, G205, B255)
                new Color32(colors.GetRed(101), colors.GetGreen(101), colors.GetBlue(101), 255),  //cult (R68, G124, B192)
                new Color32(colors.GetRed(39), colors.GetGreen(39), colors.GetBlue(39), 255),     //tavern (R126, G81, B89)
                new Color32(colors.GetRed(33), colors.GetGreen(33), colors.GetBlue(33), 255),     //city (R220, G177, B177)
                new Color32(colors.GetRed(35), colors.GetGreen(35), colors.GetBlue(35), 255),     //hamlet (R188, G138, B138)
                new Color32(colors.GetRed(37), colors.GetGreen(37), colors.GetBlue(37), 255),     //village (R155, G105, B106)
            };

            identifyFlashColor = new Color32(colors.GetRed(244), colors.GetGreen(244), colors.GetBlue(244), 255); // (R163, G39, B15)

            // Handle clicks
            NativePanel.OnMouseClick += ClickHandler;

            // Setup buttons for first time
            LoadButtonTextures();
            UpdateSearchButtons();

            // Region overlay panel
            regionTextureOverlayPanel = DaggerfallUI.AddPanel(regionTextureOverlayPanelRect, NativePanel);
            regionTextureOverlayPanel.Enabled = false;

            // Location dots overlay panel
            if (DaggerfallUnity.Settings.TravelMapLocationsOutline)
            {
                regionLocationDotsOutlinesOverlayPanel = new Panel[outlineDisplacements.Length];
                for (int i = 0; i < outlineDisplacements.Length; i++)
                {
                    Rect modifedPanelRect = regionTextureOverlayPanelRect;
                    modifedPanelRect.x += outlineDisplacements[i].x * dotsOutlineThickness / NativePanel.LocalScale.x;
                    modifedPanelRect.y += outlineDisplacements[i].y * dotsOutlineThickness / NativePanel.LocalScale.y;
                    regionLocationDotsOutlinesOverlayPanel[i] = DaggerfallUI.AddPanel(modifedPanelRect, NativePanel);
                    regionLocationDotsOutlinesOverlayPanel[i].Enabled = false;
                }
            }
            regionLocationDotsOverlayPanel = DaggerfallUI.AddPanel(regionTextureOverlayPanelRect, NativePanel);
            regionLocationDotsOverlayPanel.Enabled = true;

            regionPanel = DaggerfallUI.AddPanel(regionPanelRect, NativePanel);
            regionPanel.Enabled = false;

            climatePanel = DaggerfallUI.AddPanel(climatePanelRect, NativePanel);
            climatePanel.Enabled = false;

            // Current region overlay panel
            playerRegionOverlayPanel = DaggerfallUI.AddPanel(playerRegionOverlayPanelRect, NativePanel);
            playerRegionOverlayPanel.Enabled = false;

            // Region/province name labels shown when all structure filters are off.
            SetupMapLabels();

            // Overlay for the region panel
            identifyOverlayPanel = DaggerfallUI.AddPanel(regionTextureOverlayPanelRect, NativePanel);
            identifyOverlayPanel.Enabled = true;

            // Add region/coordinate label last so it renders above the map overlays and
            // location markers, like the bottom HUD buttons.
            regionLabel = DaggerfallUI.AddTextLabel(DaggerfallUI.DefaultFont, new Vector2(0, 2), string.Empty, NativePanel);
            regionLabel.HorizontalAlignment = HorizontalAlignment.Center;

            // Borders around the region maps
            // borderTexture = DaggerfallUI.GetTextureFromImg(regionBorderImgName);
            // borderPanel = DaggerfallUI.AddPanel(new Rect(new Vector2(0, regionTextureOverlayPanelRect.position.y), regionTextureOverlayPanelRect.size), NativePanel);
            // borderPanel.BackgroundTexture = borderTexture;
            // borderPanel.Enabled = false;

            // Setup all reusable map buffers and textures before first render.
            SetupPixelBuffer();
            SetupRegionBuffer();
            SetupClimateBuffer();

            // Load the low-resolution world overview and global location index.
            LoadOverview();
            LoadGlobalLocationIndex();
            UpdateMapScaleLimits();

            // Load native overworld texture
            mapCenter = TravelTimeCalculator.GetPlayerTravelPosition();
            ClampMapCenter();
            SetupTravelMap();

            // Identify current region
            // StartIdentify();
            // UpdateIdentifyTextureForPlayerRegion();
            RenderMapIfDirty();
            SetupButtons();
        }

        public override void OnPush()
        {
            base.OnPush();

            toggleClosedBinding = InputManager.Instance.GetBinding(InputManager.Actions.TravelMap);

            if (IsSetup)
            {
                MarkMapDirty();
                lastRevealState = revealUndiscoveredLocations;
                // StartIdentify();
                // UpdateIdentifyTextureForPlayerRegion();
                // CloseRegionPanel();
            }

        }

        public override void OnPop()
        {
            base.OnPop();
            teleportationTravel = false;
            findingLocation = false;
            gotoPlace = null;
            distanceRegionName = null;
            distance = null;
            globalSearchDictionaryBuilt = false;
            lastPickerSummaries.Clear();
            tilePrefetchQueue.Clear();
            prefetchViewMinX = prefetchViewMaxX = prefetchViewMinY = prefetchViewMaxY = int.MinValue;
        }

        public override void Update()
        {
            base.Update();

            // Toggle window closed with same hotkey used to open it
            if (InputManager.Instance.GetKeyUp(toggleClosedBinding) || InputManager.Instance.GetBackButtonUp())
            {
                CloseWindow();
            }

            if (lastRevealState != revealUndiscoveredLocations)
            {
                lastRevealState = revealUndiscoveredLocations;
                MarkMapDirty();
            }

            // Input handling
            HotkeySequence.KeyModifiers keyModifiers = HotkeySequence.GetKeyboardKeyModifiers();
            Vector2 currentMousePos = new Vector2((NativePanel.ScaledMousePosition.x), (NativePanel.ScaledMousePosition.y));

            bool viewChanged = mapDirty;
            HandleMapInput(currentMousePos);
            viewChanged |= mapDirty;
            RenderMapIfDirty();
            ProcessTilePrefetch();

            if (viewChanged || currentMousePos != lastMousePos)
            {
                lastMousePos = currentMousePos;
                UpdateMouseOverRegion();
                UpdateMouseOverTile();
                UpdateMouseOverLocation();
            }

            UpdateRegionLabel();

            if (DaggerfallShortcut.GetBinding(DaggerfallShortcut.Buttons.TravelMapList).IsUpWith(keyModifiers))
            {

                if (GetSearchRegion().LocationCount < 1)
                    return;

                string[] locations = GetCurrentRegionLocalizedMapNames().OrderBy(p => p).ToArray();
                ShowLocationPicker(locations, true);
            }
            else if (DaggerfallShortcut.GetBinding(DaggerfallShortcut.Buttons.TravelMapFind).IsUpWith(keyModifiers))
                FindlocationButtonClickHandler(null, Vector2.zero);
            else
            {
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
                {
                    // if (identifying)
                        // OpenRegionPanel(GetPlayerRegion());
                }
            }

            // Keep the I'm At / selected-location crosshair following map panning and zooming.
            if (identifying && hasIdentifyPosition && viewChanged)
                RefreshIdentifyCrosshair();

            // Show/hide identify panel when identify is running
            identifyOverlayPanel.Enabled = identifying && identifyState;
            AnimateIdentify();

            // If a goto location specified, find it and ask if player wants to travel.
            if (gotoPlace != null)
            {
                // Get localized name for search with fallback to canonical name
                string localizedGotoPlaceName = TextManager.Instance.GetLocalizedLocationName(gotoPlace.SiteDetails.mapId, gotoPlace.SiteDetails.locationName);

                // Open the destination tile and search for localizedGotoPlaceName.
                int tileIndex = gotoPlace.SiteDetails.tileIndex;
                if (tileIndex >= 0 && tileIndex < MapsFile.TileX * MapsFile.TileY)
                {
                    mouseRegionTileX = tileIndex % MapsFile.TileX;
                    mouseRegionTileY = tileIndex / MapsFile.TileX;
                }
                mouseOverRegion = MapsFile.PatchRegionIndex(gotoPlace.SiteDetails.regionIndex, gotoPlace.SiteDetails.regionName);
                // OpenRegionPanel(mouseOverRegion);
                // UpdateRegionLabel();
                HandleLocationFindEvent(null, localizedGotoPlaceName);
                gotoPlace = null;
            }
        }

        #endregion

        #region Setup

        // Initial button setup
        void SetupButtons()
        {
            // Exit button
            // exitButton = DaggerfallUI.AddButton(new Rect(278, 175, 39, 22), NativePanel);
            // exitButton.OnMouseClick += ExitButtonClickHandler;

            // Find button
            findButton = DaggerfallUI.AddButton(new Rect(3, 175, findButtonRect.width, findButtonRect.height), NativePanel);
            findButton.BackgroundTexture = findButtonTexture;
            findButton.OnMouseClick += FindlocationButtonClickHandler;

            // I'm At button: Explorer always has it, ProjectN keeps the
            // existing Climate Survival requirement.
            if (DaggerfallUnity.Settings.WorldMapSystem == 1 ||
                GameManager.Instance.PlayerGPS.CheckSurvivalSkillPresence(GameManager.Instance.PlayerEntity.Career.ClimateSurvival))
            {
                atButton = DaggerfallUI.AddButton(new Rect(3, 186, atButtonRect.width, atButtonRect.height), NativePanel);
                atButton.BackgroundTexture = atButtonTexture;
                atButton.OnMouseClick += AtButtonClickHandler;
            }

            // Dungeons filter button
            dungeonsFilterButton.Position = new Vector2(50, 175);
            dungeonsFilterButton.Size = new Vector2(dungeonsFilterButtonSrcRect.width, dungeonsFilterButtonSrcRect.height);
            dungeonsFilterButton.Name = "dungeonsFilterButton";
            dungeonsFilterButton.OnMouseClick += FilterButtonClickHandler;
            NativePanel.Components.Add(dungeonsFilterButton);

            // Temples filter button
            templesFilterButton.Position = new Vector2(50, 186);
            templesFilterButton.Size = new Vector2(templesFilterButtonSrcRect.width, templesFilterButtonSrcRect.height);
            templesFilterButton.Name = "templesFilterButton";
            templesFilterButton.OnMouseClick += FilterButtonClickHandler;
            NativePanel.Components.Add(templesFilterButton);

            // Homes filter button
            homesFilterButton.Position = new Vector2(149, 175);
            homesFilterButton.Size = new Vector2(homesFilterButtonSrcRect.width, homesFilterButtonSrcRect.height);
            homesFilterButton.Name = "homesFilterButton";
            homesFilterButton.OnMouseClick += FilterButtonClickHandler;
            NativePanel.Components.Add(homesFilterButton);

            // Towns filter button
            townsFilterButton.Position = new Vector2(149, 186);
            townsFilterButton.Size = new Vector2(townsFilterButtonSrcRect.width, townsFilterButtonSrcRect.height);
            townsFilterButton.Name = "townsFilterButton";
            townsFilterButton.OnMouseClick += FilterButtonClickHandler;
            NativePanel.Components.Add(townsFilterButton);

            // Up arrow button
            upArrowButton.Position = new Vector2(230, 175);
            upArrowButton.Size = new Vector2(22, 20);
            // verticalArrowButton.Enabled = false;
            NativePanel.Components.Add(upArrowButton);
            upArrowButton.Name = "upArrowButton";
            upArrowButton.BackgroundTexture = upArrowTexture;
            upArrowButton.OnMouseClick += ArrowButtonClickHandler;

            // Down arrow button
            downArrowButton.Position = new Vector2(253, 175);
            downArrowButton.Size = new Vector2(22, 20);
            // verticalArrowButton.Enabled = false;
            NativePanel.Components.Add(downArrowButton);
            downArrowButton.Name = "downArrowButton";
            downArrowButton.BackgroundTexture = downArrowTexture;
            downArrowButton.OnMouseClick += ArrowButtonClickHandler;

            // Region toggle button
            regionToggleButton.Position = new Vector2(276, 175);
            regionToggleButton.Size = new Vector2(politicButtonRect.width, politicButtonRect.height);
            NativePanel.Components.Add(regionToggleButton);
            regionToggleButton.Name = "regionToggleButton";
            regionToggleButton.BackgroundTexture = toggleRegionTexture;
            regionToggleButton.OnMouseClick += ToggleButtonClickHandler;

            // Climate toggle button
            climateToggleButton.Position = new Vector2(276, 186);
            climateToggleButton.Size = new Vector2(climateButtonRect.width, climateButtonRect.height);
            NativePanel.Components.Add(climateToggleButton);
            climateToggleButton.Name = "climateToggleButton";
            climateToggleButton.BackgroundTexture = toggleClimateTexture;
            climateToggleButton.OnMouseClick += ToggleButtonClickHandler;

            // Store toggle closed binding for this window
            toggleClosedBinding = InputManager.Instance.GetBinding(InputManager.Actions.TravelMap);

        }

        // Loads textures for buttons
        void LoadButtonTextures()
        {
            Texture2D baselocationFilterButtonEnabledText = ImageReader.GetTexture(locationFilterButtonEnabledImgName);
            Texture2D baselocationFilterButtonDisabledText = ImageReader.GetTexture(locationFilterButtonDisabledImgName);
            DFSize baseSize = new DFSize(179, 22);

            // Dungeons toggle button
            dungeonFilterButtonEnabled = ImageReader.GetSubTexture(baselocationFilterButtonEnabledText, dungeonsFilterButtonSrcRect, baseSize);
            dungeonFilterButtonDisabled = ImageReader.GetSubTexture(baselocationFilterButtonDisabledText, dungeonsFilterButtonSrcRect, baseSize);

            // Dungeons toggle button
            templesFilterButtonEnabled = ImageReader.GetSubTexture(baselocationFilterButtonEnabledText, templesFilterButtonSrcRect, baseSize);
            templesFilterButtonDisabled = ImageReader.GetSubTexture(baselocationFilterButtonDisabledText, templesFilterButtonSrcRect, baseSize);

            // Homes toggle button
            homesFilterButtonEnabled = ImageReader.GetSubTexture(baselocationFilterButtonEnabledText, homesFilterButtonSrcRect, baseSize);
            homesFilterButtonDisabled = ImageReader.GetSubTexture(baselocationFilterButtonDisabledText, homesFilterButtonSrcRect, baseSize);

            // Towns toggle button
            townsFilterButtonEnabled = ImageReader.GetSubTexture(baselocationFilterButtonEnabledText, townsFilterButtonSrcRect, baseSize);
            townsFilterButtonDisabled = ImageReader.GetSubTexture(baselocationFilterButtonDisabledText, townsFilterButtonSrcRect, baseSize);

            DFSize buttonsFullSize = new DFSize(45, 22);

            findButtonTexture = ImageReader.GetTexture(findAtButtonImgName);
            findButtonTexture = ImageReader.GetSubTexture(findButtonTexture, findButtonRect, buttonsFullSize);

            atButtonTexture = ImageReader.GetTexture(findAtButtonImgName);
            atButtonTexture = ImageReader.GetSubTexture(atButtonTexture, atButtonRect, buttonsFullSize);

            // Arrows
            upArrowTexture = ImageReader.GetTexture(upArrowImgName);
            downArrowTexture = ImageReader.GetTexture(downArrowImgName);
            leftArrowTexture = ImageReader.GetTexture(leftArrowImgName);
            rightArrowTexture = ImageReader.GetTexture(rightArrowImgName);

            // Toggles  
            if (!TextureReplacement.TryImportTexture(toggleRegionName, true, out toggleRegionTexture))
                toggleRegionTexture = Resources.Load<Texture2D>(toggleRegionName);

            if (!TextureReplacement.TryImportTexture(toggleClimateName, true, out toggleClimateTexture))
                toggleClimateTexture = Resources.Load<Texture2D>(toggleClimateName);
        }

        #endregion

        #region Map Texture Management

        protected virtual void SetupPixelBuffer()
        {
            int pixelCount = travelMapWidth * travelMapHeight;

            locationDotsOutlinePixelBuffer = new Color32[pixelCount];
            locationDotsPixelBuffer = new Color32[pixelCount];
            identifyPixelBuffer = new Color32[pixelCount];

            locationDotsOutlineTexture = new Texture2D(travelMapWidth, travelMapHeight, TextureFormat.ARGB32, false);
            locationDotsOutlineTexture.filterMode = FilterMode.Point;
            locationDotsTexture = new Texture2D(travelMapWidth, travelMapHeight, TextureFormat.ARGB32, false);
            locationDotsTexture.filterMode = FilterMode.Point;
            identifyTexture = new Texture2D(travelMapWidth, travelMapHeight, TextureFormat.ARGB32, false);
            identifyTexture.filterMode = FilterMode.Point;
            overworldTexture = new Texture2D(travelMapWidth, travelMapHeight, TextureFormat.ARGB32, false);
            overworldTexture.filterMode = FilterMode.Point;
            dynamicTravelMap = new Color32[pixelCount];
            borderGroupBuffer = new int[pixelCount];
            borderLandBuffer = new bool[pixelCount];
        }

        protected virtual void SetupMapLabels()
        {
            mapLabelsPanel = DaggerfallUI.AddPanel(regionTextureOverlayPanelRect, NativePanel);
            mapLabelsPanel.Enabled = false;
            mapLabelPool = new TextLabel[mapLabelPoolSize];
            for (int i = 0; i < mapLabelPool.Length; i++)
            {
                TextLabel label = DaggerfallUI.AddTextLabel(DaggerfallUI.DefaultFont, Vector2.zero, string.Empty, mapLabelsPanel);
                label.HorizontalAlignment = HorizontalAlignment.None;
                label.VerticalAlignment = VerticalAlignment.None;
                label.Enabled = false;
                mapLabelPool[i] = label;
            }
        }

        // Kept as a compatibility hook for existing call sites. The map now renders
        // from the viewport and a bounded tile cache, so this only marks a redraw.
        protected virtual void UpdateTilesLoaded()
        {
            ClampMapCenter();
            MarkMapDirty();
        }

        protected virtual void MarkMapDirty()
        {
            mapDirty = true;
        }

        protected virtual void RenderMapIfDirty()
        {
            if (!mapDirty)
                return;

            mapDirty = false;
            ClampMapCenter();
            RenderBaseMap();
            UpdateMapLabels();
            UpdateRegionAreaTexture();
            UpdateClimateAreaTexture();
            UpdateMapLocationDotsTexture();
        }

        protected virtual void UpdateMapScaleLimits()
        {
            // Allow zooming out far enough to show the entire current world.
            // The old 12.5 limit only covered a 4000x2500 crop, which is too
            // small for the full 27008x13504 map.
            float worldFitScale = Mathf.Max(
                (float)MapsFile.WorldWidth / travelMapWidth,
                (float)MapsFile.WorldHeight / mapViewHeight);
            maxMapScale = overviewAvailable ? Mathf.Max(12.5f, worldFitScale) : 2f;
            minMapScale = 0.125f;
            mapScale = Mathf.Clamp(mapScale, minMapScale, maxMapScale);
        }

        protected virtual bool UseOverview
        {
            get
            {
                float threshold = Mathf.Clamp(DaggerfallUnity.Settings.WorldMapDetailThreshold, 0.25f, 8f);
                return overviewAvailable && mapScale >= threshold;
            }
        }

        protected virtual bool UseProvinceBorders
        {
            get { return mapScale >= provinceBorderScale; }
        }

        protected virtual bool ShowMapRegionLabels
        {
            get { return filterDungeons && filterTemples && filterHomes && filterTowns; }
        }

        protected virtual Rect MapInputRect
        {
            get { return new Rect(0, 0, travelMapWidth, 174); }
        }

        protected virtual int MapOriginX
        {
            get { return Mathf.RoundToInt(mapCenter.X - (travelMapWidth * mapScale * 0.5f)); }
        }

        protected virtual int MapOriginY
        {
            get { return Mathf.RoundToInt(mapCenter.Y - (mapViewHeight * mapScale * 0.5f)); }
        }

        protected virtual int ScreenToWorldX(int screenX)
        {
            return MapOriginX + (int)(screenX * mapScale);
        }

        protected virtual int ScreenToWorldY(int screenY)
        {
            return MapOriginY + (int)(screenY * mapScale);
        }

        protected virtual void ClampMapCenter()
        {
            float halfWidth = travelMapWidth * mapScale * 0.5f;
            float halfHeight = mapViewHeight * mapScale * 0.5f;

            if (halfWidth * 2f >= MapsFile.WorldWidth)
                mapCenter.X = MapsFile.WorldWidth / 2;
            else
                mapCenter.X = Mathf.Clamp(mapCenter.X, Mathf.CeilToInt(halfWidth), Mathf.FloorToInt(MapsFile.WorldWidth - halfWidth));

            if (halfHeight * 2f >= MapsFile.WorldHeight)
                mapCenter.Y = MapsFile.WorldHeight / 2;
            else
                mapCenter.Y = Mathf.Clamp(mapCenter.Y, Mathf.CeilToInt(halfHeight), Mathf.FloorToInt(MapsFile.WorldHeight - halfHeight));
        }

        protected virtual void HandleMapInput(Vector2 mouse)
        {
            bool mapHovered = MapInputRect.Contains(mouse);

            bool panButtonDown = InputManager.Instance.GetMouseButtonDown(1) || InputManager.Instance.GetMouseButtonDown(2);
            bool panButtonHeld = InputManager.Instance.GetMouseButton(1) || InputManager.Instance.GetMouseButton(2);

            if (!isPanning && mapHovered && panButtonDown)
            {
                isPanning = true;
                panMoved = false;
                panStartMouse = mouse;
                panLastMouse = mouse;
            }

            if (isPanning)
            {
                if (panButtonHeld)
                {
                    Vector2 totalDelta = mouse - panStartMouse;
                    if (totalDelta.sqrMagnitude > 4f)
                        panMoved = true;

                    if (panMoved)
                    {
                        int oldCenterX = mapCenter.X;
                        int oldCenterY = mapCenter.Y;
                        Vector2 delta = mouse - panLastMouse;
                        mapCenter.X -= Mathf.RoundToInt(delta.x * mapScale);
                        mapCenter.Y -= Mathf.RoundToInt(delta.y * mapScale);
                        ClampMapCenter();
                        if (mapCenter.X != oldCenterX || mapCenter.Y != oldCenterY)
                            MarkMapDirty();
                    }
                    panLastMouse = mouse;
                }
                else
                {
                    // Preserve the old right-click jump-to-point when it was a click,
                    // not a drag.
                    if (!panMoved && InputManager.Instance.GetMouseButtonUp(1) && mapHovered)
                    {
                        int oldCenterX = mapCenter.X;
                        int oldCenterY = mapCenter.Y;
                        Vector2 target = GetCoordinates();
                        mapCenter = new DFPosition((int)target.x, (int)target.y);
                        ClampMapCenter();
                        if (mapCenter.X != oldCenterX || mapCenter.Y != oldCenterY)
                            MarkMapDirty();
                    }
                    isPanning = false;
                }
            }

            float scroll = Input.GetAxis("Mouse ScrollWheel");
            if (mapHovered && Mathf.Abs(scroll) > 0.0001f)
                ZoomAt(mouse, scroll > 0f ? 1f / zoomStep : zoomStep);
        }

        protected virtual void ZoomAt(Vector2 mouse, float factor)
        {
            Vector2 world = new Vector2(
                MapOriginX + mouse.x * mapScale,
                MapOriginY + mouse.y * mapScale);

            float newScale = Mathf.Clamp(mapScale * factor, minMapScale, maxMapScale);
            if (Mathf.Approximately(newScale, mapScale))
                return;

            mapScale = newScale;
            mapCenter.X = Mathf.RoundToInt(world.x - (mouse.x - travelMapWidth * 0.5f) * mapScale);
            mapCenter.Y = Mathf.RoundToInt(world.y - (mouse.y - mapViewHeight * 0.5f) * mapScale);
            ClampMapCenter();
            MarkMapDirty();
        }

        // Updates location dots using per-tile buckets. Close-zoom redraws only
        // inspect the location index entries near the viewport instead of all entries.
        protected virtual void UpdateMapLocationDotsTexture()
        {
            int width = travelMapWidth;
            int height = mapViewHeight;
            int originX = MapOriginX;
            int originY = MapOriginY;
            bool outlines = DaggerfallUnity.Settings.TravelMapLocationsOutline;

            Array.Clear(locationDotsPixelBuffer, 0, locationDotsPixelBuffer.Length);
            if (outlines)
                Array.Clear(locationDotsOutlinePixelBuffer, 0, locationDotsOutlinePixelBuffer.Length);
            screenLocationIndex.Clear();

            EnsureGlobalLocationIndex();
            if (globalLocationDotsByTile == null || globalLocationDots == null)
                BuildGlobalLocationDots();

            float visibleRight = originX + (width * mapScale);
            float visibleBottom = originY + (height * mapScale);
            int minTileX = Mathf.Clamp(Mathf.FloorToInt(originX / (float)MapsFile.TileDim), 0, MapsFile.TileX - 1);
            int maxTileX = Mathf.Clamp(Mathf.CeilToInt(visibleRight / MapsFile.TileDim) - 1, 0, MapsFile.TileX - 1);
            int minTileY = Mathf.Clamp(Mathf.FloorToInt(originY / (float)MapsFile.TileDim), 0, MapsFile.TileY - 1);
            int maxTileY = Mathf.Clamp(Mathf.CeilToInt(visibleBottom / MapsFile.TileDim) - 1, 0, MapsFile.TileY - 1);

            long tilesInView = (long)(maxTileX - minTileX + 1) * (maxTileY - minTileY + 1);
            int populatedTileCount = Mathf.Max(1, globalLocationDotsByTile.Count);
            if (tilesInView * 2 >= populatedTileCount)
            {
                // Wide views: the flat list is cheaper and preserves original iteration order.
                for (int i = 0; i < globalLocationDots.Count; i++)
                    PlotLocationDot(globalLocationDots[i], originX, originY, visibleRight, visibleBottom, width, height, outlines);
            }
            else
            {
                locationDotCandidates.Clear();
                for (int tileY = minTileY; tileY <= maxTileY; tileY++)
                {
                    int rowKey = tileY * MapsFile.TileX;
                    for (int tileX = minTileX; tileX <= maxTileX; tileX++)
                    {
                        List<int> bucket;
                        if (globalLocationDotsByTile.TryGetValue(rowKey + tileX, out bucket))
                            locationDotCandidates.AddRange(bucket);
                    }
                }

                // Restore global index order so overlapping dots keep the same winner.
                // Bucket entries are flat-list indices; at mapScale <= 1, distinct world
                // pixels cannot share a screen pixel, so bucket order is already enough.
                if (mapScale > 1f && locationDotCandidates.Count > 1)
                    locationDotCandidates.Sort();
                for (int i = 0; i < locationDotCandidates.Count; i++)
                    PlotLocationDot(globalLocationDots[locationDotCandidates[i]], originX, originY, visibleRight, visibleBottom, width, height, outlines);
            }

            if (outlines)
            {
                locationDotsOutlineTexture.SetPixels32(locationDotsOutlinePixelBuffer);
                locationDotsOutlineTexture.Apply(false);
                if (regionLocationDotsOutlinesOverlayPanel != null)
                    for (int i = 0; i < regionLocationDotsOutlinesOverlayPanel.Length; i++)
                        regionLocationDotsOutlinesOverlayPanel[i].BackgroundTexture = locationDotsOutlineTexture;
            }
            locationDotsTexture.SetPixels32(locationDotsPixelBuffer);
            locationDotsTexture.Apply(false);
            regionLocationDotsOverlayPanel.BackgroundTexture = locationDotsTexture;
        }

        protected virtual void PlotLocationDot(TravelMapLocationDot dot, int originX, int originY, float visibleRight, float visibleBottom, int width, int height, bool outlines)
        {
            int posX = dot.X;
            int posY = dot.Y;
            if (posX < originX || posY < originY || posX >= visibleRight || posY >= visibleBottom)
                return;

            MapSummary summary = dot.Summary;
            if (!IsLocationDiscoveredFast(summary))
                return;

            int colorIndex = GetPixelColorIndex(summary.LocationType);
            if (colorIndex == -1)
                return;

            int screenX = Mathf.FloorToInt((posX - originX) / mapScale);
            int screenY = Mathf.FloorToInt((posY - originY) / mapScale);
            if (screenX < 0 || screenX >= width || screenY < 0 || screenY >= height)
                return;

            summary.TileIndex = (posX / MapsFile.TileDim) + (posY / MapsFile.TileDim) * MapsFile.TileX;
            summary.RegionIndex = GetPoliticValue(posX, posY, true);

            int offset = (height - 1 - screenY) * width + screenX;
            locationDotsPixelBuffer[offset] = locationPixelColors[colorIndex];
            screenLocationIndex[offset] = summary;

            if (outlines)
                PlotDotOutline(offset, screenX, screenY, width, height);
        }

        protected virtual void PlotDotOutline(int offset, int x, int y, int width, int height)
        {
            if (x > 0) locationDotsOutlinePixelBuffer[offset - 1] = dotOutlineColor;
            if (x < width - 1) locationDotsOutlinePixelBuffer[offset + 1] = dotOutlineColor;
            if (y > 0) locationDotsOutlinePixelBuffer[offset + width] = dotOutlineColor;
            if (y < height - 1) locationDotsOutlinePixelBuffer[offset - width] = dotOutlineColor;
        }

        /// <summary>
        /// Determines if the current WorldCoord has a location.
        /// </summary>
        public bool HasLocation(int mapPixelX, int mapPixelY, out MapSummary locationSummary)
        {
            locationSummary = new MapSummary();
            if (mapPixelX < 0 || mapPixelY < 0 || mapPixelX >= MapsFile.WorldWidth || mapPixelY >= MapsFile.WorldHeight)
                return false;

            int tileX = mapPixelX / MapsFile.TileDim;
            int tileY = mapPixelY / MapsFile.TileDim;
            ulong id = MapsFile.GetMapPixelID(mapPixelX, mapPixelY);

            // The global index already contains the same canonical + generated set as
            // the merged tile lookup, without deserializing a whole tile on hover.
            EnsureGlobalLocationIndex();
            MapSummary summary;
            if (globalLocationIndex != null && globalLocationIndex.TryGetValue(id, out summary))
            {
                summary.ID = id;
                summary.MapID = id;
                summary.RegionIndex = GetPoliticValue(mapPixelX, mapPixelY, true);
                summary.TileIndex = tileX + tileY * MapsFile.TileX;
                locationSummary = summary;
                return true;
            }

            // A fully loaded canonical + generated index is authoritative: a miss means
            // there is no location at this pixel. Only fall back to merged tile data when
            // an index source was unavailable or incomplete.
            if (globalLocationIndexComplete)
                return false;

            DFRegion region = GetRegionForTile(tileX, tileY);
            int index;
            if (region.MapIdLookup == null || !region.MapIdLookup.TryGetValue(id, out index))
                return false;

            locationSummary.ID = region.MapTable[index].MapId;
            locationSummary.MapID = region.MapTable[index].MapId;
            locationSummary.RegionIndex = GetPoliticValue(mapPixelX, mapPixelY, true);
            locationSummary.TileIndex = tileX + tileY * MapsFile.TileX;
            locationSummary.MapIndex = index;
            locationSummary.LocationType = region.MapTable[index].LocationType;
            locationSummary.DungeonType = region.MapTable[index].DungeonType;
            locationSummary.Discovered = region.MapTable[index].Discovered;
            locationSummary.Name = region.MapNames != null && index < region.MapNames.Length ? region.MapNames[index] : null;
            return true;
        }

        public bool HasLocation(int mapPixelX, int mapPixelY)
        {
            MapSummary summary;
            return HasLocation(mapPixelX, mapPixelY, out summary);
        }

        protected virtual void EnsureTileClimate(int tileX, int tileY, TravelMapTileData tile)
        {
            if (tile == null || tile.ClimateLoaded)
                return;
            tile.Climate = LoadTileMatrix("climate", tileX, tileY, out tile.HasClimate);
            tile.ClimateLoaded = true;
        }

        void QueueTilePrefetch(int minTileX, int maxTileX, int minTileY, int maxTileY)
        {
            tilePrefetchQueue.Clear();
            for (int ring = 1; ring <= tilePrefetchMargin; ring++)
            {
                int left = Mathf.Max(0, minTileX - ring);
                int right = Mathf.Min(MapsFile.TileX - 1, maxTileX + ring);
                int top = minTileY - ring;
                int bottom = maxTileY + ring;
                for (int x = left; x <= right; x++)
                {
                    EnqueuePrefetchTile(x, top);
                    EnqueuePrefetchTile(x, bottom);
                }
                for (int y = top + 1; y < bottom; y++)
                {
                    EnqueuePrefetchTile(left, y);
                    EnqueuePrefetchTile(right, y);
                }
            }
        }

        void EnqueuePrefetchTile(int tileX, int tileY)
        {
            if (tileX < 0 || tileY < 0 || tileX >= MapsFile.TileX || tileY >= MapsFile.TileY)
                return;
            int key = tileX + tileY * MapsFile.TileX;
            if (tileCache.ContainsKey(key))
                return;
            tilePrefetchQueue.Enqueue(key);
        }

        void ProcessTilePrefetch()
        {
            if (UseOverview || tilePrefetchQueue.Count == 0)
                return;

            int budget = tilePrefetchBudgetPerFrame;
            while (budget-- > 0 && tilePrefetchQueue.Count > 0)
            {
                int key = tilePrefetchQueue.Dequeue();
                if (tileCache.ContainsKey(key))
                    continue;
                int tileX = key % MapsFile.TileX;
                int tileY = key / MapsFile.TileX;
                GetTileData(tileX, tileY);
            }
        }

        protected virtual TravelMapTileData GetTileData(int tileX, int tileY)
        {
            if (tileX < 0 || tileY < 0 || tileX >= MapsFile.TileX || tileY >= MapsFile.TileY)
                return TravelMapTileData.Empty(tileX, tileY);

            int key = tileX + tileY * MapsFile.TileX;
            TravelMapTileData tile;
            if (tileCache.TryGetValue(key, out tile))
            {
                tile.LastAccess = ++tileAccessCounter;
                return tile;
            }

            tile = LoadTileData(tileX, tileY);
            tile.LastAccess = ++tileAccessCounter;
            tileCache[key] = tile;

            if (tileCache.Count > tileCacheCapacity)
                EvictOldestTile();

            return tile;
        }

        protected virtual DFRegion GetSearchRegion()
        {
            int region = mouseOverRegion >= 0 ? mouseOverRegion : selectedRegion;
            if (searchRegionIndex == region && searchRegion.MapNames != null)
                return searchRegion;

            searchRegionIndex = region;
            List<string> names = new List<string>();
            List<DFRegion.RegionMapTable> table = new List<DFRegion.RegionMapTable>();
            Dictionary<string, int> nameLookup = new Dictionary<string, int>();
            Dictionary<ulong, int> idLookup = new Dictionary<ulong, int>();

            // The ocean bucket has no searchable locations.
            if (region >= 0 && region != MapsFile.OceanRegionIndex)
            {
                List<int> tiles;
                if (WorldMaps.regionTiles != null &&
                    WorldMaps.regionTiles.TryGetValue(region, out tiles) && tiles != null)
                {
                    foreach (int tileIndex in tiles)
                    {
                        if (tileIndex < 0 || tileIndex >= MapsFile.TileX * MapsFile.TileY)
                            continue;

                        DFRegion tileRegion = GetRegionForTile(tileIndex % MapsFile.TileX, tileIndex / MapsFile.TileX);
                        AddSearchLocations(tileRegion, region, names, table, nameLookup, idLookup);
                    }
                }

                if (names.Count == 0)
                {
                    mouseRegion = GetRegionForTile(mouseRegionTileX, mouseRegionTileY);
                    AddSearchLocations(mouseRegion, region, names, table, nameLookup, idLookup);
                }
            }

            searchRegion.Name = region >= 0 && region < WorldData.WorldSetting.RegionNames.Length ? GetRegionName(region) : string.Empty;
            searchRegion.LocationCount = table.Count;
            searchRegion.MapNames = names.ToArray();
            searchRegion.MapTable = table.ToArray();
            searchRegion.MapNameLookup = nameLookup;
            searchRegion.MapIdLookup = idLookup;
            return searchRegion;
        }

        protected virtual void AddSearchLocations(DFRegion source, int region, List<string> names, List<DFRegion.RegionMapTable> table,
            Dictionary<string, int> nameLookup, Dictionary<ulong, int> idLookup)
        {
            if (source.MapNames == null || source.MapTable == null)
                return;

            for (int i = 0; i < source.MapNames.Length && i < source.MapTable.Length; i++)
            {
                DFPosition pos = MapsFile.GetPixelFromPixelID(source.MapTable[i].MapId);
                if (GetPoliticValue(pos.X, pos.Y, true) != region)
                    continue;

                int newIndex = names.Count;
                names.Add(source.MapNames[i]);
                table.Add(source.MapTable[i]);
                if (!nameLookup.ContainsKey(source.MapNames[i]))
                    nameLookup.Add(source.MapNames[i], newIndex);
                if (!idLookup.ContainsKey(source.MapTable[i].MapId))
                    idLookup.Add(source.MapTable[i].MapId, newIndex);
            }
        }

        protected virtual void EvictOldestTile()
        {
            int oldestKey = -1;
            long oldestAccess = long.MaxValue;
            foreach (KeyValuePair<int, TravelMapTileData> pair in tileCache)
            {
                if (pair.Value.LastAccess < oldestAccess)
                {
                    oldestAccess = pair.Value.LastAccess;
                    oldestKey = pair.Key;
                }
            }
            if (oldestKey != -1)
                tileCache.Remove(oldestKey);
        }

        protected virtual TravelMapTileData LoadTileData(int tileX, int tileY)
        {
            TravelMapTileData tile = TravelMapTileData.Empty(tileX, tileY);

            if (tileDecodeTexture == null)
                tileDecodeTexture = new Texture2D(MapsFile.TileDim, MapsFile.TileDim, TextureFormat.ARGB32, false);

            tile.Politic = LoadTileMatrix("politic", tileX, tileY, out tile.HasPolitic);
            tile.Height = LoadTileHeight(tileX, tileY, out tile.HasHeight);
            tile.ClimateLoaded = false;
            return tile;
        }

        // Merged canonical/generated location data is only needed by search, list,
        // travel name fallbacks, and incomplete-index fallbacks. Keep it out of the
        // terrain tile cache and render path.
        protected virtual DFRegion GetRegionForTile(int tileX, int tileY)
        {
            if (tileX < 0 || tileY < 0 || tileX >= MapsFile.TileX || tileY >= MapsFile.TileY)
                return CreateEmptyRegion();

            int key = tileX + tileY * MapsFile.TileX;
            CachedRegionTileData cached;
            if (regionTileCache.TryGetValue(key, out cached))
            {
                cached.LastAccess = ++regionTileAccessCounter;
                return cached.Region;
            }

            CachedRegionTileData entry = new CachedRegionTileData();
            entry.Region = LoadRegionForTile(key);
            entry.LastAccess = ++regionTileAccessCounter;
            regionTileCache[key] = entry;
            if (regionTileCache.Count > regionTileCacheCapacity)
                EvictOldestRegionTile();
            return entry.Region;
        }

        protected virtual DFRegion LoadRegionForTile(int tileIndex)
        {
            try
            {
                WorldMap wMap = WorldMaps.LoadMergedTile(tileIndex);
                return new DFRegion
                {
                    Name = wMap.Name,
                    LocationCount = wMap.LocationCount,
                    MapNames = wMap.MapNames ?? new string[0],
                    MapTable = wMap.MapTable ?? new DFRegion.RegionMapTable[0],
                    MapIdLookup = wMap.MapIdLookup ?? new Dictionary<ulong, int>(),
                    MapNameLookup = wMap.MapNameLookup ?? new Dictionary<string, int>(),
                };
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Travel map: failed to load merged tile " + tileIndex + ": " + ex.Message);
                return CreateEmptyRegion();
            }
        }

        protected virtual void EvictOldestRegionTile()
        {
            int oldestKey = -1;
            long oldestAccess = long.MaxValue;
            foreach (KeyValuePair<int, CachedRegionTileData> pair in regionTileCache)
            {
                if (pair.Value.LastAccess < oldestAccess)
                {
                    oldestAccess = pair.Value.LastAccess;
                    oldestKey = pair.Key;
                }
            }
            if (oldestKey != -1)
                regionTileCache.Remove(oldestKey);
        }

        static DFRegion CreateEmptyRegion()
        {
            return new DFRegion
            {
                Name = string.Empty,
                LocationCount = 0,
                MapNames = new string[0],
                MapTable = new DFRegion.RegionMapTable[0],
                MapIdLookup = new Dictionary<ulong, int>(),
                MapNameLookup = new Dictionary<string, int>(),
            };
        }

        protected virtual int[,] LoadTileMatrix(string matrixType, int tileX, int tileY, out bool loaded)
        {
            loaded = false;
            string path = Path.Combine(WorldMaps.tilesPath, matrixType + "_" + tileX + "_" + tileY + ".png");
            if (!Arena2Overlay.FileExists(path))
                return new int[MapsFile.TileDim, MapsFile.TileDim];

            int[,] matrix;
            if (!ImageConversion.LoadImage(tileDecodeTexture, Arena2Overlay.ReadAllBytes(path)))
                return new int[MapsFile.TileDim, MapsFile.TileDim];

            if (matrixType == "climate")
                ClimateData.ConvertToMatrix(tileDecodeTexture, out matrix);
            else
                PoliticData.ConvertToMatrix(tileDecodeTexture, out matrix);

            loaded = true;
            return matrix;
        }

        protected virtual byte[,] LoadTileHeight(int tileX, int tileY, out bool loaded)
        {
            loaded = false;
            string path = Path.Combine(WorldMaps.tilesPath, "woods_" + tileX + "_" + tileY + ".png");
            if (!Arena2Overlay.FileExists(path))
                return new byte[MapsFile.TileDim, MapsFile.TileDim];

            if (!ImageConversion.LoadImage(tileDecodeTexture, Arena2Overlay.ReadAllBytes(path)))
                return new byte[MapsFile.TileDim, MapsFile.TileDim];

            byte[,] matrix;
            WoodsData.ConvertToMatrix(tileDecodeTexture, out matrix);
            loaded = true;
            return matrix;
        }

        protected virtual void LoadOverview()
        {
            string overviewPath = Path.Combine(WorldMaps.mapPath, "Overviews");
            Color32[] politic;
            Color32[] climate;
            Color32[] height;
            int pw, ph, cw, ch, hw, hh;

            bool ok = TryLoadOverviewPixels(Path.Combine(overviewPath, "overview_politic.png"), out politic, out pw, out ph);
            ok &= TryLoadOverviewPixels(Path.Combine(overviewPath, "overview_climate.png"), out climate, out cw, out ch);
            ok &= TryLoadOverviewPixels(Path.Combine(overviewPath, "overview_height.png"), out height, out hw, out hh);

            ok &= pw == cw && pw == hw && ph == ch && ph == hh;
            ok &= politic != null && politic.Length == pw * ph;
            ok &= climate != null && climate.Length == cw * ch;
            ok &= height != null && height.Length == hw * hh;

            overviewAvailable = ok;
            if (!ok)
            {
                Debug.LogWarning("Travel map overview textures missing or mismatched. Falling back to a limited zoom-out range.");
                overviewPoliticPixels = null;
                overviewClimatePixels = null;
                overviewHeightPixels = null;
                maxMapScale = 2f;
                return;
            }

            overviewWidth = pw;
            overviewHeight = ph;
            overviewPoliticPixels = politic;
            overviewClimatePixels = climate;
            overviewHeightPixels = height;
        }

        protected virtual bool TryLoadOverviewPixels(string path, out Color32[] pixels, out int width, out int height)
        {
            pixels = null;
            width = 0;
            height = 0;
            if (!Arena2Overlay.FileExists(path))
                return false;

            Texture2D texture = new Texture2D(2, 2, TextureFormat.ARGB32, false);
            if (!ImageConversion.LoadImage(texture, Arena2Overlay.ReadAllBytes(path)))
            {
                UnityEngine.Object.Destroy(texture);
                return false;
            }

            width = texture.width;
            height = texture.height;
            pixels = texture.GetPixels32();
            UnityEngine.Object.Destroy(texture);
            return true;
        }

        protected virtual Color32 GetOverviewPixel(Color32[] pixels, int worldX, int worldY)
        {
            int x = Mathf.Clamp((int)((worldX + 0.5f) * overviewWidth / MapsFile.WorldWidth), 0, overviewWidth - 1);
            int y = Mathf.Clamp((int)((worldY + 0.5f) * overviewHeight / MapsFile.WorldHeight), 0, overviewHeight - 1);
            // Texture2D pixel row 0 is the bottom of the image. The overview PNG
            // is stored with world y=0 at the top, so flip the row here.
            int row = overviewHeight - 1 - y;
            return pixels[row * overviewWidth + x];
        }

        // Builds the viewport sampling grid once per dirty frame. The base map and
        // both overlays reuse the same world samples, overview indices, and tile
        // references instead of resolving tiles for every screen pixel.
        protected virtual void PrepareRenderSamples()
        {
            int originX = MapOriginX;
            int originY = MapOriginY;
            float scale = mapScale;
            bool overview = UseOverview;

            if (renderSamplesValid &&
                renderSamplesOriginX == originX &&
                renderSamplesOriginY == originY &&
                renderSamplesScale == scale &&
                renderSamplesOverview == overview)
                return;

            renderSamplesOriginX = originX;
            renderSamplesOriginY = originY;
            renderSamplesScale = scale;
            renderSamplesOverview = overview;

            for (int x = 0; x < travelMapWidth; x++)
            {
                int worldX = originX + (int)(x * scale);
                renderWorldX[x] = worldX;
                renderColumnInWorld[x] = worldX >= 0 && worldX < MapsFile.WorldWidth;
            }
            for (int y = 0; y < mapViewHeight; y++)
            {
                int worldY = originY + (int)(y * scale);
                renderWorldY[y] = worldY;
                renderRowInWorld[y] = worldY >= 0 && worldY < MapsFile.WorldHeight;
            }

            if (overview)
            {
                for (int x = 0; x < travelMapWidth; x++)
                    renderOverviewColumnX[x] = Mathf.Clamp((int)((renderWorldX[x] + 0.5f) * overviewWidth / MapsFile.WorldWidth), 0, overviewWidth - 1);
                for (int y = 0; y < mapViewHeight; y++)
                {
                    int overviewY = Mathf.Clamp((int)((renderWorldY[y] + 0.5f) * overviewHeight / MapsFile.WorldHeight), 0, overviewHeight - 1);
                    renderOverviewRowOffset[y] = (overviewHeight - 1 - overviewY) * overviewWidth;
                }
            }
            else
            {
                int minTileX = int.MaxValue, maxTileX = -1, minTileY = int.MaxValue, maxTileY = -1;
                for (int x = 0; x < travelMapWidth; x++)
                {
                    if (!renderColumnInWorld[x])
                    {
                        renderTileColumnOffset[x] = -1;
                        renderTileLocalX[x] = 0;
                        continue;
                    }

                    int worldX = renderWorldX[x];
                    int tileX = worldX / MapsFile.TileDim;
                    renderTileColumnOffset[x] = tileX;
                    renderTileLocalX[x] = (byte)(worldX - tileX * MapsFile.TileDim);
                    if (tileX < minTileX) minTileX = tileX;
                    if (tileX > maxTileX) maxTileX = tileX;
                }
                for (int y = 0; y < mapViewHeight; y++)
                {
                    if (!renderRowInWorld[y])
                    {
                        renderTileRowOffset[y] = -1;
                        renderTileLocalY[y] = 0;
                        continue;
                    }

                    int worldY = renderWorldY[y];
                    int tileY = worldY / MapsFile.TileDim;
                    renderTileRowOffset[y] = tileY;
                    renderTileLocalY[y] = (byte)(worldY - tileY * MapsFile.TileDim);
                    if (tileY < minTileY) minTileY = tileY;
                    if (tileY > maxTileY) maxTileY = tileY;
                }

                if (maxTileX >= minTileX && maxTileY >= minTileY)
                {
                    int colCount = maxTileX - minTileX + 1;
                    int rowCount = maxTileY - minTileY + 1;
                    for (int rowOffset = 0; rowOffset < rowCount; rowOffset++)
                    {
                        TravelMapTileData[] tileRow = renderTileRows[rowOffset];
                        for (int colOffset = 0; colOffset < colCount; colOffset++)
                        {
                            int tileX = minTileX + colOffset;
                            int tileY = minTileY + rowOffset;
                            TravelMapTileData tile = GetTileData(tileX, tileY);
                            tileRow[colOffset] = tile;
                            if (climateToggle)
                                EnsureTileClimate(tileX, tileY, tile);
                        }
                    }

                    if (minTileX != prefetchViewMinX || maxTileX != prefetchViewMaxX ||
                        minTileY != prefetchViewMinY || maxTileY != prefetchViewMaxY)
                    {
                        prefetchViewMinX = minTileX;
                        prefetchViewMaxX = maxTileX;
                        prefetchViewMinY = minTileY;
                        prefetchViewMaxY = maxTileY;
                        QueueTilePrefetch(minTileX, maxTileX, minTileY, maxTileY);
                    }

                    for (int x = 0; x < travelMapWidth; x++)
                        if (renderColumnInWorld[x])
                            renderTileColumnOffset[x] -= minTileX;
                    for (int y = 0; y < mapViewHeight; y++)
                        if (renderRowInWorld[y])
                            renderTileRowOffset[y] -= minTileY;
                }
            }

            renderSamplesValid = true;
        }

        protected virtual int DecodePoliticColour(Color32 color)
        {
            if (color.g == color.r && color.g == color.b)
                return color.g;
            if (color.g == 255 && color.b == 255)
                return 255 + color.r;
            if (color.r == 255 && color.b == 255)
                return color.g + 509;
            return 0;
        }

        protected virtual int GetPoliticValue(int x, int y, bool convertToRegionIndex = false)
        {
            if (x < 0 || y < 0 || x >= MapsFile.WorldWidth || y >= MapsFile.WorldHeight)
                return -1;

            int value;
            if (UseOverview)
            {
                value = DecodePoliticColour(GetOverviewPixel(overviewPoliticPixels, x, y));
            }
            else
            {
                int tileX = x / MapsFile.TileDim;
                int tileY = y / MapsFile.TileDim;
                TravelMapTileData tile = GetTileData(tileX, tileY);
                value = tile.HasPolitic ? tile.Politic[x % MapsFile.TileDim, y % MapsFile.TileDim] : 0;
            }

            if (value == 0)
                return convertToRegionIndex ? MapsFile.OceanRegionIndex : 0;
            return convertToRegionIndex ? value - 128 : value;
        }

        protected virtual int GetClimateValue(int x, int y)
        {
            if (x < 0 || y < 0 || x >= MapsFile.WorldWidth || y >= MapsFile.WorldHeight)
                return 223;

            if (UseOverview)
                return GetOverviewPixel(overviewClimatePixels, x, y).g;

            int tileX = x / MapsFile.TileDim;
            int tileY = y / MapsFile.TileDim;
            TravelMapTileData tile = GetTileData(tileX, tileY);
            EnsureTileClimate(tileX, tileY, tile);
            return tile.HasClimate ? tile.Climate[x % MapsFile.TileDim, y % MapsFile.TileDim] : 223;
        }

        protected virtual int GetHeightValue(int x, int y)
        {
            if (x < 0 || y < 0 || x >= MapsFile.WorldWidth || y >= MapsFile.WorldHeight)
                return 0;

            if (UseOverview)
                return GetOverviewPixel(overviewHeightPixels, x, y).g;

            int tileX = x / MapsFile.TileDim;
            int tileY = y / MapsFile.TileDim;
            TravelMapTileData tile = GetTileData(tileX, tileY);
            return tile.HasHeight ? tile.Height[x % MapsFile.TileDim, y % MapsFile.TileDim] : 0;
        }

        protected virtual void EnsureGlobalLocationIndex()
        {
            if (globalLocationIndexLoaded)
                return;

            LoadGlobalLocationIndex();
            globalLocationIndexLoaded = true;
        }

        protected virtual void LoadGlobalLocationIndex()
        {
            if (globalLocationIndexLoaded)
                return;

            globalLocationIndex = new Dictionary<ulong, MapSummary>();
            bool canonicalIndexComplete = false;
            string path = Path.Combine(WorldMaps.mapPath, "mapDictOld.json");
            if (Arena2Overlay.FileExists(path))
            {
                try
                {
                    Dictionary<string, MapSummary> raw = JsonConvert.DeserializeObject<Dictionary<string, MapSummary>>(Arena2Overlay.ReadAllText(path));
                    if (raw != null)
                    {
                        foreach (KeyValuePair<string, MapSummary> pair in raw)
                        {
                            ulong id;
                            if (ulong.TryParse(pair.Key, out id))
                                globalLocationIndex[id] = pair.Value;
                        }
                        canonicalIndexComplete = true;
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("Travel map: failed to load global location index: " + ex.Message);
                }
            }

            bool hadCanonicalIndex = globalLocationIndex.Count > 0;

            // Generated filler index is additive and never overrides canonical entries.
            bool generatedIndexComplete;
            Dictionary<ulong, MapSummary> generatedIndex = LocationTileIO.LoadGeneratedIndex(WorldMaps.mapPath, out generatedIndexComplete);
            foreach (KeyValuePair<ulong, MapSummary> pair in generatedIndex)
            {
                if (!globalLocationIndex.ContainsKey(pair.Key))
                    globalLocationIndex[pair.Key] = pair.Value;
            }

            if (!hadCanonicalIndex && WorldMaps.mapDict != null)
            {
                foreach (KeyValuePair<ulong, MapSummary> pair in WorldMaps.mapDict)
                {
                    if (!globalLocationIndex.ContainsKey(pair.Key))
                        globalLocationIndex[pair.Key] = pair.Value;
                }
            }

            if (!generatedIndexComplete)
            {
                // A canonical-only world with no generated tile files does not need a
                // generated index (and should not force merged-tile fallback on hover).
                string generatedDir = Path.Combine(WorldMaps.mapPath, "GeneratedLocations");
                generatedIndexComplete = !Arena2Overlay.DirectoryExists(generatedDir) ||
                    Arena2Overlay.GetFiles(generatedDir, "map*.json").Length == 0;
            }

            globalLocationIndexComplete = canonicalIndexComplete && generatedIndexComplete;
            BuildGlobalLocationDots();
            globalLocationIndexLoaded = true;
        }

        protected virtual void BuildGlobalLocationDots()
        {
            globalLocationDots = new List<TravelMapLocationDot>(globalLocationIndex != null ? globalLocationIndex.Count : 0);
            globalLocationDotsByTile = new Dictionary<int, List<int>>();
            if (globalLocationIndex == null)
                return;

            foreach (MapSummary summary in globalLocationIndex.Values)
            {
                DFPosition pos = MapsFile.GetPixelFromPixelID(summary.ID);
                if (pos.X < 0 || pos.Y < 0 || pos.X >= MapsFile.WorldWidth || pos.Y >= MapsFile.WorldHeight)
                    continue;

                int tileIndex = (pos.X / MapsFile.TileDim) + (pos.Y / MapsFile.TileDim) * MapsFile.TileX;
                List<int> bucket;
                if (!globalLocationDotsByTile.TryGetValue(tileIndex, out bucket))
                {
                    bucket = new List<int>();
                    globalLocationDotsByTile.Add(tileIndex, bucket);
                }

                bucket.Add(globalLocationDots.Count);
                globalLocationDots.Add(new TravelMapLocationDot
                {
                    Summary = summary,
                    X = pos.X,
                    Y = pos.Y,
                });
            }
        }

        protected virtual void EnsureGlobalSearchIndex()
        {
            if (globalSearchNames != null)
                return;

            EnsureGlobalLocationIndex();
            List<string> names = new List<string>();
            HashSet<string> seenNames = new HashSet<string>();
            HashSet<ulong> seenIds = new HashSet<ulong>();
            globalSearchNameLookup.Clear();
            globalSearchLocations.Clear();

            foreach (MapSummary entry in globalLocationIndex.Values)
            {
                if (!seenIds.Add(entry.ID))
                    continue;

                int tileX = entry.TileIndex % MapsFile.TileX;
                int tileY = entry.TileIndex / MapsFile.TileX;
                if (tileX < 0 || tileY < 0 || tileX >= MapsFile.TileX || tileY >= MapsFile.TileY)
                    continue;

                MapSummary summary;
                string searchName;

                if (!string.IsNullOrEmpty(entry.Name))
                {
                    // Fast path: name and region metadata are precomputed in mapDictOld.json.
                    summary = entry;
                    searchName = entry.Name;
                }
                else
                {
                    // Fallback for older indexes without Name metadata.
                    DFRegion tileRegion = GetRegionForTile(tileX, tileY);
                    if (tileRegion.MapNames == null || tileRegion.MapTable == null)
                        continue;

                    int index = entry.MapIndex;
                    if (index < 0 || index >= tileRegion.MapNames.Length || index >= tileRegion.MapTable.Length ||
                        tileRegion.MapTable[index].MapId != entry.ID)
                    {
                        if (tileRegion.MapIdLookup == null || !tileRegion.MapIdLookup.TryGetValue(entry.ID, out index))
                            continue;
                        if (index < 0 || index >= tileRegion.MapNames.Length || index >= tileRegion.MapTable.Length)
                            continue;
                    }

                    DFRegion.RegionMapTable table = tileRegion.MapTable[index];
                    DFPosition pos = MapsFile.GetPixelFromPixelID(table.MapId);
                    if (!HasLocation(pos.X, pos.Y, out summary))
                        continue;

                    searchName = table.MapId != 0 ? TextManager.Instance.GetLocalizedLocationName(table.MapId, tileRegion.MapNames[index]) : null;
                    if (string.IsNullOrEmpty(searchName))
                        searchName = tileRegion.MapNames[index];
                }

                if (string.IsNullOrEmpty(searchName) || !seenNames.Add(searchName))
                    continue;

                globalSearchNameLookup.Add(searchName, globalSearchLocations.Count);
                globalSearchLocations.Add(new GlobalSearchLocation { Name = searchName, Summary = summary });
                names.Add(searchName);
            }

            globalSearchNames = names.ToArray();
            globalSearchDictionaryBuilt = false;
        }

        protected virtual bool IsLocationDiscoveredFast(MapSummary summary)
        {
            return DaggerfallUnity.Settings.WorldMapSystem == 1 ||
                   revealUndiscoveredLocations ||
                   summary.Discovered ||
                   GameManager.Instance.PlayerGPS.HasDiscoveredLocation(summary.ID);
        }

        protected virtual void SetupRegionBuffer()
        {
            regionBuffer = new Color32[travelMapWidth * travelMapHeight];
            regionColourLut = new Color32[11];
            for (int i = 0; i < regionColourLut.Length; i++)
                regionColourLut[i] = GetRegionColour(i - 1);
            regionTexture = new Texture2D(travelMapWidth, travelMapHeight, TextureFormat.ARGB32, false);
            regionTexture.filterMode = FilterMode.Point;
            regionPanel.BackgroundTexture = regionTexture;
        }

        protected virtual void SetupClimateBuffer()
        {
            climateBuffer = new Color32[travelMapWidth * travelMapHeight];
            climateColourLut = new Color32[256];
            for (int i = 0; i < climateColourLut.Length; i++)
                climateColourLut[i] = GetClimateColour(i);
            climateTexture = new Texture2D(travelMapWidth, travelMapHeight, TextureFormat.ARGB32, false);
            climateTexture.filterMode = FilterMode.Point;
            climatePanel.BackgroundTexture = climateTexture;
        }

        protected virtual Color32 GetClimateColour(int value)
        {
            switch (value)
            {
                case 223: return new Color32(0, 0, 0, 0);                        // Ocean
                case 224: return new Color32(255, 255, 255, mapAlphaChannel);    // Desert
                case 225: return new Color32(180, 180, 180, mapAlphaChannel);    // Subhumid
                case 226: return new Color32(230, 195, 230, mapAlphaChannel);    // Mountain
                case 227: return new Color32(0, 152, 25, mapAlphaChannel);       // Rainforest
                case 228: return new Color32(117, 155, 142, mapAlphaChannel);    // Swamp
                case 229: return new Color32(217, 217, 217, mapAlphaChannel);    // Subtropical
                case 230: return new Color32(192, 143, 191, mapAlphaChannel);    // Highland
                case 231: return new Color32(0, 190, 1, mapAlphaChannel);        // Woodlands
                case 232: return new Color32(190, 167, 143, mapAlphaChannel);    // Steppes
                case 233: return new Color32(130, 235, 66, mapAlphaChannel);     // Maquis
                case 234: return new Color32(139, 167, 104, mapAlphaChannel);    // MaquisHR
                case 235: return new Color32(130, 145, 111, mapAlphaChannel);    // MaquisHF
                case 236: return new Color32(169, 144, 118, mapAlphaChannel);    // SteppesHF
                case 237: return new Color32(155, 136, 77, mapAlphaChannel);     // DryMountain
                case 238: return new Color32(26, 56, 40, mapAlphaChannel);       // SwampHR
                case 239: return new Color32(117, 117, 106, mapAlphaChannel);    // MountainHF
                default:  return new Color32(0, 0, 0, 0);
            }
        }

        protected virtual void UpdateClimateAreaTexture()
        {
            if (!climateToggle)
                return;

            int width = travelMapWidth;
            int height = mapViewHeight;
            PrepareRenderSamples();

            if (renderSamplesOverview)
            {
                for (int y = 0; y < height; y++)
                {
                    int destRow = (height - 1 - y) * width;
                    int overviewRow = renderOverviewRowOffset[y];
                    bool rowInWorld = renderRowInWorld[y];
                    for (int x = 0; x < width; x++)
                    {
                        int value = rowInWorld && renderColumnInWorld[x]
                            ? overviewClimatePixels[overviewRow + renderOverviewColumnX[x]].g
                            : 223;
                        if ((uint)value >= (uint)climateColourLut.Length)
                            value = 223;
                        climateBuffer[destRow + x] = climateColourLut[value];
                    }
                }
            }
            else
            {
                for (int y = 0; y < height; y++)
                {
                    int destRow = (height - 1 - y) * width;
                    if (!renderRowInWorld[y])
                    {
                        Color32 oceanColour = climateColourLut[223];
                        for (int x = 0; x < width; x++)
                            climateBuffer[destRow + x] = oceanColour;
                        continue;
                    }

                    TravelMapTileData[] tileRow = renderTileRows[renderTileRowOffset[y]];
                    byte localY = renderTileLocalY[y];
                    for (int x = 0; x < width; x++)
                    {
                        int value = 223;
                        if (renderColumnInWorld[x])
                        {
                            TravelMapTileData tile = tileRow[renderTileColumnOffset[x]];
                            if (tile.HasClimate)
                                value = tile.Climate[renderTileLocalX[x], localY];
                        }
                        if ((uint)value >= (uint)climateColourLut.Length)
                            value = 223;
                        climateBuffer[destRow + x] = climateColourLut[value];
                    }
                }
            }

            climateTexture.SetPixels32(climateBuffer);
            climateTexture.Apply(false);
        }

        protected virtual void UpdateRegionAreaTexture()
        {
            if (!regionToggle)
                return;

            int width = travelMapWidth;
            int height = mapViewHeight;
            int actualPolitic = GetPlayerRegion();
            PrepareRenderSamples();

            if (renderSamplesOverview)
            {
                for (int y = 0; y < height; y++)
                {
                    int destRow = (height - 1 - y) * width;
                    int overviewRow = renderOverviewRowOffset[y];
                    bool rowInWorld = renderRowInWorld[y];
                    for (int x = 0; x < width; x++)
                    {
                        int value = -1;
                        if (rowInWorld && renderColumnInWorld[x])
                        {
                            int rawPolitic = DecodePoliticColour(overviewPoliticPixels[overviewRow + renderOverviewColumnX[x]]);
                            value = rawPolitic == 0 ? MapsFile.OceanRegionIndex : rawPolitic - 128;
                        }

                        if (value == MapsFile.OceanRegionIndex)
                            value = -1;
                        else if (value == actualPolitic)
                            value = -1;
                        else if (value >= 0)
                            value %= 10;
                        else
                            value = -1;

                        regionBuffer[destRow + x] = regionColourLut[value + 1];
                    }
                }
            }
            else
            {
                for (int y = 0; y < height; y++)
                {
                    int destRow = (height - 1 - y) * width;
                    if (!renderRowInWorld[y])
                    {
                        Color32 transparent = regionColourLut[0];
                        for (int x = 0; x < width; x++)
                            regionBuffer[destRow + x] = transparent;
                        continue;
                    }

                    TravelMapTileData[] tileRow = renderTileRows[renderTileRowOffset[y]];
                    byte localY = renderTileLocalY[y];
                    for (int x = 0; x < width; x++)
                    {
                        int value = -1;
                        if (renderColumnInWorld[x])
                        {
                            TravelMapTileData tile = tileRow[renderTileColumnOffset[x]];
                            int rawPolitic = tile.HasPolitic ? tile.Politic[renderTileLocalX[x], localY] : 0;
                            value = rawPolitic == 0 ? MapsFile.OceanRegionIndex : rawPolitic - 128;
                        }

                        if (value == MapsFile.OceanRegionIndex)
                            value = -1;
                        else if (value == actualPolitic)
                            value = -1;
                        else if (value >= 0)
                            value %= 10;
                        else
                            value = -1;

                        regionBuffer[destRow + x] = regionColourLut[value + 1];
                    }
                }
            }

            regionTexture.SetPixels32(regionBuffer);
            regionTexture.Apply(false);
        }

        protected virtual Color32 GetRegionColour(int value)
        {
            switch (value)
            {
                case 0:     // The Alik'r Desert
                    return new Color32(236, 42, 50, (byte)mapAlphaChannel);
                case 1:     // The Dragontail Mountains
                    return new Color32(149, 43, 29, (byte)mapAlphaChannel);
                case 2:     // Dwynnen
                    return new Color32(212, 180, 105, (byte)mapAlphaChannel);
                case 3:     // The Isle of Balfiera
                    return new Color32(158, 0, 0, (byte)mapAlphaChannel);
                case 4:     // Dak'fron
                    return new Color32(36, 116, 84, (byte)mapAlphaChannel);
                case 5:     // The Wrothgarian Mountains
                    return new Color32(250, 201, 11, (byte)mapAlphaChannel);
                case 6:     // Daggerfall
                    return new Color32(0, 126, 13, (byte)mapAlphaChannel);
                case 7:     // Glenpoint
                    return new Color32(152, 152, 152, (byte)mapAlphaChannel);
                case 8:     // Betony
                    return new Color32(31, 55, 132, (byte)mapAlphaChannel);
                case 9:     // Sentinel
                    return new Color32(158, 134, 17, (byte)mapAlphaChannel);
                case MapsFile.OceanRegionIndex:
                default:
                    return new Color32(0, 0, 0, 0);
            }
        }

        DFPosition identifyPosition;
        bool hasIdentifyPosition;
        bool identifyCrosshairDrawn;
        int identifyDrawnScreenX;
        int identifyDrawnScreenY;

        protected virtual void UpdateCrosshair()
        {
            if (FindingLocation)
                UpdateIdentifyTextureForPosition(MapsFile.GetPixelFromPixelID(locationSummary.ID), locationSummary.RegionIndex);
            else
                UpdateIdentifyTextureForPosition(TravelTimeCalculator.GetPlayerTravelPosition());
        }

        protected virtual void UpdateIdentifyTextureForPosition(DFPosition pos, int regionIndex = -1)
        {
            identifyPosition = pos;
            hasIdentifyPosition = true;
            if (regionIndex == -1)
                regionIndex = GetPlayerRegion();
            UpdateIdentifyTextureForPosition(pos.X, pos.Y, regionIndex);
        }

        // Keep the identify crosshair attached to its world position while the map is panned or zoomed.
        protected virtual void RefreshIdentifyCrosshair()
        {
            if (!hasIdentifyPosition)
                return;

            int screenX = Mathf.FloorToInt((identifyPosition.X - MapOriginX) / mapScale);
            int screenY = Mathf.FloorToInt((identifyPosition.Y - MapOriginY) / mapScale);
            bool onScreen = screenX >= 0 && screenX < travelMapWidth && screenY >= 0 && screenY < mapViewHeight;
            if (onScreen && identifyCrosshairDrawn && screenX == identifyDrawnScreenX && screenY == identifyDrawnScreenY)
                return;
            if (!onScreen && !identifyCrosshairDrawn)
                return;

            DrawIdentifyCrosshair(identifyPosition.X, identifyPosition.Y, false);
        }

        // Set location crosshair for identify overlay
        protected virtual void UpdateIdentifyTextureForPosition(int mapPixelX, int mapPixelY, int regionIndex)
        {
            identifyPosition = new DFPosition(mapPixelX, mapPixelY);
            hasIdentifyPosition = true;
            DrawIdentifyCrosshair(mapPixelX, mapPixelY, true);
        }

        protected virtual void DrawIdentifyCrosshair(int mapPixelX, int mapPixelY, bool recenterIfOffscreen)
        {
            int width = travelMapWidth;
            int height = mapViewHeight;

            int screenX = Mathf.FloorToInt((mapPixelX - MapOriginX) / mapScale);
            int screenY = Mathf.FloorToInt((mapPixelY - MapOriginY) / mapScale);

            if (recenterIfOffscreen && (screenX < 0 || screenX >= width || screenY < 0 || screenY >= height))
            {
                mapCenter = new DFPosition(mapPixelX, mapPixelY);
                ClampMapCenter();
                MarkMapDirty();
                RenderMapIfDirty();

                screenX = Mathf.FloorToInt((mapPixelX - MapOriginX) / mapScale);
                screenY = Mathf.FloorToInt((mapPixelY - MapOriginY) / mapScale);
            }

            Array.Clear(identifyPixelBuffer, 0, identifyPixelBuffer.Length);

            if (screenX >= 0 && screenX < width && screenY >= 0 && screenY < height)
            {
                int row = height - 1 - screenY;
                for (int x = 0; x < width; x++)
                    identifyPixelBuffer[row * width + x] = identifyFlashColor;
                for (int y = 0; y < height; y++)
                    identifyPixelBuffer[(height - 1 - y) * width + screenX] = identifyFlashColor;
            }

            identifyTexture.SetPixels32(identifyPixelBuffer);
            identifyTexture.Apply(false);
            identifyOverlayPanel.BackgroundTexture = identifyTexture;
            identifyCrosshairDrawn = screenX >= 0 && screenX < width && screenY >= 0 && screenY < height;
            identifyDrawnScreenX = screenX;
            identifyDrawnScreenY = screenY;
        }

        #endregion

        #region Event Handlers

        // Handle clicks on the main panel
        protected virtual void ClickHandler(BaseScreenComponent sender, Vector2 position)
        {
            // position.y -= regionPanelOffset;

            // Ensure clicks are inside the map content area, not the HUD bar.
            if (!MapInputRect.Contains(position))
                return;

            // if (RegionSelected == false)
            // {
            //     if (MouseOverRegion)
            //         OpenRegionPanel(mouseOverRegion);
            // }
            else if (locationSelected)
            {
                if (FindingLocation)
                    StopIdentify(true);
                else
                    CreatePopUpWindow();
            }
            else if (MouseOverOtherRegion)
            {
                // If clicked while mouse over other region & not a location, switch to that region
                // OpenRegionPanel(mouseOverRegion);
                // CreateDynamicTravelMap();
            }
        }

        protected virtual void ExitButtonClickHandler(BaseScreenComponent sender, Vector2 position)
        {
            DaggerfallUI.Instance.PlayOneShot(SoundClips.ButtonClick);
            CloseTravelWindows();
        }

        protected virtual void AtButtonClickHandler(BaseScreenComponent sender, Vector2 position)
        {
            // Identify region or map location
            findingLocation = false;
            StartIdentify();
            UpdateCrosshair();
        }

        protected virtual void FindlocationButtonClickHandler(BaseScreenComponent sender, Vector2 position)
        {
            DaggerfallUI.Instance.PlayOneShot(SoundClips.ButtonClick);
            DaggerfallInputMessageBox findPopUp = new DaggerfallInputMessageBox(uiManager, this);
            findPopUp.SetTextBoxLabel(TextManager.Instance.GetLocalizedText("findLocationPrompt"));
            findPopUp.TextPanelDistanceY = 5;
            findPopUp.TextBox.WidthOverride = 308;
            findPopUp.TextBox.MaxCharacters = 32;
            findPopUp.OnGotUserInput += HandleLocationFindEvent;
            findPopUp.Show();
        }

        /// <summary>
        /// Button handler for travel confirmation pop up. This is a temporary solution until implementing the final pop-up.
        /// </summary>
        protected virtual void ConfirmTravelPopupButtonClick(DaggerfallMessageBox sender, DaggerfallMessageBox.MessageBoxButtons messageBoxButton)
        {
            DaggerfallUI.Instance.PlayOneShot(SoundClips.ButtonClick);
            sender.CloseWindow();
            if (messageBoxButton == DaggerfallMessageBox.MessageBoxButtons.Yes)
                CreatePopUpWindow();
            else
                StopIdentify();
        }

        /// <summary>
        /// Handles click events for the arrow buttons in the region view
        /// </summary>
        protected virtual void ArrowButtonClickHandler(BaseScreenComponent sender, Vector2 position)
        {
            Vector2 center = new Vector2(travelMapWidth * 0.5f, mapViewHeight * 0.5f);
            if (sender.Name == "upArrowButton")
                ZoomAt(center, 1f / zoomStep);
            else if (sender.Name == "downArrowButton")
                ZoomAt(center, zoomStep);
        }

        /// <summary>
        /// Handles click events for the filter buttons in the region view
        /// </summary>
        protected virtual void FilterButtonClickHandler(BaseScreenComponent sender, Vector2 position)
        {
            if (sender.Name == "dungeonsFilterButton")
            {
                filterDungeons = !filterDungeons;
            }
            else if (sender.Name == "templesFilterButton")
            {
                filterTemples = !filterTemples;
            }
            else if (sender.Name == "homesFilterButton")
            {
                filterHomes = !filterHomes;
            }
            else if (sender.Name == "townsFilterButton")
            {
                filterTowns = !filterTowns;
            }
            else
            {
                return;
            }

            if (filterDungeons)
                dungeonsFilterButton.BackgroundTexture = dungeonFilterButtonDisabled;
            else
                dungeonsFilterButton.BackgroundTexture = dungeonFilterButtonEnabled;
            if (filterTemples)
                templesFilterButton.BackgroundTexture = templesFilterButtonDisabled;
            else
                templesFilterButton.BackgroundTexture = templesFilterButtonEnabled;
            if (filterHomes)
                homesFilterButton.BackgroundTexture = homesFilterButtonDisabled;
            else
                homesFilterButton.BackgroundTexture = homesFilterButtonEnabled;
            if (filterTowns)
                townsFilterButton.BackgroundTexture = townsFilterButtonDisabled;
            else
                townsFilterButton.BackgroundTexture = townsFilterButtonEnabled;

            MarkMapDirty();
            RenderMapIfDirty();
        }

        protected virtual void ToggleButtonClickHandler(BaseScreenComponent sender, Vector2 position)
        {
            if (sender.Name == "regionToggleButton")
            {
                regionToggle = !regionToggle;
                
                if (regionToggle)
                    climateToggle = false;
            }
            else if (sender.Name == "climateToggleButton")
            {
                climateToggle = !climateToggle;

                if (climateToggle)
                    regionToggle = false;
            }
            else
            {
                return;
            }

            climatePanel.Enabled = climateToggle;
            regionPanel.Enabled = regionToggle;
            renderSamplesValid = false;
            MarkMapDirty();
            RenderMapIfDirty();
        }

        #endregion

        #region Private Methods

        // Check if location with MapSummary summary is already discovered
        protected virtual bool checkLocationDiscovered(MapSummary summary)
        {
            // Check location MapTableData.Discovered flag in world replacement data then cached MAPS.BSA data
            DFLocation location;
            bool discovered = false;

            if (WorldDataReplacement.GetDFLocationReplacementData(summary.RegionIndex, summary.MapIndex, out location))
                discovered = location.MapTableData.Discovered;

            if (DaggerfallUnity.Settings.WorldMapSystem == 1)
                return true;

            return GameManager.Instance.PlayerGPS.HasDiscoveredLocation(summary.ID) || summary.Discovered || discovered || revealUndiscoveredLocations == true;
        }

        // Check if place is discovered, so it can be found on map.
        public bool CanFindPlace(string tileName, string name)
        {
            DFLocation location;
            if (WorldMaps.GetLocation(tileName, name, out location))
            {
                DFPosition mapPixel = MapsFile.LongitudeLatitudeToMapPixel(location.MapTableData.Longitude, location.MapTableData.Latitude);
                MapSummary summary;
                if (HasLocation(mapPixel.X, mapPixel.Y, out summary))
                    return checkLocationDiscovered(summary);
            }
            return false;
        }

        protected Vector2 GetCoordinates()
        {
            Vector2 mouse = NativePanel.ScaledMousePosition;
            return new Vector2(
                Mathf.Floor(MapOriginX + mouse.x * mapScale),
                Mathf.Floor(MapOriginY + mouse.y * mapScale));
        }

        // Check if player mouse over valid location while region selected & not finding location
        protected virtual void UpdateMouseOverLocation()
        {
            if (FindingLocation)
                return;

            locationSelected = false;

            if (!MapInputRect.Contains(lastMousePos))
                return;

            Vector2 coordinates = GetCoordinates();
            int x = (int)coordinates.x;
            int y = (int)coordinates.y;

            mouseOverRegion = GetPoliticValue(x, y, true);

            int screenX = Mathf.FloorToInt(lastMousePos.x);
            int screenY = Mathf.FloorToInt(lastMousePos.y);
            int offset = (mapViewHeight - 1 - screenY) * travelMapWidth + screenX;

            MapSummary summary;
            if (!screenLocationIndex.TryGetValue(offset, out summary) &&
                !HasLocation(x, y, out summary))
                return;

            locationSummary = summary;
            // Keep the old fallback-search semantics: a hovered location's tile wins
            // over the cursor's tile without deserializing its merged region here.
            mouseRegionTileX = summary.TileIndex % MapsFile.TileX;
            mouseRegionTileY = summary.TileIndex / MapsFile.TileX;
            if (!HasLocationName(locationSummary))
                return;

            int colorIndex = GetPixelColorIndex(locationSummary.LocationType);
            if (colorIndex == -1)
                return;

            if (!checkLocationDiscovered(locationSummary))
                return;

            locationSelected = true;
        }

        /// <summary>
        /// Gets the tile the mouse cursor is hovering over.
        /// </summary>
        protected virtual void UpdateMouseOverTile()
        {
            if (!MapInputRect.Contains(lastMousePos))
                return;

            Vector2 coordinates = GetCoordinates();
            int x = (int)coordinates.x;
            int y = (int)coordinates.y;
            if (x < 0 || y < 0 || x >= MapsFile.WorldWidth || y >= MapsFile.WorldHeight)
            {
                mouseRegionTileX = -1;
                mouseRegionTileY = -1;
                mouseRegion = CreateEmptyRegion();
                return;
            }

            // Track the hovered tile without loading merged location JSON.
            // Region tiles are loaded lazily only if search needs this fallback.
            mouseRegionTileX = x / MapsFile.TileDim;
            mouseRegionTileY = y / MapsFile.TileDim;
        }

        protected virtual bool HasLocationName(MapSummary summary)
        {
            if (summary.MapIndex < 0)
                return false;
            if (!string.IsNullOrEmpty(summary.Name))
                return true;

            int tileX = summary.TileIndex % MapsFile.TileX;
            int tileY = summary.TileIndex / MapsFile.TileX;
            DFRegion region = GetRegionForTile(tileX, tileY);
            return region.MapNames != null && summary.MapIndex < region.MapNames.Length;
        }

        // Check if mouse over a region
        protected virtual void UpdateMouseOverRegion()
        {
            if (!MapInputRect.Contains(lastMousePos))
                return;

            mouseOverRegion = -1;

            Vector2 pos = GetCoordinates();
            int x = (int)pos.x;
            int y = (int)pos.y;

            int sampleRegion = GetPoliticValue(x, y, true);
            if (sampleRegion >= 0)
                mouseOverRegion = sampleRegion;
        }

        // Updates the text label at top of screen
        protected virtual void UpdateRegionLabel()
        {
            if (FindingLocation)
                return;

            if (locationSelected)
            {
                Vector2 coordinates = GetCoordinates();
                int x = (int)(coordinates.x);
                int y = (int)(coordinates.y);
                int region = GetPoliticValue(x, y, true);
                string regionName = region >= 0 && region < WorldData.WorldSetting.RegionNames.Length ? GetRegionName(region) : string.Empty;
                SetRegionLabelText(string.Format("{0} : {1}", regionName, GetLocationNameInCurrentRegion(locationSummary.MapIndex, true)));
            }
            // else if (MouseOverOtherRegion)
            //     regionLabel.Text = string.Format(TextManager.Instance.GetLocalizedText("switchToRegion"), GetRegionName(mouseOverRegion));
            else
            {
                Vector2 mousePos = GetCoordinates();
                int x = (int)mousePos.x;
                int y = (int)mousePos.y;

                if (DaggerfallUnity.Settings.WorldMapShowCoordinates)
                {
                    SetRegionLabelText(string.Format("{0}, {1}", x, y));
                }
                else
                {
                    int region = GetPoliticValue(x, y, true);
                    SetRegionLabelText(region >= 0 && region < WorldData.WorldSetting.RegionNames.Length ? GetRegionName(region) : string.Empty);
                }
            }
        }

        protected virtual void SetRegionLabelText(string text)
        {
            if (text == lastRegionLabelText)
                return;

            lastRegionLabelText = text;
            regionLabel.Text = text;
        }

        protected virtual string GetProvinceLabelName(int provinceGroup)
        {
            switch ((ProvinceNames)provinceGroup)
            {
                case ProvinceNames.Unused: return "Unknown";
                case ProvinceNames.HighRock: return "High Rock";
                case ProvinceNames.Hammerfell: return "Hammerfell";
                case ProvinceNames.Skyrim: return "Skyrim";
                case ProvinceNames.Morrowind: return "Morrowind";
                case ProvinceNames.Sumurset: return "Summerset";
                case ProvinceNames.Valenwood: return "Valenwood";
                case ProvinceNames.Elsweyr: return "Elsweyr";
                case ProvinceNames.BlackMarsh: return "Black Marsh";
                case ProvinceNames.Cyrodiil: return "Cyrodiil";
                default: return string.Empty;
            }
        }

        protected bool IsMapLabelGroup(int group, bool provinceMode)
        {
            if (group < 0)
                return false;

            if (provinceMode)
                return GetProvinceLabelName(group).Length > 0;

            return group != MapsFile.OceanRegionIndex &&
                   WorldData.WorldSetting != null &&
                   WorldData.WorldSetting.RegionNames != null &&
                   group < WorldData.WorldSetting.RegionNames.Length;
        }

        protected virtual void EnsureMapLabelResources()
        {
            int pixelCount = travelMapWidth * mapViewHeight;
            if (mapLabelVisited == null)
                mapLabelVisited = new int[pixelCount];
            if (mapLabelQueue == null)
                mapLabelQueue = new int[pixelCount];
            if (mapLabelPlacedRects == null)
                mapLabelPlacedRects = new Rect[mapLabelPoolSize];
            if (mapLabelBestComponent == null)
            {
                int regionCount = WorldData.WorldSetting != null && WorldData.WorldSetting.RegionNames != null
                    ? WorldData.WorldSetting.RegionNames.Length
                    : 0;
                mapLabelBestComponent = new int[Mathf.Max(regionCount, MapsFile.OceanRegionIndex + 1)];
            }
        }

        // Centered region/province names are shown when all structure filters are
        // off. Each group is labelled in its largest visible land component; labels
        // are shifted inside their component to avoid collisions, and names that
        // cannot fit anywhere on the map without overlapping are skipped.
        protected virtual void UpdateMapLabels()
        {
            if (mapLabelsPanel == null || mapLabelPool == null)
                return;

            bool showLabels = ShowMapRegionLabels;
            mapLabelsPanel.Enabled = showLabels;
            if (!showLabels)
                return;

            EnsureMapLabelResources();

            int width = travelMapWidth;
            int height = mapViewHeight;
            bool provinceMode = UseProvinceBorders;

            Array.Clear(mapLabelVisited, 0, mapLabelVisited.Length);
            mapLabelComponents.Clear();

            // Find 4-connected land components of each visible label group.
            for (int y = 0; y < height; y++)
            {
                int row = y * width;
                for (int x = 0; x < width; x++)
                {
                    int start = row + x;
                    if (!borderLandBuffer[start] || mapLabelVisited[start] != 0)
                        continue;

                    int group = borderGroupBuffer[start];
                    if (!IsMapLabelGroup(group, provinceMode))
                        continue;

                    int componentId = mapLabelComponents.Count;
                    int head = 0;
                    int tail = 0;
                    mapLabelQueue[tail++] = start;
                    mapLabelVisited[start] = componentId + 1;

                    int area = 0;
                    int sumX = 0;
                    int sumY = 0;
                    int minX = width;
                    int maxX = -1;
                    int minY = height;
                    int maxY = -1;

                    while (head < tail)
                    {
                        int index = mapLabelQueue[head++];
                        int cy = index / width;
                        int cx = index - cy * width;

                        area++;
                        sumX += cx;
                        sumY += cy;
                        if (cx < minX) minX = cx;
                        if (cx > maxX) maxX = cx;
                        if (cy < minY) minY = cy;
                        if (cy > maxY) maxY = cy;

                        if (cx > 0)
                        {
                            int n = index - 1;
                            if (mapLabelVisited[n] == 0 && borderLandBuffer[n] && borderGroupBuffer[n] == group)
                            {
                                mapLabelVisited[n] = componentId + 1;
                                mapLabelQueue[tail++] = n;
                            }
                        }
                        if (cx + 1 < width)
                        {
                            int n = index + 1;
                            if (mapLabelVisited[n] == 0 && borderLandBuffer[n] && borderGroupBuffer[n] == group)
                            {
                                mapLabelVisited[n] = componentId + 1;
                                mapLabelQueue[tail++] = n;
                            }
                        }
                        if (cy > 0)
                        {
                            int n = index - width;
                            if (mapLabelVisited[n] == 0 && borderLandBuffer[n] && borderGroupBuffer[n] == group)
                            {
                                mapLabelVisited[n] = componentId + 1;
                                mapLabelQueue[tail++] = n;
                            }
                        }
                        if (cy + 1 < height)
                        {
                            int n = index + width;
                            if (mapLabelVisited[n] == 0 && borderLandBuffer[n] && borderGroupBuffer[n] == group)
                            {
                                mapLabelVisited[n] = componentId + 1;
                                mapLabelQueue[tail++] = n;
                            }
                        }
                    }

                    mapLabelComponents.Add(new MapLabelComponent
                    {
                        Group = group,
                        Area = area,
                        SumX = sumX,
                        SumY = sumY,
                        MinX = minX,
                        MaxX = maxX,
                        MinY = minY,
                        MaxY = maxY,
                    });
                }
            }

            // Pick the largest visible component for each group.
            for (int i = 0; i < mapLabelBestComponent.Length; i++)
                mapLabelBestComponent[i] = -1;
            for (int i = 0; i < mapLabelComponents.Count; i++)
            {
                MapLabelComponent comp = mapLabelComponents[i];
                if (comp.Group < 0 || comp.Group >= mapLabelBestComponent.Length)
                    continue;

                int best = mapLabelBestComponent[comp.Group];
                if (best < 0 || comp.Area > mapLabelComponents[best].Area)
                    mapLabelBestComponent[comp.Group] = i;
            }

            // Place larger regions/provinces first.
            mapLabelCandidates.Clear();
            for (int i = 0; i < mapLabelBestComponent.Length; i++)
            {
                int component = mapLabelBestComponent[i];
                if (component < 0)
                    continue;

                int area = mapLabelComponents[component].Area;
                int pos = mapLabelCandidates.Count;
                while (pos > 0 && mapLabelComponents[mapLabelCandidates[pos - 1]].Area < area)
                    pos--;
                mapLabelCandidates.Insert(pos, component);
            }

            int used = 0;
            float textScale = provinceMode ? mapLabelProvinceScale : mapLabelRegionScale;
            int mapLeft = 2;
            int mapRight = width - 2;
            int mapTop = 10;
            int mapBottom = height - 28;
            for (int i = 0; i < mapLabelCandidates.Count && used < mapLabelPoolSize; i++)
            {
                int componentId = mapLabelCandidates[i];
                MapLabelComponent comp = mapLabelComponents[componentId];
                string name = provinceMode ? GetProvinceLabelName(comp.Group) : GetRegionName(comp.Group);
                if (string.IsNullOrEmpty(name))
                    continue;

                TextLabel label = mapLabelPool[used];
                label.TextScale = textScale;
                label.Text = name;
                int labelWidth = label.TextWidth;
                int labelHeight = label.TextHeight;
                if (labelWidth <= 0 || labelHeight <= 0)
                    continue;
                if (labelWidth > mapRight - mapLeft || labelHeight > mapBottom - mapTop)
                    continue;

                // Anchor at the centroid, or the nearest pixel of this component if
                // the centroid falls outside a concave or clipped shape.
                float centroidX = comp.SumX / (float)comp.Area + 0.5f;
                float centroidY = comp.SumY / (float)comp.Area + 0.5f;
                float targetX = centroidX;
                float targetY = centroidY;
                int anchorX = Mathf.Clamp(Mathf.FloorToInt(centroidX), comp.MinX, comp.MaxX);
                int anchorY = Mathf.Clamp(Mathf.FloorToInt(centroidY), comp.MinY, comp.MaxY);
                if (mapLabelVisited[anchorY * width + anchorX] != componentId + 1)
                {
                    float bestDistance = float.MaxValue;
                    for (int y = comp.MinY; y <= comp.MaxY; y++)
                    {
                        int row = y * width;
                        for (int x = comp.MinX; x <= comp.MaxX; x++)
                        {
                            if (mapLabelVisited[row + x] != componentId + 1)
                                continue;

                            float dx = x + 0.5f - centroidX;
                            float dy = y + 0.5f - centroidY;
                            float distance = dx * dx + dy * dy;
                            if (distance < bestDistance)
                            {
                                bestDistance = distance;
                                targetX = x + 0.5f;
                                targetY = y + 0.5f;
                            }
                        }
                    }
                }

                float halfW = labelWidth * 0.5f;
                float halfH = labelHeight * 0.5f;

                // Prefer positions inside the component bounding box; if the label is
                // larger than the component, fall back to its centre.
                bool fitsX = labelWidth <= comp.MaxX - comp.MinX + 1;
                bool fitsY = labelHeight <= comp.MaxY - comp.MinY + 1;
                float centerX = fitsX ? Mathf.Clamp(targetX, comp.MinX + halfW, comp.MaxX + 1 - halfW) : targetX;
                float centerY = fitsY ? Mathf.Clamp(targetY, comp.MinY + halfH, comp.MaxY + 1 - halfH) : targetY;
                float leftX = fitsX ? comp.MinX + halfW : centerX;
                float rightX = fitsX ? comp.MaxX + 1 - halfW : centerX;
                float topY = fitsY ? comp.MinY + halfH : centerY;
                float bottomY = fitsY ? comp.MaxY + 1 - halfH : centerY;

                int placedX = -1;
                int placedY = -1;
                // Try centre, then top/bottom and left/right edges to separate crowded
                // names (important for High Rock/Hammerfell at world zoom).
                for (int yi = 0; yi < 3 && placedX < 0; yi++)
                {
                    float cy = yi == 0 ? centerY : (yi == 1 ? topY : bottomY);
                    for (int xi = 0; xi < 3; xi++)
                    {
                        float cx = xi == 0 ? centerX : (xi == 1 ? leftX : rightX);
                        int candidateX = Mathf.Clamp(Mathf.RoundToInt(cx - halfW), mapLeft, mapRight - labelWidth);
                        int candidateY = Mathf.Clamp(Mathf.RoundToInt(cy - halfH), mapTop, mapBottom - labelHeight);
                        Rect padded = new Rect(candidateX - 2, candidateY - 2, labelWidth + 4, labelHeight + 4);
                        bool collides = false;
                        for (int j = 0; j < used; j++)
                        {
                            if (mapLabelPlacedRects[j].Overlaps(padded))
                            {
                                collides = true;
                                break;
                            }
                        }
                        if (collides)
                            continue;

                        placedX = candidateX;
                        placedY = candidateY;
                        mapLabelPlacedRects[used] = padded;
                        break;
                    }
                }
                if (placedX < 0)
                    continue;

                label.Position = new Vector2(placedX, placedY);
                label.Enabled = true;
                used++;
            }

            for (int i = used; i < mapLabelPoolSize; i++)
            {
                if (mapLabelPool[i].Enabled)
                    mapLabelPool[i].Enabled = false;
            }
        }

        // Closes windows based on context
        public void CloseTravelWindows(bool forceClose = false)
        {
            if (forceClose)
                CloseWindow();
            else
                return;
        }

        // Updates search button toggle state based on current flags
        protected virtual void UpdateSearchButtons()
        {
            // Dungeons
            if (!filterDungeons)
                dungeonsFilterButton.BackgroundTexture = dungeonFilterButtonEnabled;
            else
                dungeonsFilterButton.BackgroundTexture = dungeonFilterButtonDisabled;

            // Temples
            if (!filterTemples)
                templesFilterButton.BackgroundTexture = templesFilterButtonEnabled;
            else
                templesFilterButton.BackgroundTexture = templesFilterButtonDisabled;

            // Homes
            if (!filterHomes)
                homesFilterButton.BackgroundTexture = homesFilterButtonEnabled;
            else
                homesFilterButton.BackgroundTexture = homesFilterButtonDisabled;

            // Towns
            if (!filterTowns)
                townsFilterButton.BackgroundTexture = townsFilterButtonEnabled;
            else
                townsFilterButton.BackgroundTexture = townsFilterButtonDisabled;
        }

        public TravelMapSaveData GetTravelMapSaveData()
        {
            TravelMapSaveData data = new TravelMapSaveData();
            data.filterDungeons = filterDungeons;
            data.filterHomes = filterHomes;
            data.filterTemples = filterTemples;
            data.filterTowns = filterTowns;

            if (popUp != null)
            {
                data.sleepInn = popUp.SleepModeInn;
                data.speedCautious = popUp.SpeedCautious;
                data.travelShip = popUp.TravelShip;
            }

            return data;
        }

        public void SetTravelMapFromSaveData(TravelMapSaveData data)
        {
            // If doesn't have save data, use defaults
            if (data == null)
                data = new TravelMapSaveData();

            filterDungeons = data.filterDungeons;
            filterHomes = data.filterHomes;
            filterTemples = data.filterTemples;
            filterTowns = data.filterTowns;

            if (popUp == null)
            {
                popUp = (DaggerfallTravelPopUp)UIWindowFactory.GetInstanceWithArgs(UIWindowType.TravelPopUp, new object[] { uiManager, this, this });
            }

            popUp.SleepModeInn = data.sleepInn;
            popUp.SpeedCautious = data.speedCautious;
            popUp.TravelShip = data.travelShip;

            UpdateSearchButtons();
            MarkMapDirty();
        }
        #endregion

        #region Helper Methods

        // Get index to locationPixelColor array or -1 if invalid or filtered
        protected virtual int GetPixelColorIndex(DFRegion.LocationTypes locationType)
        {
            int index = -1;
            switch (locationType)
            {
                case DFRegion.LocationTypes.DungeonLabyrinth:
                    index = 0;
                    break;
                case DFRegion.LocationTypes.DungeonKeep:
                    index = 1;
                    break;
                case DFRegion.LocationTypes.DungeonRuin:
                    index = 2;
                    break;
                case DFRegion.LocationTypes.DungeonMinor:
                    index = 3;
                    break;
                case DFRegion.LocationTypes.Coven:
                    index = 4;
                    break;
                case DFRegion.LocationTypes.HomeFarms:
                    index = 5;
                    break;
                case DFRegion.LocationTypes.HomeWealthy:
                    index = 6;
                    break;
                case DFRegion.LocationTypes.HomePoor:
                    index = 7;
                    break;
                case DFRegion.LocationTypes.HomeYourShips:
                    break;
                case DFRegion.LocationTypes.ReligionTemple:
                    index = 8;
                    break;
                case DFRegion.LocationTypes.ReligionCult:
                    index = 9;
                    break;
                case DFRegion.LocationTypes.Tavern:
                    index = 10;
                    break;
                case DFRegion.LocationTypes.TownCity:
                    index = 11;
                    break;
                case DFRegion.LocationTypes.TownHamlet:
                    index = 12;
                    break;
                case DFRegion.LocationTypes.TownVillage:
                    index = 13;
                    break;
                default:
                    break;
            }
            if (index < 0)
                return index;
            else if (index < 5 && filterDungeons)
                index = -1;
            else if (index > 4 && index < 8 && filterHomes)
                index = -1;
            else if (index > 7 && index < 10 && filterTemples)
                index = -1;
            else if (index > 9 && index < 14 && filterTowns)
                index = -1;
            return index;
        }

        // Handles events from Find Location pop-up.
        protected virtual void HandleLocationFindEvent(DaggerfallInputMessageBox inputMessageBox, string locationName)
        {
            List<DistanceMatch> matching;
            if (FindLocation(locationName, out matching))
            {
                if (matching.Count == 1)
                { //place flashing crosshair over location
                    locationSelected = true;
                    findingLocation = true;
                    StartIdentify();
                    UpdateCrosshair();
                }
                else
                {
                    ShowLocationPicker(matching.ConvertAll(match => match.text).ToArray(), false);
                }
            }
            else
            {
                TextFile.Token[] textTokens = DaggerfallUnity.Instance.TextProvider.GetRSCTokens(13);
                DaggerfallMessageBox messageBox = new DaggerfallMessageBox(uiManager, this);
                messageBox.SetTextTokens(textTokens);
                messageBox.ClickAnywhereToClose = true;
                uiManager.PushWindow(messageBox);
                return;
            }
        }

        // Get localized names of all locations in current region with fallback to canonical name
        // Builds a new name lookup dictionary for this region on every call used to complete search
        protected string[] GetCurrentRegionLocalizedMapNames()
        {
            localizedMapNameLookup.Clear();
            DFRegion region = GetSearchRegion();
            List<string> localizedNames = new List<string>(region.MapNames.Length);
            HashSet<string> seen = new HashSet<string>();
            for (int l = 0; l < region.MapNames.Length; l++)
            {
                // Handle duplicate names in same way as Region.MapNameLookup
                string name = TextManager.Instance.GetLocalizedLocationName(region.MapTable[l].MapId, region.MapNames[l]);
                if (seen.Add(name))
                {
                    localizedNames.Add(name);
                    localizedMapNameLookup.Add(name, l);
                }
            }
            return localizedNames.ToArray();
        }

        // Find location by name across the whole world map
        protected virtual bool FindLocation(string name, out List<DistanceMatch> matching)
        {
            matching = new List<DistanceMatch>();
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            EnsureGlobalSearchIndex();
            if (globalSearchNames == null || globalSearchNames.Length == 0)
                return false;

            if (distanceRegionName != "__global__" || distance == null)
            {
                distanceRegionName = "__global__";
                distance = DaggerfallDistance.GetDistance();
                globalSearchDictionaryBuilt = false;
            }
            if (!globalSearchDictionaryBuilt)
            {
                distance.SetDictionary(globalSearchNames);
                globalSearchDictionaryBuilt = true;
            }

            DistanceMatch[] bestMatches = distance.FindBestMatches(name, maxMatchingResults);

            // Check if selected locations actually exist/are visible
            MatchesCutOff cutoff = null;
            lastPickerSummaries.Clear();

            foreach (DistanceMatch match in bestMatches)
            {
                int index;
                if (!globalSearchNameLookup.TryGetValue(match.text, out index) ||
                    index < 0 || index >= globalSearchLocations.Count)
                    continue;

                MapSummary findLocationSummary = globalSearchLocations[index].Summary;

                // only make location searchable if it is already discovered
                if (!checkLocationDiscovered(findLocationSummary))
                    continue;

                if (cutoff == null)
                {
                    cutoff = new MatchesCutOff(match.relevance);

                    // Set locationSummary to first result's MapSummary in case we skip the location list picker step
                    locationSummary = findLocationSummary;
                }
                else
                {
                    if (!cutoff.Keep(match.relevance))
                        break;
                }
                matching.Add(match);
                if (!lastPickerSummaries.ContainsKey(match.text))
                    lastPickerSummaries.Add(match.text, findLocationSummary);
            }

            return matching.Count > 0;
        }

        private class MatchesCutOff
        {
            private readonly float threshold;

            public MatchesCutOff(float bestRelevance)
            {
                // If perfect match exists, return all perfect matches only
                // Normally there should be only one perfect match, but if string canonization generates collisions that's no longer guaranteed
                threshold = bestRelevance == 1f ? 1f : bestRelevance * 0.5f;
            }

            public bool Keep(float relevance)
            {
                return relevance >= threshold;
            }
        }

        // Creates a ListPickerWindow with a list of locations from current region
        // Locations displayed will be filtered out depending on the dungeon / town / temple / home button settings
        private void ShowLocationPicker(string[] locations, bool applyFilters)
        {
            DaggerfallListPickerWindow locationPicker = new DaggerfallListPickerWindow(uiManager, this);
            locationPicker.OnItemPicked += HandleLocationPickEvent;
            locationPicker.ListBox.MaxCharacters = 29;

            for (int i = 0; i < locations.Length; i++)
            {
                if (applyFilters)
                {
                    // Must have called GetCurrentRegionLocalizedMapNames() prior to this point
                    int index = localizedMapNameLookup[locations[i]];
                    if (GetPixelColorIndex(GetSearchRegion().MapTable[index].LocationType) == -1)
                        continue;
                }
                locationPicker.ListBox.AddItem(locations[i]);
            }

            uiManager.PushWindow(locationPicker);
        }

        public void HandleLocationPickEvent(int index, string locationName)
        {
            MapSummary pickedSummary;
            bool hasPickedSummary = lastPickerSummaries.TryGetValue(locationName, out pickedSummary);
            CloseWindow();
            if (hasPickedSummary)
            {
                locationSummary = pickedSummary;
                locationSelected = true;
                findingLocation = true;
                StartIdentify();
                UpdateCrosshair();
                return;
            }
            HandleLocationFindEvent(null, locationName);
        }

        // Gets current player region or -1 if player not in any region (e.g. in ocean)
        protected int GetPlayerRegion()
        {
            DFPosition position = TravelTimeCalculator.GetPlayerTravelPosition();
            int region = GetPoliticValue(position.X, position.Y, true);
            if (region < 0 || region == MapsFile.OceanRegionIndex || region >= WorldData.WorldSetting.RegionNames.Length)
                return -1;

            return region;
        }

        // Builds a region -> province group lookup. Group 0 is the fallback for
        // regions without province metadata (the current placeholder regions).
        // Populated province arrays fill in automatically as world metadata grows.
        protected virtual void EnsureProvinceGroupLookup()
        {
            if (provinceGroupByRegion != null)
                return;

            int regionCount = WorldData.WorldSetting != null && WorldData.WorldSetting.RegionNames != null
                ? WorldData.WorldSetting.RegionNames.Length
                : 0;
            provinceGroupByRegion = new int[Mathf.Max(regionCount, MapsFile.OceanRegionIndex + 1)];

            int[][] provinces = WorldData.WorldSetting != null ? WorldData.WorldSetting.regionInProvince : null;
            if (provinces == null)
                return;

            // Province index 0 is the unused slot; every populated province is a
            // distinct group index and all unassigned regions share group 0.
            for (int province = 1; province < provinces.Length; province++)
            {
                int[] regions = provinces[province];
                if (regions == null)
                    continue;

                for (int i = 0; i < regions.Length; i++)
                {
                    int region = regions[i];
                    if (region >= 0 && region < provinceGroupByRegion.Length)
                        provinceGroupByRegion[region] = province;
                }
            }
        }

        protected int GetProvinceGroup(int region)
        {
            if (region < 0)
                return -1;

            EnsureProvinceGroupLookup();
            return region < provinceGroupByRegion.Length ? provinceGroupByRegion[region] : 0;
        }

        static int BorderGroupKey(int group, int playerGroup)
        {
            if (group == playerGroup)
                return int.MinValue;              // never paint inside the player's region/province
            if (group == MapsFile.OceanRegionIndex)
                return int.MaxValue;              // unclaimed land always owns region-mode borders
            return group;
        }

        Color32 GetBorderColour(int group, int neighborGroup, bool provinceMode)
        {
            if (provinceMode || GetProvinceGroup(group) != GetProvinceGroup(neighborGroup))
                return provinceBorderColour;

            return elevationColours[0];
        }

        // Gets name of region
        protected string GetRegionName(int region)
        {
            // // Debug.Log("region: " + region);
            return TextManager.Instance.GetLocalizedRegionName(region);
        }

        protected string GetRegionNameForMapReplacement(int region)
        {
            return WorldMaps.WorldMap[region].Name; // Using non-localized name for map replacement path
        }

        // Gets name of location in currently open region - tries world data replacement then falls back to MAPS.BSA
        protected virtual string GetLocationNameInCurrentRegion(int locationIndex, bool cacheName = false)
        {
            // Must have a region open
            // if (currentDFRegionIndex == -1)
            //     return string.Empty;

            // Cache the last location when requested and only update it when the
            // location or its tile changes.
            if (cacheName && lastQueryLocationIndex == locationIndex &&
                lastQueryLocationTile == locationSummary.TileIndex)
                return lastQueryLocationName;

            // Localized name has first priority if one exists
            string localizedName = TextManager.Instance.GetLocalizedLocationName(locationSummary.ID, string.Empty);
            if (!string.IsNullOrEmpty(localizedName))
            {
                lastQueryLocationName = localizedName;
                lastQueryLocationIndex = locationIndex;
                lastQueryLocationTile = locationSummary.TileIndex;
                return localizedName;
            }

            // Get location name from world data replacement if available or fall back to MAPS.BSA cached names
            DFLocation location;
            if (WorldDataReplacement.GetDFLocationReplacementData(locationSummary.RegionIndex, locationIndex, out location))
            {
                lastQueryLocationName = location.Name;
                lastQueryLocationIndex = locationIndex;
                lastQueryLocationTile = locationSummary.TileIndex;
                return location.Name;
            }
            else
            {
                // The global index already carries the canonical/generated name.
                if (!string.IsNullOrEmpty(locationSummary.Name))
                {
                    lastQueryLocationName = locationSummary.Name;
                    lastQueryLocationIndex = locationIndex;
                    lastQueryLocationTile = locationSummary.TileIndex;
                    return lastQueryLocationName;
                }

                int tileX = locationSummary.TileIndex % MapsFile.TileX;
                int tileY = locationSummary.TileIndex / MapsFile.TileX;
                DFRegion region = GetRegionForTile(tileX, tileY);
                if (region.MapNames != null && locationSummary.MapIndex >= 0 && locationSummary.MapIndex < region.MapNames.Length)
                {
                    lastQueryLocationName = region.MapNames[locationSummary.MapIndex];
                    lastQueryLocationIndex = locationIndex;
                    lastQueryLocationTile = locationSummary.TileIndex;
                    return lastQueryLocationName;
                }
                return string.Empty;
            }
        }

        protected virtual void CreateConfirmationPopUp()
        {
            const int doYouWishToTravelToTextId = 31;

            if (!locationSelected)
                return;

            // Get text tokens
            TextFile.Token[] textTokens = DaggerfallUnity.Instance.TextProvider.GetRSCTokens(doYouWishToTravelToTextId);

            // Hack to set location name in text token for now
            textTokens[2].text = textTokens[2].text.Replace(
                "%tcn",
                TextManager.Instance.GetLocalizedLocationName(locationSummary.ID, GetLocationNameInCurrentRegion(locationSummary.MapIndex)));

            DaggerfallMessageBox messageBox = new DaggerfallMessageBox(uiManager, this);
            messageBox.SetTextTokens(textTokens);
            messageBox.AddButton(DaggerfallMessageBox.MessageBoxButtons.Yes);
            messageBox.AddButton(DaggerfallMessageBox.MessageBoxButtons.No);
            messageBox.OnButtonClick += ConfirmTravelPopupButtonClick;
            uiManager.PushWindow(messageBox);
        }

        protected virtual void CreatePopUpWindow()
        {
            DFPosition pos = MapsFile.GetPixelFromPixelID(locationSummary.ID);
            if (teleportationTravel)
            {
                DaggerfallTeleportPopUp telePopup = (DaggerfallTeleportPopUp)UIWindowFactory.GetInstanceWithArgs(UIWindowType.TeleportPopUp, new object[] { uiManager, uiManager.TopWindow, this });
                telePopup.DestinationPos = pos;
                telePopup.DestinationName = GetLocationNameInCurrentRegion(locationSummary.MapIndex);
                uiManager.PushWindow(telePopup);
            }
            else
            {
                if (popUp == null)
                {
                    popUp = (DaggerfallTravelPopUp)UIWindowFactory.GetInstanceWithArgs(UIWindowType.TravelPopUp, new object[] { uiManager, uiManager.TopWindow, this });
                }
                popUp.EndPos = pos;
                uiManager.PushWindow(popUp);
            }
        }

        protected virtual void JustifyMapCenter()
        {
            ClampMapCenter();
        }

        protected virtual void SetupTravelMap()
        {
            selectedRegion = GetPlayerRegion();
            mouseRegionTileX = mapCenter.X / MapsFile.TileDim;
            mouseRegionTileY = mapCenter.Y / MapsFile.TileDim;
            RenderMapIfDirty();
            NativePanel.BackgroundTexture = overworldTexture;
            NativePanel.BackgroundTextureLayout = BackgroundLayout.StretchToFill;
        }

        static readonly Color32[] elevationColours = CreateElevationColours();
        static readonly Color32 provinceBorderColour = new Color32(220, 45, 45, 255);

        static Color32[] CreateElevationColours()
        {
            Color32[] colours = new Color32[258];
            colours[0] = new Color32(243, 239, 44, 255);   // border (-2)
            colours[1] = new Color32(40, 71, 166, 255);    // ocean (-1)
            for (int i = 0; i < 256; i++)
                colours[i + 2] = new Color32((byte)(i / 2), (byte)(128 + (i / 2)), (byte)(i / 4), 255);
            return colours;
        }

        protected virtual void RenderBaseMap()
        {
            int width = travelMapWidth;
            int height = mapViewHeight;
            bool useBorders = DaggerfallUnity.Settings.WorldMapShowBorders;
            bool showLabels = ShowMapRegionLabels;
            bool needBorderData = useBorders || showLabels;
            bool useProvinceBorders = UseProvinceBorders;
            int playerRegion = useBorders ? GetPlayerRegion() : -1;
            int playerBorderGroup = playerRegion < 0 ? -1 : (useProvinceBorders ? GetProvinceGroup(playerRegion) : playerRegion);
            PrepareRenderSamples();

            // First pass: terrain and a screen-space region/province group map.
            if (renderSamplesOverview)
            {
                for (int y = 0; y < height; y++)
                {
                    int destRow = (height - 1 - y) * width;
                    int indexRow = y * width;
                    int overviewRow = renderOverviewRowOffset[y];
                    bool rowInWorld = renderRowInWorld[y];

                    for (int x = 0; x < width; x++)
                    {
                        int index = indexRow + x;
                        int terrain;
                        if (!rowInWorld || !renderColumnInWorld[x])
                        {
                            terrain = -1;
                            if (needBorderData)
                            {
                                borderLandBuffer[index] = false;
                                borderGroupBuffer[index] = -1;
                            }
                        }
                        else
                        {
                            int sample = overviewRow + renderOverviewColumnX[x];
                            int value = overviewHeightPixels[sample].g;
                            terrain = value < 3 ? -1 : value;
                            if (needBorderData)
                            {
                                borderLandBuffer[index] = value > 3;
                                int rawPolitic = DecodePoliticColour(overviewPoliticPixels[sample]);
                                int group = rawPolitic == 0 ? MapsFile.OceanRegionIndex : rawPolitic - 128;
                                borderGroupBuffer[index] = useProvinceBorders ? GetProvinceGroup(group) : group;
                            }
                        }

                        dynamicTravelMap[destRow + x] = elevationColours[terrain + 2];
                    }
                }
            }
            else
            {
                for (int y = 0; y < height; y++)
                {
                    int destRow = (height - 1 - y) * width;
                    int indexRow = y * width;
                    if (!renderRowInWorld[y])
                    {
                        for (int x = 0; x < width; x++)
                        {
                            if (needBorderData)
                            {
                                int index = indexRow + x;
                                borderLandBuffer[index] = false;
                                borderGroupBuffer[index] = -1;
                            }
                            dynamicTravelMap[destRow + x] = elevationColours[1];
                        }
                        continue;
                    }

                    TravelMapTileData[] tileRow = renderTileRows[renderTileRowOffset[y]];
                    byte localY = renderTileLocalY[y];
                    for (int x = 0; x < width; x++)
                    {
                        int index = indexRow + x;
                        int terrain;
                        if (!renderColumnInWorld[x])
                        {
                            terrain = -1;
                            if (needBorderData)
                            {
                                borderLandBuffer[index] = false;
                                borderGroupBuffer[index] = -1;
                            }
                        }
                        else
                        {
                            TravelMapTileData tile = tileRow[renderTileColumnOffset[x]];
                            byte localX = renderTileLocalX[x];
                            int value = tile.HasHeight ? tile.Height[localX, localY] : 0;
                            terrain = value < 3 ? -1 : value;
                            if (needBorderData)
                            {
                                borderLandBuffer[index] = value > 3;
                                int rawPolitic = tile.HasPolitic ? tile.Politic[localX, localY] : 0;
                                int group = rawPolitic == 0 ? MapsFile.OceanRegionIndex : rawPolitic - 128;
                                borderGroupBuffer[index] = useProvinceBorders ? GetProvinceGroup(group) : group;
                            }
                        }

                        dynamicTravelMap[destRow + x] = elevationColours[terrain + 2];
                    }
                }
            }

            // Second pass: thin, one-sided borders. Every screen-space boundary
            // side between 4-adjacent land pixels is painted once, in the endpoint
            // with the higher ownership key. This halves thickness and avoids the
            // gaps produced by sampling a fixed world-space border mask.
            if (useBorders)
            {
                for (int y = 0; y < height; y++)
                {
                    int indexRow = y * width;
                    int destRow = (height - 1 - y) * width;
                    for (int x = 0; x < width; x++)
                    {
                        int index = indexRow + x;
                        if (!borderLandBuffer[index])
                            continue;

                        int group = borderGroupBuffer[index];
                        if (group < 0)
                            continue;

                        int key = BorderGroupKey(group, playerBorderGroup);

                        // Side to the right: (x, y) -- (x + 1, y)
                        if (x + 1 < width)
                        {
                            int nindex = index + 1;
                            if (borderLandBuffer[nindex])
                            {
                                int neighborGroup = borderGroupBuffer[nindex];
                                if (neighborGroup >= 0 && neighborGroup != group)
                                {
                                    int ownerX = key > BorderGroupKey(neighborGroup, playerBorderGroup) ? x : x + 1;
                                    dynamicTravelMap[destRow + ownerX] = GetBorderColour(group, neighborGroup, useProvinceBorders);
                                }
                            }
                        }

                        // Side below: (x, y) -- (x, y + 1)
                        if (y + 1 < height)
                        {
                            int nindex = index + width;
                            if (borderLandBuffer[nindex])
                            {
                                int neighborGroup = borderGroupBuffer[nindex];
                                if (neighborGroup >= 0 && neighborGroup != group)
                                {
                                    int ownerY = key > BorderGroupKey(neighborGroup, playerBorderGroup) ? y : y + 1;
                                    dynamicTravelMap[(height - 1 - ownerY) * width + x] = GetBorderColour(group, neighborGroup, useProvinceBorders);
                                }
                            }
                        }
                    }
                }
            }

            overworldTexture.SetPixels32(dynamicTravelMap);
            overworldTexture.Apply(false);
        }

        // protected virtual int GetRelIndex(int x, int y)
        // {

        // }

        public static Color32 GetElevationColour(int index)
        {
            if (index >= -2 && index <= 255)
                return elevationColours[index + 2];

            return new Color32((byte)(index / 2), (byte)(128 + (index / 2)), (byte)(index / 4), 255);
        }

        #endregion


        #region Region Identification

        // Start region identification & location crosshair
        void StartIdentify()
        {
            // Stop animation
            if (identifying)
                StopIdentify(false);

            identifying = true;
            identifyState = false;
            identifyChanges = 0;
            identifyLastChangeTime = 0;
        }

        // Stop region identification & location crosshair
        void StopIdentify(bool createPopUp = true)
        {
            if (FindingLocation && createPopUp)
                CreateConfirmationPopUp();

            identifying = false;
            identifyState = false;
            identifyChanges = 0;
            identifyLastChangeTime = 0;
            hasIdentifyPosition = false;
        }

        // Animate region identification & location crosshair
        void AnimateIdentify()
        {
            if (!identifying)
                return;

            // Check if enough time has elapsed since last flash and toggle state
            bool lastIdentifyState = identifyState;
            float time = Time.realtimeSinceStartup;

            if (time > identifyLastChangeTime + identifyFlashInterval)
            {
                identifyState = !identifyState;
                identifyLastChangeTime = time;
            }

            // Turn off flash after specified number of on states
            if (!lastIdentifyState && identifyState)
            {
                int flashCount = locationSelected ? identifyFlashCountSelected : identifyFlashCount;
                if (++identifyChanges > flashCount)
                {
                    StopIdentify();
                }
            }
        }


        #endregion

        #region console_commands

        public static class TravelMapConsoleCommands
        {
            public static void RegisterCommands()
            {
                try
                {
                    ConsoleCommandsDatabase.RegisterCommand(RevealLocations.name, RevealLocations.description, RevealLocations.usage, RevealLocations.Execute);
                    ConsoleCommandsDatabase.RegisterCommand(HideLocations.name, HideLocations.description, HideLocations.usage, HideLocations.Execute);
                    ConsoleCommandsDatabase.RegisterCommand(RevealLocation.name, RevealLocation.description, RevealLocation.usage, RevealLocation.Execute);
                    ConsoleCommandsDatabase.RegisterCommand(WaterStatus.name, WaterStatus.description, WaterStatus.usage, WaterStatus.Execute);
                    ConsoleCommandsDatabase.RegisterCommand(WaterEdge.name, WaterEdge.description, WaterEdge.usage, WaterEdge.Execute);
                    ConsoleCommandsDatabase.RegisterCommand(TileEdges.name, TileEdges.description, TileEdges.usage, TileEdges.Execute);
                    ConsoleCommandsDatabase.RegisterCommand(TileGrid.name, TileGrid.description, TileGrid.usage, TileGrid.Execute);
                    ConsoleCommandsDatabase.RegisterCommand(WodLocationSweep.name, WodLocationSweep.description, WodLocationSweep.usage, WodLocationSweep.Execute);
                }
                catch (System.Exception ex)
                {
                    DaggerfallUnity.LogMessage(ex.Message, true);
                }
            }

            private static class WaterEdge
            {
                public static readonly string name = "water_edge";
                public static readonly string description = "Prints heightmap Y across a tile edge";
                public static readonly string usage = "water_edge <x> <y> [row]";

                public static string Execute(params string[] args)
                {
                    if (args == null || args.Length < 2)
                        return HelpCommand.Execute(WaterEdge.name);
                    int x, y, row = 64;
                    if (!int.TryParse(args[0], out x) || !int.TryParse(args[1], out y))
                        return "usage: " + usage;
                    if (args.Length >= 3)
                        int.TryParse(args[2], out row);

                    DaggerfallTerrain left;
                    Terrain leftTerrain;
                    DaggerfallTerrain right;
                    Terrain rightTerrain;
                    if (!ProjectNWaterWorld.TryGetTerrainByPixel(x, y, out left, out leftTerrain) ||
                        !ProjectNWaterWorld.TryGetTerrainByPixel(x + 1, y, out right, out rightTerrain))
                        return "water_edge: both terrains are not loaded";

                    row = Mathf.Clamp(row, 0, left.MapData.heightmapSamples.GetLength(0) - 1);
                    string msg = "edge " + x + "," + y + " row=" + row + "\n";
                    float[] leftDist = ProjectNTerrainSampler.DebugLocalDistanceProfile(x, y, row);
                    float[] rightDist = ProjectNTerrainSampler.DebugLocalDistanceProfile(x + 1, y, row);
                    msg += "left Y/d ";
                    for (int sx = 0; sx <= 128; sx++)
                        msg += WorldY(left, leftTerrain, row, sx).ToString("F2") + "/" +
                               leftDist[sx].ToString("F0") + (sx < 128 ? "," : "");
                    msg += "\nright Y/d ";
                    for (int sx = 0; sx <= 128; sx++)
                        msg += WorldY(right, rightTerrain, row, sx).ToString("F2") + "/" +
                               rightDist[sx].ToString("F0") + (sx < 128 ? "," : "");
                    Debug.Log("[ProjectN Water] " + msg);
                    return msg;
                }

                static float WorldY(DaggerfallTerrain df, Terrain terrain, int row, int col)
                {
                    int cols = df.MapData.heightmapSamples.GetLength(1);
                    col = Mathf.Clamp(col, 0, cols - 1);
                    return terrain.transform.position.y +
                           df.MapData.heightmapSamples[row, col] * terrain.terrainData.size.y;
                }
            }

            private static class TileEdges
            {
                public static readonly string name = "tile_edges";
                public static readonly string description = "Exports all four tile edges and bordering neighbor edge points to CSV";
                public static readonly string usage = "tile_edges <x> <y>";

                public static string Execute(params string[] args)
                {
                    if (args == null || args.Length < 2)
                        return HelpCommand.Execute(TileEdges.name);
                    int x, y;
                    if (!int.TryParse(args[0], out x) || !int.TryParse(args[1], out y))
                        return "usage: " + usage;

                    DaggerfallTerrain targetDf;
                    Terrain targetTerrain;
                    if (!ProjectNWaterWorld.TryGetTerrainByPixel(x, y, out targetDf, out targetTerrain))
                        return "tile_edges: terrain " + x + "," + y + " is not loaded";

                    string[] sides = { "south", "east", "north", "west" };
                    int[] neighborDx = { 0, 1, 0, -1 };
                    int[] neighborDy = { 1, 0, -1, 0 };
                    string[] neighborSides = { "north", "west", "south", "east" };

                    int rows = targetDf.MapData.heightmapSamples.GetLength(0);
                    int cols = targetDf.MapData.heightmapSamples.GetLength(1);
                    int maxPoints = Math.Max(rows, cols);
                    StringBuilder csv = new StringBuilder();
                    StringBuilder missing = new StringBuilder();
                    csv.AppendLine("side,index,tile_x,tile_y,map_pixel_x,map_pixel_y,local_x,local_z,height_in_tile,world_x,world_y,world_z,neighbor_tile_x,neighbor_tile_y,neighbor_side,neighbor_index,neighbor_world_x,neighbor_world_y,neighbor_world_z,delta_x,delta_y,delta_z");

                    int pointCount = 0;
                    for (int s = 0; s < sides.Length; s++)
                    {
                        int nx = x + neighborDx[s];
                        int ny = y + neighborDy[s];
                        DaggerfallTerrain neighborDf;
                        Terrain neighborTerrain;
                        bool hasNeighbor = ProjectNWaterWorld.TryGetTerrainByPixel(nx, ny, out neighborDf, out neighborTerrain);
                        if (!hasNeighbor)
                            missing.Append((missing.Length > 0 ? ", " : "") + nx + "," + ny);

                        int sidePoints = (s == 0 || s == 2) ? cols : rows;
                        for (int i = 0; i < sidePoints; i++)
                        {
                            int row, col;
                            GetSideSample(s, i, rows, cols, out row, out col);

                            Vector3 world;
                            float localX, localZ, heightInTile;
                            GetPoint(targetDf, targetTerrain, row, col, out world, out localX, out localZ, out heightInTile);

                            float fx = cols > 1 ? col / (float)(cols - 1) : 0f;
                            float fy = rows > 1 ? row / (float)(rows - 1) : 0f;
                            double mapPixelX = (x - 1) + fx;
                            double mapPixelY = y - fy;

                            string line = sides[s] + "," + i + "," + x + "," + y + "," +
                                mapPixelX.ToString("F6", CultureInfo.InvariantCulture) + "," +
                                mapPixelY.ToString("F6", CultureInfo.InvariantCulture) + "," +
                                localX.ToString("F4", CultureInfo.InvariantCulture) + "," +
                                localZ.ToString("F4", CultureInfo.InvariantCulture) + "," +
                                heightInTile.ToString("F4", CultureInfo.InvariantCulture) + "," +
                                world.x.ToString("F4", CultureInfo.InvariantCulture) + "," +
                                world.y.ToString("F4", CultureInfo.InvariantCulture) + "," +
                                world.z.ToString("F4", CultureInfo.InvariantCulture);

                            if (hasNeighbor)
                            {
                                int nRows = neighborDf.MapData.heightmapSamples.GetLength(0);
                                int nCols = neighborDf.MapData.heightmapSamples.GetLength(1);
                                int nRow, nCol;
                                GetSideSample((s + 2) % 4, i, nRows, nCols, out nRow, out nCol);
                                Vector3 nWorld;
                                float nLocalX, nLocalZ, nHeight;
                                GetPoint(neighborDf, neighborTerrain, nRow, nCol, out nWorld, out nLocalX, out nLocalZ, out nHeight);
                                Vector3 delta = nWorld - world;
                                line += "," + nx + "," + ny + "," + neighborSides[s] + "," + i + "," +
                                    nWorld.x.ToString("F4", CultureInfo.InvariantCulture) + "," +
                                    nWorld.y.ToString("F4", CultureInfo.InvariantCulture) + "," +
                                    nWorld.z.ToString("F4", CultureInfo.InvariantCulture) + "," +
                                    delta.x.ToString("F5", CultureInfo.InvariantCulture) + "," +
                                    delta.y.ToString("F5", CultureInfo.InvariantCulture) + "," +
                                    delta.z.ToString("F5", CultureInfo.InvariantCulture);
                            }
                            else
                            {
                                line += "," + nx + "," + ny + "," + neighborSides[s] + "," + i + ",,,,,,";
                            }

                            csv.AppendLine(line);
                            pointCount++;
                        }
                    }

                    string path;
                    try
                    {
                        path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "tile_edges_" + x + "_" + y + ".csv"));
                        File.WriteAllText(path, csv.ToString());
                    }
                    catch (Exception ex)
                    {
                        return "tile_edges: write failed: " + ex.Message;
                    }

                    string msg = "tile_edges: wrote " + pointCount + " points for " + x + "," + y + " to " + path;
                    if (missing.Length > 0)
                        msg += " (neighbor terrain not loaded: " + missing + ")";
                    Debug.Log("[ProjectN WOD] " + msg);
                    return msg;
                }

                static void GetSideSample(int side, int index, int rows, int cols, out int row, out int col)
                {
                    switch (side)
                    {
                        case 0: row = 0; col = index; break;              // south edge, west -> east
                        case 1: row = index; col = cols - 1; break;        // east edge, south -> north
                        case 2: row = rows - 1; col = index; break;        // north edge, west -> east
                        default: row = index; col = 0; break;              // west edge, south -> north
                    }
                }

                static void GetPoint(DaggerfallTerrain df, Terrain terrain, int row, int col,
                    out Vector3 world, out float localX, out float localZ, out float heightInTile)
                {
                    int rows = df.MapData.heightmapSamples.GetLength(0);
                    int cols = df.MapData.heightmapSamples.GetLength(1);
                    Vector3 size = terrain.terrainData.size;
                    float fx = cols > 1 ? col / (float)(cols - 1) : 0f;
                    float fz = rows > 1 ? row / (float)(rows - 1) : 0f;
                    float normalizedHeight = df.MapData.heightmapSamples[row, col];
                    heightInTile = normalizedHeight * size.y;
                    localX = fx * size.x;
                    localZ = fz * size.z;
                    world = terrain.transform.TransformPoint(new Vector3(localX, heightInTile, localZ));
                }
            }

            private static class TileGrid
            {
                public static readonly string name = "tile_grid";
                public static readonly string description = "Exports all height samples of one terrain tile to CSV";
                public static readonly string usage = "tile_grid <x> <y>";

                public static string Execute(params string[] args)
                {
                    if (args == null || args.Length < 2)
                        return HelpCommand.Execute(TileGrid.name);
                    int x, y;
                    if (!int.TryParse(args[0], out x) || !int.TryParse(args[1], out y))
                        return "usage: " + usage;

                    DaggerfallTerrain df;
                    Terrain terrain;
                    if (!ProjectNWaterWorld.TryGetTerrainByPixel(x, y, out df, out terrain))
                        return "tile_grid: terrain " + x + "," + y + " is not loaded";

                    int rows = df.MapData.heightmapSamples.GetLength(0);
                    int cols = df.MapData.heightmapSamples.GetLength(1);
                    StringBuilder csv = new StringBuilder(rows * cols * 90);
                    csv.AppendLine("row,col,map_pixel_x,map_pixel_y,local_x,local_z,height_in_tile,world_x,world_y,world_z");
                    Vector3 size = terrain.terrainData.size;
                    for (int row = 0; row < rows; row++)
                    {
                        float fy = rows > 1 ? row / (float)(rows - 1) : 0f;
                        float localZ = fy * size.z;
                        double mapPixelY = y - fy;
                        for (int col = 0; col < cols; col++)
                        {
                            float fx = cols > 1 ? col / (float)(cols - 1) : 0f;
                            float localX = fx * size.x;
                            float height = df.MapData.heightmapSamples[row, col] * size.y;
                            Vector3 world = terrain.transform.TransformPoint(new Vector3(localX, height, localZ));
                            csv.Append(row).Append(',').Append(col).Append(',')
                                .Append(((x - 1) + fx).ToString("F6", CultureInfo.InvariantCulture)).Append(',')
                                .Append(mapPixelY.ToString("F6", CultureInfo.InvariantCulture)).Append(',')
                                .Append(localX.ToString("F4", CultureInfo.InvariantCulture)).Append(',')
                                .Append(localZ.ToString("F4", CultureInfo.InvariantCulture)).Append(',')
                                .Append(height.ToString("F4", CultureInfo.InvariantCulture)).Append(',')
                                .Append(world.x.ToString("F4", CultureInfo.InvariantCulture)).Append(',')
                                .Append(world.y.ToString("F4", CultureInfo.InvariantCulture)).Append(',')
                                .Append(world.z.ToString("F4", CultureInfo.InvariantCulture)).AppendLine();
                        }
                    }

                    string path;
                    try
                    {
                        path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "tile_grid_" + x + "_" + y + ".csv"));
                        File.WriteAllText(path, csv.ToString());
                    }
                    catch (Exception ex)
                    {
                        return "tile_grid: write failed: " + ex.Message;
                    }

                    string msg = "tile_grid: wrote " + (rows * cols) + " points for " + x + "," + y + " to " + path;
                    Debug.Log("[ProjectN WOD] " + msg);
                    return msg;
                }
            }

            private static class WodLocationSweep
            {
                public static readonly string name = "wod_location_sweep";
                public static readonly string description = "Evaluates WOD target/water cells at every canonical location (dev diagnostic)";
                public static readonly string usage = "wod_location_sweep";

                public static string Execute(params string[] args)
                {
                    return ProjectNWodLocationSweep.Run();
                }
            }

            private static class WaterStatus
            {
                public static readonly string name = "water_status";
                public static readonly string description = "Prints ProjectN water core diagnostics";
                public static readonly string usage = "water_status";

                public static string Execute(params string[] args)
                {
                    GameManager gm = GameManager.Instance;
                    if (gm == null || gm.PlayerObject == null)
                        return "water_status: no active game";

                    bool paused = GameManager.IsGamePaused;

                    ITerrainSampler sampler = DaggerfallUnity.Instance.TerrainSampler;
                    StreamingWorld sw = gm.StreamingWorld;
                    float oceanSample = sampler.OceanElevation;
                    if (sampler is ProjectNTerrainSampler)
                        oceanSample -= ProjectNTerrainSampler.VerticalRebase;
                    float oceanY = oceanSample * sw.TerrainScale + sw.WorldCompensation.y;
                    Vector3 pos = gm.PlayerObject.transform.position;
                    float localSurfaceY;
                    if (ProjectNWaterWorld.TryGetWaterSurfaceWorldY(pos.x, pos.z, out localSurfaceY))
                        oceanY = localSurfaceY;

                    DFPosition pixel = gm.PlayerGPS.CurrentMapPixel;
                    GameObject go = sw.GetTerrainFromPixel(pixel.X, pixel.Y);
                    DaggerfallTerrain df = go != null ? go.GetComponent<DaggerfallTerrain>() : null;
                    Terrain terrain = go != null ? go.GetComponent<Terrain>() : null;
                    float groundY = terrain != null
                        ? terrain.SampleHeight(pos) + terrain.transform.position.y
                        : float.NaN;

                    float inputX = InputManager.Instance != null ? InputManager.Instance.Horizontal : 0f;
                    float inputY = InputManager.Instance != null ? InputManager.Instance.Vertical : 0f;
                    Vector3 velocity = gm.PlayerController != null ? gm.PlayerController.velocity : Vector3.zero;
                    bool swimming = gm.PlayerMotor != null && gm.PlayerMotor.IsSwimming;
                    bool levitating = gm.PlayerMotor != null && gm.PlayerMotor.IsLevitating;

                    string msg = "pixel=" + pixel.X + "," + pixel.Y +
                        " sampler=" + sampler.GetType().Name + " v" + sampler.Version +
                        " terrainScale=" + sw.TerrainScale.ToString("F2") +
                        " terrain=" + (df != null) +
                        " oceanY=" + oceanY.ToString("F2") +
                        " player=" + pos.x.ToString("F2") + "," + pos.y.ToString("F2") + "," + pos.z.ToString("F2") +
                        " groundY=" + groundY.ToString("F2") +
                        " depth=" + (oceanY - groundY).ToString("F2") +
                        " input=" + inputX.ToString("F2") + "," + inputY.ToString("F2") +
                        " velocity=" + velocity.x.ToString("F2") + "," + velocity.y.ToString("F2") + "," + velocity.z.ToString("F2") +
                        " swimming=" + swimming +
                        " levitating=" + levitating +
                        " paused=" + paused +
                        " coastBake=" + ProjectNCoastDistance.IsLoaded;
                    Debug.Log("[ProjectN Water] " + msg);
                    return msg;
                }
            }

            private static class RevealLocations
            {
                public static readonly string name = "map_reveallocations";
                public static readonly string description = "Reveals undiscovered locations on travelmap (temporary)";
                public static readonly string usage = "map_reveallocations";


                public static string Execute(params string[] args)
                {
                    if (GameManager.Instance.IsPlayerInside)
                    {
                        return "this command only has an effect when outside";
                    }

                    revealUndiscoveredLocations = true;
                    return "undiscovered locations have been revealed (temporary) on the travelmap";
                }
            }

            private static class HideLocations
            {
                public static readonly string name = "map_hidelocations";
                public static readonly string description = "Hides undiscovered locations on travelmap";
                public static readonly string usage = "map_hidelocations";


                public static string Execute(params string[] args)
                {
                    if (GameManager.Instance.IsPlayerInside)
                    {
                        return "this command only has an effect when outside";
                    }

                    revealUndiscoveredLocations = false;
                    return "undiscovered locations have been hidden on the travelmap again";
                }

            }

            private static class RevealLocation
            {
                public static readonly string name = "map_reveallocation";
                public static readonly string error = "Failed to reveal location with given regionName and locatioName on travelmap";
                public static readonly string description = "Permanently reveals the location with [locationName] in region [regionName] on travelmap";
                public static readonly string usage = "map_reveallocation [regionName] [locationName] - inside the name strings use underscores instead of spaces, e.g Dragontail_Mountains";

                public static string Execute(params string[] args)
                {
                    if (args == null || args.Length < 2)
                    {
                        try
                        {
                            Wenzil.Console.Console.Log("please provide both a region name as well as a location name");
                            return HelpCommand.Execute(RevealLocation.name);
                        }
                        catch
                        {
                            return HelpCommand.Execute(RevealLocation.name);
                        }
                    }
                    else
                    {
                        string regionName = args[0];
                        string locationName = args[1];
                        regionName = regionName.Replace("_", " ");
                        locationName = locationName.Replace("_", " ");
                        try
                        {
                            GameManager.Instance.PlayerGPS.DiscoverLocation(regionName, locationName);
                            return String.Format("revealed location {0} : {1} on the travelmap", regionName, locationName);
                        }
                        catch (Exception ex)
                        {
                            return string.Format("Could not reveal location: {0}", ex.Message);
                        }
                    }
                }
            }
        }

        #endregion
    }

    public class TravelMapTileData
    {
        public int TileX;
        public int TileY;
        public int[,] Politic;
        public int[,] Climate;
        public byte[,] Height;
        public bool HasPolitic;
        public bool HasClimate;
        public bool ClimateLoaded;
        public bool HasHeight;
        public long LastAccess;

        public static TravelMapTileData Empty(int tileX, int tileY)
        {
            return new TravelMapTileData
            {
                TileX = tileX,
                TileY = tileY,
                Politic = new int[MapsFile.TileDim, MapsFile.TileDim],
                Climate = null,
                Height = new byte[MapsFile.TileDim, MapsFile.TileDim],
            };
        }
    }
}
