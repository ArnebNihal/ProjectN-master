using UnityEngine;
using DaggerfallWorkshop.Game.UserInterface;

namespace DaggerfallWorkshop.Game.UserInterfaceWindows
{
    /// <summary>
    /// ProjectN-specific toggles, accessible from the main menu.
    /// </summary>
    public class DaggerfallProjectNTogglesWindow : DaggerfallPopupWindow
    {
        protected Panel togglesPanel;
        protected Panel mapPage;
        protected Panel rationsPage;
        protected Panel timePage;
        protected Panel climatePage;
        protected Button mapTabButton;
        protected Button rationsTabButton;
        protected Button timeTabButton;
        protected Button climateTabButton;
        protected Checkbox projectNMap;
        protected Checkbox explorerMap;
        protected Checkbox performanceDetail;
        protected Checkbox balancedDetail;
        protected Checkbox highDetail;
        protected Checkbox showBorders;
        protected Checkbox showOutlines;
        protected Checkbox showCoordinates;
        protected Checkbox markQuestLocations;
        protected Checkbox vanillaMapAccess;
        protected Checkbox enableRations;
        protected Checkbox autoRations;
        protected Checkbox enableSleepiness;
        protected Checkbox vanillaTime;
        protected Checkbox realTime;
        protected Checkbox enableTemperature;
        protected Checkbox useWodTerrain;

        public DaggerfallProjectNTogglesWindow(IUserInterfaceManager uiManager, IUserInterfaceWindow previousWindow = null)
            : base(uiManager, previousWindow)
        {
        }

        protected override void Setup()
        {
            ParentPanel.BackgroundColor = ScreenDimColor;

            togglesPanel = new Panel();
            togglesPanel.Size = new Vector2(310, 190);
            togglesPanel.HorizontalAlignment = HorizontalAlignment.Center;
            togglesPanel.VerticalAlignment = VerticalAlignment.Middle;
            togglesPanel.BackgroundColor = new Color(0.1f, 0.1f, 0.1f, 0.95f);
            togglesPanel.Outline.Enabled = true;
            NativePanel.Components.Add(togglesPanel);

            TextLabel title = DaggerfallUI.AddTextLabel(
                DaggerfallUI.DefaultFont,
                new Vector2(0, 4),
                TextManager.Instance.GetText("MainMenu", "projectNToggles"),
                togglesPanel);
            title.HorizontalAlignment = HorizontalAlignment.Center;
            title.ShadowPosition = Vector2.zero;

            mapTabButton = AddTabButton(10, 18, "Map");
            rationsTabButton = AddTabButton(74, 18, "Survival");
            timeTabButton = AddTabButton(138, 18, "Time");
            climateTabButton = AddTabButton(202, 18, "Climate");
            mapTabButton.OnMouseClick += MapTabButton_OnMouseClick;
            rationsTabButton.OnMouseClick += RationsTabButton_OnMouseClick;
            timeTabButton.OnMouseClick += TimeTabButton_OnMouseClick;
            climateTabButton.OnMouseClick += ClimateTabButton_OnMouseClick;

            mapPage = AddPage();
            rationsPage = AddPage();
            rationsPage.Enabled = false;
            timePage = AddPage();
            timePage.Enabled = false;
            climatePage = AddPage();
            climatePage.Enabled = false;

            // World map mode
            AddSectionLabel(mapPage, "World Map", 10, 18);
            projectNMap = AddCheckbox(mapPage, 10, 32, "ProjectN", DaggerfallUnity.Settings.WorldMapSystem == 0);
            explorerMap = AddCheckbox(mapPage, 10, 44, "Explorer", DaggerfallUnity.Settings.WorldMapSystem == 1);
            AddInfoLabel(mapPage, "ProjectN shows discovered locations. Explorer shows every location.", 10, 56, 140);
            projectNMap.OnToggleState += ProjectNMap_OnToggleState;
            explorerMap.OnToggleState += ExplorerMap_OnToggleState;

            // Detail level
            AddSectionLabel(mapPage, "Map Detail", 10, 78);
            performanceDetail = AddCheckbox(mapPage, 10, 92, "Performance", DaggerfallUnity.Settings.WorldMapDetailThreshold < 0.9f);
            balancedDetail = AddCheckbox(mapPage, 10, 104, "Balanced", DaggerfallUnity.Settings.WorldMapDetailThreshold >= 0.9f && DaggerfallUnity.Settings.WorldMapDetailThreshold < 1.5f);
            highDetail = AddCheckbox(mapPage, 10, 116, "High", DaggerfallUnity.Settings.WorldMapDetailThreshold >= 1.5f);
            AddInfoLabel(mapPage, "Performance loads fewer tiles. High is sharper but loads more detail.", 10, 128, 140);
            performanceDetail.OnToggleState += PerformanceDetail_OnToggleState;
            balancedDetail.OnToggleState += BalancedDetail_OnToggleState;
            highDetail.OnToggleState += HighDetail_OnToggleState;

            // Display options
            AddSectionLabel(mapPage, "Display", 160, 18);
            showBorders = AddCheckbox(mapPage, 160, 32, "Borders", DaggerfallUnity.Settings.WorldMapShowBorders);
            showOutlines = AddCheckbox(mapPage, 160, 44, "Location outlines", DaggerfallUnity.Settings.TravelMapLocationsOutline);
            showCoordinates = AddCheckbox(mapPage, 160, 56, "Cursor coordinates", DaggerfallUnity.Settings.WorldMapShowCoordinates);
            AddInfoLabel(mapPage, "Region borders when zoomed in, province borders when zoomed out. Coordinates replace the region label.", 160, 68, 140);
            markQuestLocations = AddCheckbox(mapPage, 160, 84, "Mark quests on map", DaggerfallUnity.Settings.WorldMapMarkQuestLocations);
            markQuestLocations.Enabled = DaggerfallUnity.Settings.WorldMapSystem == 0;

            // Local map options
            AddSectionLabel(mapPage, "Local Map", 160, 100);
            vanillaMapAccess = AddCheckbox(
                mapPage,
                160,
                114,
                TextManager.Instance.GetText("GameSettings", "vanillaMapAccess"),
                DaggerfallUnity.Settings.VanillaMapAccess);
            AddInfoLabel(mapPage, TextManager.Instance.GetText("GameSettings", "vanillaMapAccessInfo"), 160, 126, 140);

            // Ration and water options
            AddSectionLabel(rationsPage, "Rations & Water", 10, 18);
            enableRations = AddCheckbox(rationsPage, 10, 34, "Enable Rations & Water", DaggerfallUnity.Settings.EnableRations);
            autoRations = AddCheckbox(rationsPage, 10, 48, "Auto Rations & Water", DaggerfallUnity.Settings.AutoEatRations);
            AddInfoLabel(rationsPage, "Enable Rations & Water gives starting rations and a waterskin and enables hunger, ration, thirst, and waterskin systems. Auto Rations & Water eats rations when starving and drinks from your waterskin when thirsty.", 10, 64, 280);

            // Sleepiness / sleep-debt options
            AddSectionLabel(rationsPage, "Sleep", 10, 94);
            enableSleepiness = AddCheckbox(rationsPage, 10, 108, "Enable Sleepiness", DaggerfallUnity.Settings.EnableSleepiness);
            AddInfoLabel(rationsPage, "Tracks time awake and sleep quality. Sleepiness drains fatigue and can lead to collapse. Off disables sleepiness and its fatigue drain; hunger and temperature still apply.", 10, 122, 280);

            // Game time options
            AddSectionLabel(timePage, "Game Time", 10, 18);
            vanillaTime = AddCheckbox(timePage, 10, 32, "Vanilla (12:1)", DaggerfallUnity.Settings.UseVanillaGameTime);
            realTime = AddCheckbox(timePage, 10, 44, "Real-time (1:1)", !DaggerfallUnity.Settings.UseVanillaGameTime);
            vanillaTime.OnToggleState += VanillaTime_OnToggleState;
            realTime.OnToggleState += RealTime_OnToggleState;
            AddInfoLabel(timePage, "Vanilla 12:1 keeps quest timers, enemy spawn waves, and day/night at classic pacing: one game minute every 5 real seconds. Real-time 1:1 advances one game second per real second, so timed quests and periodic spawns take 12 times longer, while hunger, sleep, and weather needs last longer.", 10, 56, 280);

            // Temperature / exposure options
            AddSectionLabel(climatePage, "Temperature", 10, 18);
            enableTemperature = AddCheckbox(climatePage, 10, 32, "Enable Temperature Effects", DaggerfallUnity.Settings.EnableTemperatureEffects);
            AddInfoLabel(climatePage, "Enables temperature fatigue, cold/heat attribute debuffs, and exposure damage. Temperature-caused exhaustion is lethal. Off disables these effects; weather visuals and seasons still apply.", 10, 46, 280);

            // Terrain provider (applies on next world load / new game)
            AddSectionLabel(climatePage, "Terrain", 10, 78);
            useWodTerrain = AddCheckbox(climatePage, 10, 92, "WOD terrain (restart)", DaggerfallUnity.Settings.UseWodTerrain);
            AddInfoLabel(climatePage, "Uses World of Daggerfall terrain generation for land heights. Takes effect after restarting the game or pressing Play again in the Editor.", 10, 106, 280);

            enableRations.OnToggleState += EnableRations_OnToggleState;
            EnableRations_OnToggleState();
            SelectTab(0);

            Button closeButton = new Button();
            closeButton.Size = new Vector2(30, 10);
            closeButton.HorizontalAlignment = HorizontalAlignment.Center;
            closeButton.Position = new Vector2(0, togglesPanel.Size.y - 14);
            closeButton.Outline.Enabled = true;
            closeButton.Label.Text = TextManager.Instance.GetText("MainMenu", "close");
            closeButton.OnMouseClick += CloseButton_OnMouseClick;
            togglesPanel.Components.Add(closeButton);
        }

        Button AddTabButton(int x, int y, string label)
        {
            Button button = new Button();
            button.Size = new Vector2(60, 10);
            button.Position = new Vector2(x, y);
            button.BackgroundColor = new Color(0.18f, 0.18f, 0.18f, 1f);
            button.Outline.Enabled = true;
            button.Label.Text = label;
            button.Label.TextColor = DaggerfallUI.DaggerfallDefaultTextColor;
            button.Label.ShadowPosition = Vector2.zero;
            togglesPanel.Components.Add(button);
            return button;
        }

        Panel AddPage()
        {
            Panel page = new Panel();
            page.Position = new Vector2(0, 28);
            page.Size = new Vector2(310, 150);
            page.BackgroundColor = Color.clear;
            togglesPanel.Components.Add(page);
            return page;
        }

        Checkbox AddCheckbox(Panel page, int x, int y, string label, bool isChecked)
        {
            Checkbox checkbox = DaggerfallUI.AddCheckbox(new Vector2(x, y), isChecked, page);
            checkbox.Label.Text = label;
            checkbox.Label.TextColor = DaggerfallUI.DaggerfallDefaultTextColor;
            checkbox.Label.ShadowPosition = Vector2.zero;
            return checkbox;
        }

        void AddSectionLabel(Panel page, string text, int x, int y)
        {
            TextLabel label = DaggerfallUI.AddTextLabel(
                DaggerfallUI.DefaultFont,
                new Vector2(x, y),
                text,
                page);
            label.TextColor = DaggerfallUI.DaggerfallDefaultTextColor;
            label.ShadowPosition = Vector2.zero;
            label.TextScale = 0.85f;
        }

        void AddInfoLabel(Panel page, string text, int x, int y, int maxWidth)
        {
            TextLabel label = DaggerfallUI.AddTextLabel(
                DaggerfallUI.DefaultFont,
                new Vector2(x, y),
                text,
                page);
            label.TextColor = new Color(0.75f, 0.75f, 0.75f, 1f);
            label.ShadowPosition = Vector2.zero;
            label.TextScale = 0.66f;
            label.WrapText = true;
            label.WrapWords = true;
            label.MaxWidth = maxWidth;
        }

        void MapTabButton_OnMouseClick(BaseScreenComponent sender, Vector2 position)
        {
            SelectTab(0);
        }

        void RationsTabButton_OnMouseClick(BaseScreenComponent sender, Vector2 position)
        {
            SelectTab(1);
        }

        void TimeTabButton_OnMouseClick(BaseScreenComponent sender, Vector2 position)
        {
            SelectTab(2);
        }

        void ClimateTabButton_OnMouseClick(BaseScreenComponent sender, Vector2 position)
        {
            SelectTab(3);
        }

        void SelectTab(int tabIndex)
        {
            mapPage.Enabled = tabIndex == 0;
            rationsPage.Enabled = tabIndex == 1;
            timePage.Enabled = tabIndex == 2;
            climatePage.Enabled = tabIndex == 3;
            Color selectedColor = new Color(0.25f, 0.45f, 0.25f, 1f);
            Color normalColor = new Color(0.18f, 0.18f, 0.18f, 1f);
            mapTabButton.BackgroundColor = tabIndex == 0 ? selectedColor : normalColor;
            rationsTabButton.BackgroundColor = tabIndex == 1 ? selectedColor : normalColor;
            timeTabButton.BackgroundColor = tabIndex == 2 ? selectedColor : normalColor;
            climateTabButton.BackgroundColor = tabIndex == 3 ? selectedColor : normalColor;
        }

        void VanillaTime_OnToggleState()
        {
            if (!vanillaTime.IsChecked)
                vanillaTime.IsChecked = true;
            realTime.IsChecked = false;
        }

        void RealTime_OnToggleState()
        {
            if (!realTime.IsChecked)
                realTime.IsChecked = true;
            vanillaTime.IsChecked = false;
        }

        void EnableRations_OnToggleState()
        {
            autoRations.Enabled = enableRations.IsChecked;
        }

        void ProjectNMap_OnToggleState()
        {
            if (!projectNMap.IsChecked)
                projectNMap.IsChecked = true;
            explorerMap.IsChecked = false;
            if (markQuestLocations != null)
                markQuestLocations.Enabled = true;
        }

        void ExplorerMap_OnToggleState()
        {
            if (!explorerMap.IsChecked)
                explorerMap.IsChecked = true;
            projectNMap.IsChecked = false;
            if (markQuestLocations != null)
                markQuestLocations.Enabled = false;
        }

        void PerformanceDetail_OnToggleState()
        {
            if (!performanceDetail.IsChecked)
                performanceDetail.IsChecked = true;
            balancedDetail.IsChecked = false;
            highDetail.IsChecked = false;
        }

        void BalancedDetail_OnToggleState()
        {
            if (!balancedDetail.IsChecked)
                balancedDetail.IsChecked = true;
            performanceDetail.IsChecked = false;
            highDetail.IsChecked = false;
        }

        void HighDetail_OnToggleState()
        {
            if (!highDetail.IsChecked)
                highDetail.IsChecked = true;
            performanceDetail.IsChecked = false;
            balancedDetail.IsChecked = false;
        }

        public override void OnPop()
        {
            base.OnPop();

            if (projectNMap != null)
                DaggerfallUnity.Settings.WorldMapSystem = explorerMap.IsChecked ? 1 : 0;
            if (performanceDetail != null)
            {
                DaggerfallUnity.Settings.WorldMapDetailThreshold = performanceDetail.IsChecked ? 0.75f :
                    highDetail.IsChecked ? 2f : 1f;
            }
            if (showBorders != null)
                DaggerfallUnity.Settings.WorldMapShowBorders = showBorders.IsChecked;
            if (showOutlines != null)
                DaggerfallUnity.Settings.TravelMapLocationsOutline = showOutlines.IsChecked;
            if (showCoordinates != null)
                DaggerfallUnity.Settings.WorldMapShowCoordinates = showCoordinates.IsChecked;
            if (markQuestLocations != null)
                DaggerfallUnity.Settings.WorldMapMarkQuestLocations = markQuestLocations.IsChecked;
            if (vanillaMapAccess != null)
                DaggerfallUnity.Settings.VanillaMapAccess = vanillaMapAccess.IsChecked;
            if (enableRations != null)
                DaggerfallUnity.Settings.EnableRations = enableRations.IsChecked;
            if (autoRations != null)
                DaggerfallUnity.Settings.AutoEatRations = autoRations.IsChecked;
            if (enableSleepiness != null && DaggerfallUnity.Settings.EnableSleepiness != enableSleepiness.IsChecked)
            {
                DaggerfallUnity.Settings.EnableSleepiness = enableSleepiness.IsChecked;
                Sleep.ResetSleepiness();
            }
            if (vanillaTime != null && DaggerfallUnity.Settings.UseVanillaGameTime != vanillaTime.IsChecked)
            {
                DaggerfallUnity.Settings.UseVanillaGameTime = vanillaTime.IsChecked;
                WorldTime worldTime = DaggerfallUnity.Instance.WorldTime;
                if (worldTime != null && worldTime.TimeScale > 0f)
                    worldTime.TimeScale = vanillaTime.IsChecked ? 12f : 1f;
            }
            if (enableTemperature != null)
                DaggerfallUnity.Settings.EnableTemperatureEffects = enableTemperature.IsChecked;
            if (useWodTerrain != null)
                DaggerfallUnity.Settings.UseWodTerrain = useWodTerrain.IsChecked;

            DaggerfallUnity.Settings.SaveSettings();
        }

        void CloseButton_OnMouseClick(BaseScreenComponent sender, Vector2 position)
        {
            CloseWindow();
        }
    }
}
