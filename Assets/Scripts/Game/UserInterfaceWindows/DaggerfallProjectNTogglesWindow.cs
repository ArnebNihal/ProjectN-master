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
        protected Checkbox projectNMap;
        protected Checkbox explorerMap;
        protected Checkbox performanceDetail;
        protected Checkbox balancedDetail;
        protected Checkbox highDetail;
        protected Checkbox showBorders;
        protected Checkbox showOutlines;
        protected Checkbox showCoordinates;
        protected Checkbox vanillaMapAccess;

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

            // World map mode
            AddSectionLabel("World Map", 10, 18);
            projectNMap = AddCheckbox(10, 32, "ProjectN", DaggerfallUnity.Settings.WorldMapSystem == 0);
            explorerMap = AddCheckbox(10, 44, "Explorer", DaggerfallUnity.Settings.WorldMapSystem == 1);
            AddInfoLabel("ProjectN shows discovered locations. Explorer shows every location.", 10, 56, 140);
            projectNMap.OnToggleState += ProjectNMap_OnToggleState;
            explorerMap.OnToggleState += ExplorerMap_OnToggleState;

            // Detail level
            AddSectionLabel("Map Detail", 10, 78);
            performanceDetail = AddCheckbox(10, 92, "Performance", DaggerfallUnity.Settings.WorldMapDetailThreshold < 0.9f);
            balancedDetail = AddCheckbox(10, 104, "Balanced", DaggerfallUnity.Settings.WorldMapDetailThreshold >= 0.9f && DaggerfallUnity.Settings.WorldMapDetailThreshold < 1.5f);
            highDetail = AddCheckbox(10, 116, "High", DaggerfallUnity.Settings.WorldMapDetailThreshold >= 1.5f);
            AddInfoLabel("Performance loads fewer tiles. High is sharper but loads more detail.", 10, 128, 140);
            performanceDetail.OnToggleState += PerformanceDetail_OnToggleState;
            balancedDetail.OnToggleState += BalancedDetail_OnToggleState;
            highDetail.OnToggleState += HighDetail_OnToggleState;

            // Display options
            AddSectionLabel("Display", 160, 18);
            showBorders = AddCheckbox(160, 32, "Region borders", DaggerfallUnity.Settings.WorldMapShowBorders);
            showOutlines = AddCheckbox(160, 44, "Location outlines", DaggerfallUnity.Settings.TravelMapLocationsOutline);
            showCoordinates = AddCheckbox(160, 56, "Cursor coordinates", DaggerfallUnity.Settings.WorldMapShowCoordinates);
            AddInfoLabel("Borders show political boundaries. Coordinates replace the region label.", 160, 68, 140);

            // Local map options
            AddSectionLabel("Local Map", 160, 100);
            vanillaMapAccess = AddCheckbox(
                160,
                114,
                TextManager.Instance.GetText("GameSettings", "vanillaMapAccess"),
                DaggerfallUnity.Settings.VanillaMapAccess);
            AddInfoLabel(TextManager.Instance.GetText("GameSettings", "vanillaMapAccessInfo"), 160, 126, 140);

            Button closeButton = new Button();
            closeButton.Size = new Vector2(30, 10);
            closeButton.HorizontalAlignment = HorizontalAlignment.Center;
            closeButton.Position = new Vector2(0, togglesPanel.Size.y - 14);
            closeButton.Outline.Enabled = true;
            closeButton.Label.Text = TextManager.Instance.GetText("MainMenu", "close");
            closeButton.OnMouseClick += CloseButton_OnMouseClick;
            togglesPanel.Components.Add(closeButton);
        }

        Checkbox AddCheckbox(int x, int y, string label, bool isChecked)
        {
            Checkbox checkbox = DaggerfallUI.AddCheckbox(new Vector2(x, y), isChecked, togglesPanel);
            checkbox.Label.Text = label;
            checkbox.Label.TextColor = DaggerfallUI.DaggerfallDefaultTextColor;
            checkbox.Label.ShadowPosition = Vector2.zero;
            return checkbox;
        }

        void AddSectionLabel(string text, int x, int y)
        {
            TextLabel label = DaggerfallUI.AddTextLabel(
                DaggerfallUI.DefaultFont,
                new Vector2(x, y),
                text,
                togglesPanel);
            label.TextColor = DaggerfallUI.DaggerfallDefaultTextColor;
            label.ShadowPosition = Vector2.zero;
            label.TextScale = 0.85f;
        }

        void AddInfoLabel(string text, int x, int y, int maxWidth)
        {
            TextLabel label = DaggerfallUI.AddTextLabel(
                DaggerfallUI.DefaultFont,
                new Vector2(x, y),
                text,
                togglesPanel);
            label.TextColor = new Color(0.75f, 0.75f, 0.75f, 1f);
            label.ShadowPosition = Vector2.zero;
            label.TextScale = 0.66f;
            label.WrapText = true;
            label.WrapWords = true;
            label.MaxWidth = maxWidth;
        }

        void ProjectNMap_OnToggleState()
        {
            if (!projectNMap.IsChecked)
                projectNMap.IsChecked = true;
            explorerMap.IsChecked = false;
        }

        void ExplorerMap_OnToggleState()
        {
            if (!explorerMap.IsChecked)
                explorerMap.IsChecked = true;
            projectNMap.IsChecked = false;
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
            if (vanillaMapAccess != null)
                DaggerfallUnity.Settings.VanillaMapAccess = vanillaMapAccess.IsChecked;

            DaggerfallUnity.Settings.SaveSettings();
        }

        void CloseButton_OnMouseClick(BaseScreenComponent sender, Vector2 position)
        {
            CloseWindow();
        }
    }
}
