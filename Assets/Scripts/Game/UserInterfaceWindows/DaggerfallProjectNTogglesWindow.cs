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
        protected Checkbox vanillaMapAccess;

        public DaggerfallProjectNTogglesWindow(IUserInterfaceManager uiManager, IUserInterfaceWindow previousWindow = null)
            : base(uiManager, previousWindow)
        {
        }

        protected override void Setup()
        {
            ParentPanel.BackgroundColor = ScreenDimColor;

            togglesPanel = new Panel();
            togglesPanel.Size = new Vector2(210, 90);
            togglesPanel.HorizontalAlignment = HorizontalAlignment.Center;
            togglesPanel.VerticalAlignment = VerticalAlignment.Middle;
            togglesPanel.BackgroundColor = new Color(0.1f, 0.1f, 0.1f, 0.9f);
            togglesPanel.Outline.Enabled = true;
            NativePanel.Components.Add(togglesPanel);

            TextLabel title = DaggerfallUI.AddTextLabel(
                DaggerfallUI.DefaultFont,
                new Vector2(0, 5),
                TextManager.Instance.GetText("MainMenu", "projectNToggles"),
                togglesPanel);
            title.HorizontalAlignment = HorizontalAlignment.Center;
            title.ShadowPosition = Vector2.zero;

            vanillaMapAccess = DaggerfallUI.AddCheckbox(new Vector2(8, 30), DaggerfallUnity.Settings.VanillaMapAccess, togglesPanel);
            vanillaMapAccess.Label.Text = TextManager.Instance.GetText("GameSettings", "vanillaMapAccess");
            vanillaMapAccess.Label.TextColor = DaggerfallUI.DaggerfallDefaultTextColor;
            vanillaMapAccess.Label.ShadowPosition = Vector2.zero;

            Button closeButton = new Button();
            closeButton.Size = new Vector2(30, 10);
            closeButton.HorizontalAlignment = HorizontalAlignment.Center;
            closeButton.Position = new Vector2(0, togglesPanel.Size.y - 14);
            closeButton.Outline.Enabled = true;
            closeButton.Label.Text = TextManager.Instance.GetText("MainMenu", "close");
            closeButton.OnMouseClick += CloseButton_OnMouseClick;
            togglesPanel.Components.Add(closeButton);
        }

        public override void OnPop()
        {
            base.OnPop();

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