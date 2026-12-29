using UnityEngine;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.Utility;
using DaggerfallWorkshop.Utility.AssetInjection;

namespace DaggerfallWorkshop.Game.UserInterfaceWindows
{
    /// <summary>
    /// First-run thank-you page for mod authors who gave ProjectN permission to
    /// use their work. Can be disabled with the checkbox on this screen.
    /// </summary>
    public class DaggerfallUnityThankYouWizard : DaggerfallPopupWindow
    {
        const string titleScreenFilename = "StartupBackground2";
        const SongFiles titleSongFile = SongFiles.song_5strong;

        struct ThankYouMod
        {
            public string Name;
            public string Author;
            public string Url;
        }

        static readonly ThankYouMod[] ThankYouMods =
        {
            new ThankYouMod
            {
                Name = "DIEP - Rosy's Resources",
                Author = "RosyTheRascal",
                Url = "https://www.nexusmods.com/daggerfallunity/mods/1053",
            },
            new ThankYouMod
            {
                Name = "New Paintings",
                Author = "PRAEst76",
                Url = "https://www.nexusmods.com/daggerfallunity/mods/417",
            },
            new ThankYouMod
            {
                Name = "Tamriel Atelier",
                Author = "Mothsbee",
                Url = "https://www.nexusmods.com/daggerfallunity/mods/1291",
            },
            new ThankYouMod
            {
                Name = "Climates & Calories",
                Author = "Ralzar",
                Url = "https://www.nexusmods.com/daggerfallunity/mods/49",
            },
            new ThankYouMod
            {
                Name = "Basic Roads",
                Author = "Hazelnut",
                Url = "https://www.nexusmods.com/daggerfallunity/mods/134",
            },
            new ThankYouMod
            {
                Name = "Roleplay & Realism",
                Author = "Hazelnut",
                Url = "https://www.nexusmods.com/daggerfallunity/mods/16",
            },
            new ThankYouMod
            {
                Name = "Iliac Puddle No More",
                Author = "jet082",
                Url = "https://www.nexusmods.com/daggerfallunity/mods/1304",
            },
            new ThankYouMod
            {
                Name = "World of Daggerfall - Terrain",
                Author = "monobelisk, Freak2121, carademono, & Ninelan",
                Url = "https://github.com/drcarademono/wod-terrain",
            },
            new ThankYouMod
            {
                Name = "Elves and Beastfolk",
                Author = "Wilhelm Black",
                Url = "https://www.nexusmods.com/daggerfallunity/mods/509",
            },
            new ThankYouMod
            {
                Name = "Redguards of Hammerfell",
                Author = "Wilhelm Black",
                Url = "https://www.nexusmods.com/daggerfallunity/mods/666",
            },
        };

        Panel mainPanel = new Panel();
        Checkbox dontShowAgain;
        Texture2D titleTexture;

        Color backgroundColor = new Color(0, 0, 0, 0.84f);
        Color secondaryTextColor = new Color(0.8f, 0.8f, 0.8f, 1f);

        public DaggerfallUnityThankYouWizard(IUserInterfaceManager uiManager)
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

            mainPanel.BackgroundColor = backgroundColor;
            mainPanel.HorizontalAlignment = HorizontalAlignment.Center;
            mainPanel.VerticalAlignment = VerticalAlignment.Middle;
            mainPanel.Size = new Vector2(306, 192);
            mainPanel.Outline.Enabled = true;
            NativePanel.Components.Add(mainPanel);

            TextLabel titleLabel = new TextLabel();
            titleLabel.Text = "Thank You!";
            titleLabel.Position = new Vector2(0, 5);
            titleLabel.HorizontalAlignment = HorizontalAlignment.Center;
            titleLabel.TextScale = 1.1f;
            titleLabel.TextColor = DaggerfallUI.DaggerfallDefaultTextColor;
            titleLabel.ShadowPosition = Vector2.zero;
            mainPanel.Components.Add(titleLabel);

            AddWrappedLabel(
                "The Horizons Team thanks the following mod authors for giving permission for the use of the following mods:",
                10, 19, 286, 0.64f, secondaryTextColor);

            float rowY = 33f;
            for (int i = 0; i < ThankYouMods.Length; i++, rowY += 13.5f)
                AddModRow(ThankYouMods[i], rowY);

            dontShowAgain = DaggerfallUI.AddCheckbox(new Vector2(0, 0), false, mainPanel);
            dontShowAgain.Label.Text = "Do not show this page again";
            dontShowAgain.Label.TextScale = 0.68f;
            dontShowAgain.Label.TextColor = DaggerfallUI.DaggerfallDefaultTextColor;
            dontShowAgain.Label.ShadowPosition = Vector2.zero;
            dontShowAgain.HorizontalAlignment = HorizontalAlignment.None;
            dontShowAgain.VerticalAlignment = VerticalAlignment.None;

            // Bottom red Close button, matching the main-menu exit button shape.
            Button closeButton = new Button();
            closeButton.Size = new Vector2(41, 15);
            closeButton.HorizontalAlignment = HorizontalAlignment.Center;
            closeButton.VerticalAlignment = VerticalAlignment.Bottom;
            closeButton.BackgroundColor = new Color(0.55f, 0.05f, 0.05f, 0.9f);
            closeButton.Outline.Enabled = true;
            closeButton.Label.Text = "Close";
            closeButton.OnMouseClick += CloseButton_OnMouseClick;
            NativePanel.Components.Add(closeButton);

            SetCursor();
        }

        void AddModRow(ThankYouMod mod, float y)
        {
            // Larger standalone mod name, with the clickable URL kept in its own blue box beside it.
            TextLabel nameLabel = new TextLabel();
            nameLabel.Text = mod.Name;
            nameLabel.Position = new Vector2(10, y + 1f);
            nameLabel.TextScale = 0.76f;
            nameLabel.TextColor = DaggerfallUI.DaggerfallDefaultTextColor;
            nameLabel.ShadowPosition = Vector2.zero;
            nameLabel.MaxWidth = 138;
            mainPanel.Components.Add(nameLabel);

            Button linkButton = new Button();
            linkButton.Position = new Vector2(152, y);
            linkButton.Size = new Vector2(144, 10.5f);
            linkButton.BackgroundColor = new Color(0.12f, 0.18f, 0.32f, 0.9f);
            linkButton.Outline.Enabled = true;
            linkButton.Label.Text = mod.Url.Replace("https://www.", string.Empty);
            linkButton.Label.TextColor = new Color(0.65f, 0.82f, 1f, 1f);
            linkButton.Label.TextScale = 0.44f;
            linkButton.ToolTipText = mod.Name + " by " + mod.Author + "\n" + mod.Url;
            string url = mod.Url;
            linkButton.OnMouseClick += (sender, position) => Application.OpenURL(url);
            mainPanel.Components.Add(linkButton);
        }

        void AddWrappedLabel(string text, float x, float y, int maxWidth, float scale, Color color)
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
            mainPanel.Components.Add(label);
        }

        public override void Update()
        {
            base.Update();

            if (!DaggerfallUI.Instance.DaggerfallSongPlayer.IsPlaying)
                DaggerfallUI.Instance.DaggerfallSongPlayer.Play(titleSongFile);

            if (dontShowAgain != null)
            {
                Vector2 size = dontShowAgain.Size;
                dontShowAgain.Position = new Vector2(
                    Mathf.Max(4f, mainPanel.InteriorWidth - size.x - 6f),
                    Mathf.Max(4f, mainPanel.InteriorHeight - size.y - 4f));
            }
        }

        void CloseButton_OnMouseClick(BaseScreenComponent sender, Vector2 position)
        {
            DaggerfallUnity.Settings.ShowThankYouScreen = !dontShowAgain.IsChecked;
            DaggerfallUnity.Settings.SaveSettings();

            SetCursor(true);
            StateManager.OnStateChange -= StateManager_OnStateChange;
            SceneControl.ContinueToMainMenu();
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
