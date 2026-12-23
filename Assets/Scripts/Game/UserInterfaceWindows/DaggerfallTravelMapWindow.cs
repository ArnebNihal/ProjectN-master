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
        protected int[] borderRegionBuffer;
        protected bool[] borderLandBuffer;
        protected const int travelMapWidth = 320;
        protected const int travelMapHeight = 200;
        protected const int mapViewHeight = 200;
        protected const int tileCacheCapacity = 128;
        protected DFRegion mouseRegion;
        protected DFRegion searchRegion;
        protected int searchRegionIndex = -1;
        protected int currentDFRegionIndex = -1;
        protected int lastQueryLocationIndex = -1;
        protected int lastQueryLocationTile = -1;
        protected string lastQueryLocationName;
        protected MapSummary locationSummary;
        protected readonly Dictionary<int, MapSummary> screenLocationIndex = new Dictionary<int, MapSummary>();

        // Detailed tile cache. Only the tiles under the viewport are loaded.
        protected readonly Dictionary<int, TravelMapTileData> tileCache = new Dictionary<int, TravelMapTileData>();
        protected long tileAccessCounter;
        protected Texture2D tileDecodeTexture;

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

        protected TextLabel regionLabel;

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
                    mouseRegion = GetTileData(tileIndex % MapsFile.TileX, tileIndex / MapsFile.TileX).Region;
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
            borderRegionBuffer = new int[pixelCount];
            borderLandBuffer = new bool[pixelCount];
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
                float threshold = Mathf.Clamp(DaggerfallUnity.Settings.WorldMapDetailThreshold, 0.25f, 4f);
                return overviewAvailable && mapScale >= threshold;
            }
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
                        Vector2 delta = mouse - panLastMouse;
                        mapCenter.X -= Mathf.RoundToInt(delta.x * mapScale);
                        mapCenter.Y -= Mathf.RoundToInt(delta.y * mapScale);
                        ClampMapCenter();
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
                        Vector2 target = GetCoordinates();
                        mapCenter = new DFPosition((int)target.x, (int)target.y);
                        ClampMapCenter();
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

        // Updates location dots. This iterates the location index instead of
        // testing every pixel in the viewport.
        protected virtual void UpdateMapLocationDotsTexture()
        {
            int width = travelMapWidth;
            int height = mapViewHeight;
            int originX = MapOriginX;
            int originY = MapOriginY;

            Array.Clear(locationDotsPixelBuffer, 0, locationDotsPixelBuffer.Length);
            Array.Clear(locationDotsOutlinePixelBuffer, 0, locationDotsOutlinePixelBuffer.Length);
            screenLocationIndex.Clear();

            EnsureGlobalLocationIndex();

            foreach (MapSummary globalSummary in globalLocationIndex.Values)
            {
                MapSummary summary = globalSummary;
                DFPosition pos = MapsFile.GetPixelFromPixelID(summary.ID);
                if (pos.X < originX || pos.Y < originY ||
                    pos.X >= originX + (width * mapScale) ||
                    pos.Y >= originY + (height * mapScale))
                    continue;

                if (!IsLocationDiscoveredFast(summary))
                    continue;

                int colorIndex = GetPixelColorIndex(summary.LocationType);
                if (colorIndex == -1)
                    continue;

                int screenX = Mathf.FloorToInt((pos.X - originX) / mapScale);
                int screenY = Mathf.FloorToInt((pos.Y - originY) / mapScale);
                if (screenX < 0 || screenX >= width || screenY < 0 || screenY >= height)
                    continue;

                summary.TileIndex = (pos.X / MapsFile.TileDim) + (pos.Y / MapsFile.TileDim) * MapsFile.TileX;
                summary.RegionIndex = GetPoliticValue(pos.X, pos.Y, true);

                int offset = (height - 1 - screenY) * width + screenX;
                locationDotsPixelBuffer[offset] = locationPixelColors[colorIndex];
                screenLocationIndex[offset] = summary;

                if (DaggerfallUnity.Settings.TravelMapLocationsOutline)
                {
                    PlotDotOutline(offset, screenX, screenY, width, height);
                }
            }

            if (DaggerfallUnity.Settings.TravelMapLocationsOutline)
            {
                locationDotsOutlineTexture.SetPixels32(locationDotsOutlinePixelBuffer);
                locationDotsOutlineTexture.Apply(false);
            }

            locationDotsTexture.SetPixels32(locationDotsPixelBuffer);
            locationDotsTexture.Apply(false);

            if (DaggerfallUnity.Settings.TravelMapLocationsOutline && regionLocationDotsOutlinesOverlayPanel != null)
                for (int i = 0; i < regionLocationDotsOutlinesOverlayPanel.Length; i++)
                    regionLocationDotsOutlinesOverlayPanel[i].BackgroundTexture = locationDotsOutlineTexture;
            regionLocationDotsOverlayPanel.BackgroundTexture = locationDotsTexture;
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
            TravelMapTileData tile = GetTileData(tileX, tileY);
            ulong id = MapsFile.GetMapPixelID(mapPixelX, mapPixelY);

            if (tile.Region.MapIdLookup == null || !tile.Region.MapIdLookup.ContainsKey(id))
                return false;

            int index = tile.Region.MapIdLookup[id];
            locationSummary.ID = tile.Region.MapTable[index].MapId;
            locationSummary.MapID = tile.Region.MapTable[index].MapId;
            locationSummary.RegionIndex = GetPoliticValue(mapPixelX, mapPixelY, true);
            locationSummary.TileIndex = tileX + tileY * MapsFile.TileX;
            locationSummary.MapIndex = index;
            locationSummary.LocationType = tile.Region.MapTable[index].LocationType;
            locationSummary.DungeonType = tile.Region.MapTable[index].DungeonType;
            locationSummary.Discovered = tile.Region.MapTable[index].Discovered;
            return true;
        }

        public bool HasLocation(int mapPixelX, int mapPixelY)
        {
            MapSummary summary;
            return HasLocation(mapPixelX, mapPixelY, out summary);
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

                        TravelMapTileData tile = GetTileData(tileIndex % MapsFile.TileX, tileIndex / MapsFile.TileX);
                        AddSearchLocations(tile.Region, region, names, table, nameLookup, idLookup);
                    }
                }

                if (names.Count == 0)
                    AddSearchLocations(mouseRegion, region, names, table, nameLookup, idLookup);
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
            tile.Climate = LoadTileMatrix("climate", tileX, tileY, out tile.HasClimate);
            tile.Height = LoadTileHeight(tileX, tileY, out tile.HasHeight);

            int tileIndex = tileX + tileY * MapsFile.TileX;
            try
            {
                WorldMap wMap = WorldMaps.LoadMergedTile(tileIndex);
                tile.Region.Name = wMap.Name;
                tile.Region.LocationCount = wMap.LocationCount;
                tile.Region.MapNames = wMap.MapNames ?? new string[0];
                tile.Region.MapTable = wMap.MapTable ?? new DFRegion.RegionMapTable[0];
                tile.Region.MapIdLookup = wMap.MapIdLookup ?? new Dictionary<ulong, int>();
                tile.Region.MapNameLookup = wMap.MapNameLookup ?? new Dictionary<string, int>();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Travel map: failed to load merged tile " + tileIndex + ": " + ex.Message);
            }

            return tile;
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
            string path = Path.Combine(WorldMaps.mapPath, "mapDictOld.json");
            if (Arena2Overlay.FileExists(path))
            {
                try
                {
                    Dictionary<string, MapSummary> raw = JsonConvert.DeserializeObject<Dictionary<string, MapSummary>>(Arena2Overlay.ReadAllText(path));
                    foreach (KeyValuePair<string, MapSummary> pair in raw)
                    {
                        ulong id;
                        if (ulong.TryParse(pair.Key, out id))
                            globalLocationIndex[id] = pair.Value;
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("Travel map: failed to load global location index: " + ex.Message);
                }
            }

            bool hadCanonicalIndex = globalLocationIndex.Count > 0;

            // Generated filler index is additive and never overrides canonical entries.
            Dictionary<ulong, MapSummary> generatedIndex = LocationTileIO.LoadGeneratedIndex(WorldMaps.mapPath);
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

            globalLocationIndexLoaded = true;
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
                    TravelMapTileData tile = GetTileData(tileX, tileY);
                    if (tile.Region.MapNames == null || tile.Region.MapTable == null)
                        continue;

                    int index = entry.MapIndex;
                    if (index < 0 || index >= tile.Region.MapNames.Length || index >= tile.Region.MapTable.Length ||
                        tile.Region.MapTable[index].MapId != entry.ID)
                    {
                        if (tile.Region.MapIdLookup == null || !tile.Region.MapIdLookup.TryGetValue(entry.ID, out index))
                            continue;
                        if (index < 0 || index >= tile.Region.MapNames.Length || index >= tile.Region.MapTable.Length)
                            continue;
                    }

                    DFRegion.RegionMapTable table = tile.Region.MapTable[index];
                    DFPosition pos = MapsFile.GetPixelFromPixelID(table.MapId);
                    if (!HasLocation(pos.X, pos.Y, out summary))
                        continue;

                    searchName = table.MapId != 0 ? TextManager.Instance.GetLocalizedLocationName(table.MapId, tile.Region.MapNames[index]) : null;
                    if (string.IsNullOrEmpty(searchName))
                        searchName = tile.Region.MapNames[index];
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
            regionTexture = new Texture2D(travelMapWidth, travelMapHeight, TextureFormat.ARGB32, false);
            regionTexture.filterMode = FilterMode.Point;
            regionPanel.BackgroundTexture = regionTexture;
        }

        protected virtual void SetupClimateBuffer()
        {
            climateBuffer = new Color32[travelMapWidth * travelMapHeight];
            climateTexture = new Texture2D(travelMapWidth, travelMapHeight, TextureFormat.ARGB32, false);
            climateTexture.filterMode = FilterMode.Point;
            climatePanel.BackgroundTexture = climateTexture;
        }

        protected virtual void UpdateClimateAreaTexture()
        {
            if (!climateToggle)
                return;

            int width = travelMapWidth;
            int height = mapViewHeight;
            int originX = MapOriginX;
            int originY = MapOriginY;

            for (int y = 0; y < height; y++)
            {
                int worldY = originY + (int)(y * mapScale);
                for (int x = 0; x < width; x++)
                {
                    int worldX = originX + (int)(x * mapScale);
                    int value = GetClimateValue(worldX, worldY);

                    Color32 colour;
                    switch (value)
                    {
                        case 223:   // Ocean
                            colour = new Color32(0, 0, 0, 0);
                            break;
                        case 224:   // Desert
                            colour = new Color32(217, 217, 217, mapAlphaChannel);
                            break;
                        case 225:   // Savannah
                            colour = new Color32(255, 255, 255, mapAlphaChannel);
                            break;
                        case 226:   // Mountains
                            colour = new Color32(230, 196, 230, mapAlphaChannel);
                            break;
                        case 227:   // RainForest
                            colour = new Color32(0, 152, 25, mapAlphaChannel);
                            break;
                        case 228:   // Swamp
                            colour = new Color32(115, 153, 141, mapAlphaChannel);
                            break;
                        case 229:   // Sub tropical
                            colour = new Color32(180, 180, 179, mapAlphaChannel);
                            break;
                        case 230:   // Woodland hills (aka Mountain Woods)
                            colour = new Color32(191, 143, 191, mapAlphaChannel);
                            break;
                        case 231:   // TemperateWoodland (aka Woodlands)
                            colour = new Color32(0, 190, 0, mapAlphaChannel);
                            break;
                        case 232:   // Haunted woodland
                            colour = new Color32(190, 166, 143, mapAlphaChannel);
                            break;
                        default:
                            colour = new Color32(0, 0, 0, 0);
                            break;
                    }

                    climateBuffer[(height - 1 - y) * width + x] = colour;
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
            int originX = MapOriginX;
            int originY = MapOriginY;
            int actualPolitic = GetPlayerRegion();

            for (int y = 0; y < height; y++)
            {
                int worldY = originY + (int)(y * mapScale);
                for (int x = 0; x < width; x++)
                {
                    int worldX = originX + (int)(x * mapScale);
                    int value = GetPoliticValue(worldX, worldY, true);

                    if (value == MapsFile.OceanRegionIndex)
                        value = -1;
                    else if (value == actualPolitic)
                        value = -1;
                    else
                        value %= 10;

                    regionBuffer[(height - 1 - y) * width + x] = GetRegionColour(value);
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
            int tileX = summary.TileIndex % MapsFile.TileX;
            int tileY = summary.TileIndex / MapsFile.TileX;
            mouseRegion = GetTileData(tileX, tileY).Region;

            if (locationSummary.MapIndex < 0 ||
                mouseRegion.MapNames == null ||
                locationSummary.MapIndex >= mouseRegion.MapNames.Length)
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
                mouseRegion = TravelMapTileData.Empty(0, 0).Region;
                return;
            }

            mouseRegion = GetTileData(x / MapsFile.TileDim, y / MapsFile.TileDim).Region;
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
                regionLabel.Text = string.Format("{0} : {1}", regionName, GetLocationNameInCurrentRegion(locationSummary.MapIndex, true));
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
                    regionLabel.Text = string.Format("{0}, {1}", x, y);
                }
                else
                {
                    int region = GetPoliticValue(x, y, true);
                    regionLabel.Text = region >= 0 && region < WorldData.WorldSetting.RegionNames.Length ? GetRegionName(region) : string.Empty;
                }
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
                int tileX = locationSummary.TileIndex % MapsFile.TileX;
                int tileY = locationSummary.TileIndex / MapsFile.TileX;
                DFRegion region = GetTileData(tileX, tileY).Region;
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
            mouseRegion = GetTileData(mapCenter.X / MapsFile.TileDim, mapCenter.Y / MapsFile.TileDim).Region;
            RenderMapIfDirty();
            NativePanel.BackgroundTexture = overworldTexture;
            NativePanel.BackgroundTextureLayout = BackgroundLayout.StretchToFill;
        }

        protected virtual void RenderBaseMap()
        {
            int width = travelMapWidth;
            int height = mapViewHeight;
            int originX = MapOriginX;
            int originY = MapOriginY;
            bool useBorders = DaggerfallUnity.Settings.WorldMapShowBorders;
            int actualPolitic = useBorders ? GetPlayerRegion() : -1;

            // First pass: terrain and a screen-space region map.
            for (int y = 0; y < height; y++)
            {
                int worldY = originY + (int)(y * mapScale);
                for (int x = 0; x < width; x++)
                {
                    int worldX = originX + (int)(x * mapScale);
                    int index = y * width + x;
                    int terrain;

                    if (worldX < 0 || worldY < 0 || worldX >= MapsFile.WorldWidth || worldY >= MapsFile.WorldHeight)
                    {
                        terrain = -1;
                        borderLandBuffer[index] = false;
                        borderRegionBuffer[index] = -1;
                    }
                    else
                    {
                        int value = GetHeightValue(worldX, worldY);
                        terrain = value < 3 ? -1 : value;
                        borderLandBuffer[index] = value > 3;
                        borderRegionBuffer[index] = useBorders ? GetPoliticValue(worldX, worldY, true) : -1;
                    }

                    dynamicTravelMap[(height - 1 - y) * width + x] = GetElevationColour(terrain);
                }
            }

            // Second pass: mark a pixel as border when any adjacent screen
            // pixel belongs to another region. This avoids the gaps produced by
            // sampling a fixed world-space border mask at different zooms.
            if (useBorders)
            {
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        int index = y * width + x;
                        int region = borderRegionBuffer[index];
                        if (!borderLandBuffer[index] || region == -1 || region == actualPolitic)
                            continue;

                        bool border = false;
                        for (int oy = -1; oy <= 1 && !border; oy++)
                        {
                            int ny = y + oy;
                            if (ny < 0 || ny >= height)
                                continue;

                            for (int ox = -1; ox <= 1; ox++)
                            {
                                if (ox == 0 && oy == 0)
                                    continue;

                                int nx = x + ox;
                                if (nx < 0 || nx >= width)
                                    continue;

                                int nindex = ny * width + nx;
                                if (borderLandBuffer[nindex] && borderRegionBuffer[nindex] != region)
                                {
                                    border = true;
                                    break;
                                }
                            }
                        }

                        if (border)
                            dynamicTravelMap[(height - 1 - y) * width + x] = GetElevationColour(-2);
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
            Color32 colour = new Color32();

            switch (index)
            {
                case -1:
                    colour = new Color32(40, 71, 166, 255);
                    break;

                case -2:
                    colour = new Color32(243, 239, 44, 255);
                    break;

                default:
                    colour = new Color32((byte)(index / 2), (byte)(128 + (index / 2)), (byte)(index / 4), 255);
                    break;
            }

            return colour;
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
                }
                catch (System.Exception ex)
                {
                    DaggerfallUnity.LogMessage(ex.Message, true);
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
        public DFRegion Region;
        public bool HasPolitic;
        public bool HasClimate;
        public bool HasHeight;
        public long LastAccess;

        public static TravelMapTileData Empty(int tileX, int tileY)
        {
            return new TravelMapTileData
            {
                TileX = tileX,
                TileY = tileY,
                Politic = new int[MapsFile.TileDim, MapsFile.TileDim],
                Climate = new int[MapsFile.TileDim, MapsFile.TileDim],
                Height = new byte[MapsFile.TileDim, MapsFile.TileDim],
                Region = new DFRegion
                {
                    Name = string.Empty,
                    LocationCount = 0,
                    MapNames = new string[0],
                    MapTable = new DFRegion.RegionMapTable[0],
                    MapIdLookup = new Dictionary<ulong, int>(),
                    MapNameLookup = new Dictionary<string, int>(),
                },
            };
        }
    }
}
