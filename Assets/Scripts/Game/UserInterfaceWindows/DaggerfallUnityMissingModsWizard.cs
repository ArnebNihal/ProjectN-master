using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.Utility;
using DaggerfallWorkshop.Game.Utility.ModSupport;
using DaggerfallWorkshop.Utility.AssetInjection;

namespace DaggerfallWorkshop.Game.UserInterfaceWindows
{
    /// <summary>
    /// Shown at startup when the third-party DET or RMB Resource Pack mods are
    /// not present. Lets the player open the download links and import the
    /// downloaded .dfmod files into the game's Mods folder.
    /// </summary>
    public class DaggerfallUnityMissingModsWizard : DaggerfallPopupWindow
    {
        const string titleScreenFilename = "StartupBackground2";
        const SongFiles titleSongFile = SongFiles.song_5strong;

        Panel mainPanel = new Panel();
        Panel browserPanel = new Panel();
        FolderBrowser browser = new FolderBrowser();
        Texture2D titleTexture;

        TextLabel expandedStatusLabel = new TextLabel();
        TextLabel rmbStatusLabel = new TextLabel();
        TextLabel errorLabel = new TextLabel();
        TextLabel browserTitleLabel = new TextLabel();
        TextLabel browserErrorLabel = new TextLabel();
        Button selectExpandedButton = new Button();
        Button selectRmbButton = new Button();

        Color backgroundColor = new Color(0, 0, 0, 0.84f);
        Color unselectedTextColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        Color installedColor = new Color(0.25f, 0.95f, 0.35f, 1f);
        Color missingColor = new Color(0.95f, 0.55f, 0.35f, 1f);
        Color errorColor = new Color(1f, 0.4f, 0.4f, 1f);

        ProjectNRequiredModKind selectingKind;
        bool completing;

        public DaggerfallUnityMissingModsWizard(IUserInterfaceManager uiManager)
            : base(uiManager)
        {
        }

        protected override void Setup()
        {
            AllowCancel = false;
            allowFreeScaling = false;

            titleTexture = Resources.Load<Texture2D>(titleScreenFilename);
            if (titleTexture != null)
            {
                titleTexture.filterMode = DaggerfallUI.Instance.GlobalFilterMode;
                ParentPanel.BackgroundTexture = titleTexture;
                ParentPanel.BackgroundTextureLayout = BackgroundLayout.ScaleToFit;
            }
            ParentPanel.BackgroundColor = Color.black;

            BuildMainPanel();
            BuildBrowserPanel();

            // Exit button
            Button exitButton = new Button();
            exitButton.Size = new Vector2(20, 9);
            exitButton.HorizontalAlignment = HorizontalAlignment.Center;
            exitButton.VerticalAlignment = VerticalAlignment.Bottom;
            exitButton.BackgroundColor = new Color(0.2f, 0.2f, 0.2f, 0.6f);
            exitButton.Outline.Enabled = true;
            exitButton.Label.Text = "Exit";
            exitButton.OnMouseClick += ExitButton_OnMouseClick;
            NativePanel.Components.Add(exitButton);

            SetCursor();
            UpdateStatuses();
        }

        void BuildMainPanel()
        {
            mainPanel.BackgroundColor = backgroundColor;
            mainPanel.HorizontalAlignment = HorizontalAlignment.Center;
            mainPanel.VerticalAlignment = VerticalAlignment.Middle;
            mainPanel.Size = new Vector2(306, 174);
            mainPanel.Outline.Enabled = true;
            NativePanel.Components.Add(mainPanel);

            TextLabel titleLabel = new TextLabel();
            titleLabel.Text = "Required Mods";
            titleLabel.Position = new Vector2(0, 5);
            titleLabel.HorizontalAlignment = HorizontalAlignment.Center;
            titleLabel.TextScale = 1.05f;
            titleLabel.TextColor = DaggerfallUI.DaggerfallDefaultTextColor;
            titleLabel.ShadowPosition = Vector2.zero;
            mainPanel.Components.Add(titleLabel);

            TextLabel messageLabel = AddWrappedLabel(mainPanel,
                "The following mods have not given us permission to distribute them in the game releases, please download both from the provided links and then select them via the related Button",
                10, 20, 286, 0.66f, unselectedTextColor);

            // Daggerfall Expanded Textures
            AddModRow(mainPanel, ProjectNRequiredModKind.ExpandedTextures, 52,
                out selectExpandedButton, out expandedStatusLabel, selectExpandedButton_OnMouseClick);
            // RMB Resource Pack
            AddModRow(mainPanel, ProjectNRequiredModKind.RmbResourcePack, 88,
                out selectRmbButton, out rmbStatusLabel, selectRmbButton_OnMouseClick);

            errorLabel = AddWrappedLabel(mainPanel, string.Empty, 10, 124, 286, 0.64f, errorColor);

            AddWrappedLabel(mainPanel,
                "Download the Windows/Linux files above, then use Select modfile to import each .dfmod or downloaded .zip. The game will continue automatically once both mods are installed.",
                10, 143, 286, 0.62f, new Color(0.75f, 0.75f, 0.75f, 1f));
        }

        void AddModRow(Panel parent, ProjectNRequiredModKind kind, float y,
            out Button selectButton, out TextLabel statusLabel, Action clickHandler)
        {
            TextLabel nameLabel = new TextLabel();
            nameLabel.Text = ProjectNRequiredMods.GetTitle(kind) + "  v" + ProjectNRequiredMods.GetVersion(kind);
            nameLabel.Position = new Vector2(10, y);
            nameLabel.TextScale = 0.85f;
            nameLabel.TextColor = DaggerfallUI.DaggerfallDefaultTextColor;
            nameLabel.ShadowPosition = Vector2.zero;
            parent.Components.Add(nameLabel);

            Button linkButton = new Button();
            linkButton.Position = new Vector2(10, y + 11);
            linkButton.Size = new Vector2(178, 11);
            linkButton.BackgroundColor = new Color(0.12f, 0.18f, 0.32f, 0.9f);
            linkButton.Outline.Enabled = true;
            string url = ProjectNRequiredMods.GetDownloadUrl(kind);
            linkButton.Label.Text = url.Replace("https://www.", string.Empty);
            linkButton.Label.TextColor = new Color(0.65f, 0.82f, 1f, 1f);
            linkButton.Label.TextScale = 0.48f;
            linkButton.ToolTipText = url;
            linkButton.OnMouseClick += (sender, position) => Application.OpenURL(url);
            parent.Components.Add(linkButton);

            selectButton = new Button();
            selectButton.Position = new Vector2(196, y + 5);
            selectButton.Size = new Vector2(100, 13);
            selectButton.Outline.Enabled = true;
            selectButton.BackgroundColor = new Color(0.0f, 0.45f, 0.0f, 0.8f);
            selectButton.Label.Text = "Select modfile";
            selectButton.OnMouseClick += (sender, position) => clickHandler();
            parent.Components.Add(selectButton);

            statusLabel = new TextLabel();
            statusLabel.Position = new Vector2(196, y + 21);
            statusLabel.TextScale = 0.68f;
            statusLabel.ShadowPosition = Vector2.zero;
            parent.Components.Add(statusLabel);
        }

        TextLabel AddWrappedLabel(Panel parent, string text, float x, float y, int maxWidth, float scale, Color color)
        {
            TextLabel label = new TextLabel();
            label.Text = text;
            label.Position = new Vector2(x, y);
            label.TextScale = scale;
            label.TextColor = color;
            label.ShadowPosition = Vector2.zero;
            label.WrapText = true;
            label.WrapWords = true;
            label.MaxWidth = maxWidth;
            parent.Components.Add(label);
            return label;
        }

        void BuildBrowserPanel()
        {
            browserPanel.BackgroundColor = backgroundColor;
            browserPanel.HorizontalAlignment = HorizontalAlignment.Center;
            browserPanel.VerticalAlignment = VerticalAlignment.Middle;
            browserPanel.Size = new Vector2(280, 174);
            browserPanel.Outline.Enabled = true;
            browserPanel.Enabled = false;
            NativePanel.Components.Add(browserPanel);

            browserTitleLabel.Position = new Vector2(0, 6);
            browserTitleLabel.HorizontalAlignment = HorizontalAlignment.Center;
            browserTitleLabel.TextScale = 0.85f;
            browserTitleLabel.TextColor = DaggerfallUI.DaggerfallDefaultTextColor;
            browserTitleLabel.ShadowPosition = Vector2.zero;
            browserPanel.Components.Add(browserTitleLabel);

            browser.Position = new Vector2(4, 22);
            browser.Size = new Vector2(272, 122);
            browser.HorizontalAlignment = HorizontalAlignment.Center;
            browser.FileSearchPattern = "*.dfmod;*.zip";
            browser.OnConfirmFile += Browser_OnConfirmFile;
            browserPanel.Components.Add(browser);

            browserErrorLabel = AddWrappedLabel(browserPanel, string.Empty, 6, 145, 268, 0.64f, errorColor);

            Button cancelButton = new Button();
            cancelButton.Size = new Vector2(44, 10);
            cancelButton.Position = new Vector2(0, 160);
            cancelButton.HorizontalAlignment = HorizontalAlignment.Center;
            cancelButton.BackgroundColor = new Color(0.35f, 0.15f, 0.15f, 0.8f);
            cancelButton.Outline.Enabled = true;
            cancelButton.Label.Text = "Cancel";
            cancelButton.OnMouseClick += (sender, position) => CloseBrowser();
            browserPanel.Components.Add(cancelButton);
        }

        public override void Update()
        {
            base.Update();

            if (!DaggerfallUI.Instance.DaggerfallSongPlayer.IsPlaying)
                DaggerfallUI.Instance.DaggerfallSongPlayer.Play(titleSongFile);
        }

        void UpdateStatuses()
        {
            bool expandedInstalled = ProjectNRequiredMods.IsInstalled(ProjectNRequiredModKind.ExpandedTextures);
            bool rmbInstalled = ProjectNRequiredMods.IsInstalled(ProjectNRequiredModKind.RmbResourcePack);

            expandedStatusLabel.Text = expandedInstalled ? "Installed" : "Missing";
            expandedStatusLabel.TextColor = expandedInstalled ? installedColor : missingColor;
            selectExpandedButton.Enabled = !expandedInstalled;

            rmbStatusLabel.Text = rmbInstalled ? "Installed" : "Missing";
            rmbStatusLabel.TextColor = rmbInstalled ? installedColor : missingColor;
            selectRmbButton.Enabled = !rmbInstalled;
        }

        void OpenBrowser(ProjectNRequiredModKind kind)
        {
            selectingKind = kind;
            errorLabel.Text = string.Empty;
            browserErrorLabel.Text = string.Empty;
            browserTitleLabel.Text = "Select " + ProjectNRequiredMods.GetTitle(kind) + " (.dfmod or .zip)";
            browser.FileSelectionMode = true;
            browser.FileSearchPattern = "*.dfmod;*.zip";
            mainPanel.Enabled = false;
            browserPanel.Enabled = true;
        }

        void CloseBrowser()
        {
            browserPanel.Enabled = false;
            mainPanel.Enabled = true;
            browserErrorLabel.Text = string.Empty;
        }

        void selectExpandedButton_OnMouseClick()
        {
            OpenBrowser(ProjectNRequiredModKind.ExpandedTextures);
        }

        void selectRmbButton_OnMouseClick()
        {
            OpenBrowser(ProjectNRequiredModKind.RmbResourcePack);
        }

        void Browser_OnConfirmFile(string path)
        {
            string error;
            if (!ProjectNRequiredMods.TryImportModFile(path, selectingKind, out error))
            {
                browserErrorLabel.Text = error;
                return;
            }

            UpdateStatuses();
            CloseBrowser();

            if (ProjectNRequiredMods.AreAllInstalled())
                CompleteAndContinue();
        }

        void CompleteAndContinue()
        {
            if (completing)
                return;
            completing = true;

            try
            {
                ModManager modManager = ModManager.Instance;
                if (modManager != null)
                {
                    modManager.Refresh();
                    modManager.AutoSortMods();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("ProjectN: could not refresh mods after import: " + ex.Message);
            }

            SetCursor(true);
            StateManager.OnStateChange -= StateManager_OnStateChange;
            SceneManager.LoadScene(SceneControl.GameSceneIndex);
        }

        void ExitButton_OnMouseClick(BaseScreenComponent sender, Vector2 position)
        {
            Application.Quit();
        }

        void SetCursor(bool refresh = false)
        {
            int cursorWidth = 32;
            int cursorHeight = 32;

            Texture2D tex;
            if (TextureReplacement.TryImportTexture("Cursor", true, out tex))
            {
                CursorMode cursorMode = CursorMode.Auto;
                cursorWidth = tex.width;
                cursorHeight = tex.height;
                if (SystemInfo.operatingSystemFamily == OperatingSystemFamily.Windows && (cursorWidth > 32 || cursorHeight > 32))
                    cursorMode = CursorMode.ForceSoftware;
                Cursor.SetCursor(tex, Vector2.zero, cursorMode);
            }
            else
            {
                Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
            }

            DaggerfallUnity.Settings.CursorWidth = cursorWidth;
            DaggerfallUnity.Settings.CursorHeight = cursorHeight;

            if (!refresh)
                StateManager.OnStateChange += StateManager_OnStateChange;
        }

        void StateManager_OnStateChange(StateManager.StateTypes state)
        {
            if (state == StateManager.StateTypes.Start)
            {
                StateManager.OnStateChange -= StateManager_OnStateChange;
                SetCursor(true);
            }
        }
    }
}
