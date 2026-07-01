using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace FlappyBirds
{
    public partial class Form1 : Form
    {
        private const float Gravity = 0.6f;
        private const float FlapStrength = -10.5f;
        private const int PipeWidth = 118;
        private const int PipeGap = 245;
        private const int PipeSpeed = 6;
        private const int PipeCapHeight = 44;
        private const int PipeCapOverhang = 12;
        private const int PipeSpawnTicks = 84;
        private const int GroundHeight = 72;

        private const int BirdX = 150;
        private const int BirdWidth = 126;
        private const int BirdHeight = 69;

        private static readonly GameTheme[] ThemeChoices = Enum.GetValues<GameTheme>();
        private static readonly BirdSkin[] SkinChoices = Enum.GetValues<BirdSkin>();

        private readonly List<Rectangle> pipes = new();
        private readonly Random rng = new();
        private readonly GameOptions options;
        private readonly Dictionary<BirdSkin, Bitmap> birdSkins;

        private readonly Font titleFont;
        private readonly Font headingFont;
        private readonly Font buttonFont;
        private readonly Font bodyFont;
        private readonly Font smallFont;
        private readonly Font scoreFont;

        private float birdY;
        private float birdVelocity;
        private float backgroundOffset;
        private int pipeSpawnCounter;
        private int score;
        private bool gameOver;
        private bool paused;
        private Screen currentScreen = Screen.MainMenu;
        private Point mousePosition = new(-1, -1);

        private enum Screen
        {
            MainMenu,
            ThemePicker,
            SkinPicker,
            Playing
        }

        private readonly record struct ThemePalette(
            Color SkyTop,
            Color SkyBottom,
            Color Ground,
            Color GroundDark,
            Color PipeDark,
            Color PipeMid,
            Color PipeLight,
            Color Accent,
            Color Panel,
            Color Cloud,
            Color Text);

        public Form1()
        {
            InitializeComponent();

            options = GameOptions.Load();
            birdSkins = LoadBirdSkins();

            titleFont = new Font("Segoe UI", 50, FontStyle.Bold, GraphicsUnit.Pixel);
            headingFont = new Font("Segoe UI", 28, FontStyle.Bold, GraphicsUnit.Pixel);
            buttonFont = new Font("Segoe UI", 18, FontStyle.Bold, GraphicsUnit.Pixel);
            bodyFont = new Font("Segoe UI", 16, FontStyle.Regular, GraphicsUnit.Pixel);
            smallFont = new Font("Segoe UI", 13, FontStyle.Bold, GraphicsUnit.Pixel);
            scoreFont = new Font("Segoe UI", 42, FontStyle.Bold, GraphicsUnit.Pixel);

            ResetGame();
            gameTimer.Start();
        }

        private Dictionary<BirdSkin, Bitmap> LoadBirdSkins()
        {
            string imagePath = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "images",
                "bird.png");

            using Image source = Image.FromFile(imagePath);
            return new Dictionary<BirdSkin, Bitmap>
            {
                [BirdSkin.Classic] = CreateBirdSkin(source, null),
                [BirdSkin.Ocean] = CreateBirdSkin(source, Color.FromArgb(59, 181, 231)),
                [BirdSkin.Rose] = CreateBirdSkin(source, Color.FromArgb(236, 92, 142)),
                [BirdSkin.Mint] = CreateBirdSkin(source, Color.FromArgb(80, 211, 156))
            };
        }

        private static Bitmap CreateBirdSkin(Image source, Color? bodyColor)
        {
            Bitmap result = new(source.Width, source.Height, PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(result))
            {
                graphics.DrawImageUnscaled(source, 0, 0);
            }

            if (bodyColor is null)
            {
                return result;
            }

            Color target = bodyColor.Value;
            for (int y = 0; y < result.Height; y++)
            {
                for (int x = 0; x < result.Width; x++)
                {
                    Color pixel = result.GetPixel(x, y);
                    if (pixel.A == 0 || !IsYellowBodyPixel(pixel))
                    {
                        continue;
                    }

                    float luminance =
                        (pixel.R * 0.299f + pixel.G * 0.587f + pixel.B * 0.114f) / 255f;
                    float shade = 0.48f + luminance * 0.68f;

                    int red = Math.Clamp((int)(target.R * shade), 0, 255);
                    int green = Math.Clamp((int)(target.G * shade), 0, 255);
                    int blue = Math.Clamp((int)(target.B * shade), 0, 255);
                    result.SetPixel(x, y, Color.FromArgb(pixel.A, red, green, blue));
                }
            }

            return result;
        }

        private static bool IsYellowBodyPixel(Color color)
        {
            return color.R > 145 &&
                   color.G > 78 &&
                   color.B < 125 &&
                   color.R >= color.G &&
                   color.G > color.B * 1.25f;
        }

        private void ResetGame()
        {
            int playAreaBottom = GetPlayAreaBottom();
            birdY = (playAreaBottom - BirdHeight) / 2f;
            birdVelocity = 0;
            pipes.Clear();
            pipeSpawnCounter = 0;
            score = 0;
            gameOver = false;
            paused = false;
            SpawnPipe(ClientSize.Width * 2 / 3);
        }

        private void BeginGame()
        {
            ResetGame();
            currentScreen = Screen.Playing;
            birdVelocity = FlapStrength * 0.72f;
            Invalidate();
        }

        private void ReturnToMenu()
        {
            currentScreen = Screen.MainMenu;
            paused = false;
            gameOver = false;
            Invalidate();
        }

        private int GetPlayAreaBottom()
        {
            return Math.Max(240, ClientSize.Height - GroundHeight);
        }

        private void GameTimer_Tick(object? sender, EventArgs e)
        {
            float scrollSpeed = currentScreen == Screen.Playing && !paused && !gameOver
                ? 0.75f
                : 0.22f;
            backgroundOffset = (backgroundOffset + scrollSpeed) %
                               Math.Max(1, ClientSize.Width + 280);

            if (currentScreen != Screen.Playing || paused || gameOver)
            {
                Invalidate();
                return;
            }

            birdVelocity += Gravity;
            birdY += birdVelocity;

            pipeSpawnCounter++;
            if (pipeSpawnCounter >= PipeSpawnTicks)
            {
                pipeSpawnCounter = 0;
                SpawnPipe(ClientSize.Width + PipeCapOverhang);
            }

            for (int i = 0; i < pipes.Count; i++)
            {
                Rectangle pipe = pipes[i];
                pipe.X -= PipeSpeed;
                pipes[i] = pipe;
            }

            pipes.RemoveAll(pipe => pipe.Right + PipeCapOverhang < 0);
            UpdateScoreAndCollisions();
            Invalidate();
        }

        private void SpawnPipe(int startX)
        {
            int playAreaBottom = GetPlayAreaBottom();
            int minTop = 70;
            int maxTop = playAreaBottom - PipeGap - 100;
            if (maxTop <= minTop)
            {
                return;
            }

            int gapTop = rng.Next(minTop, maxTop);
            pipes.Add(new Rectangle(startX, 0, PipeWidth, gapTop));
            pipes.Add(new Rectangle(
                startX,
                gapTop + PipeGap,
                PipeWidth,
                playAreaBottom - gapTop - PipeGap));
        }

        private void UpdateScoreAndCollisions()
        {
            Rectangle birdRect = GetBirdHitbox();
            int playAreaBottom = GetPlayAreaBottom();

            if (birdY < 0 || birdY + BirdHeight > playAreaBottom)
            {
                gameOver = true;
                return;
            }

            foreach (Rectangle pipe in pipes)
            {
                if (birdRect.IntersectsWith(pipe) ||
                    birdRect.IntersectsWith(GetPipeCapRectangle(pipe)))
                {
                    gameOver = true;
                    return;
                }
            }

            foreach (Rectangle pipe in pipes)
            {
                if (pipe.Y == 0 &&
                    pipe.Right < BirdX &&
                    pipe.Right >= BirdX - PipeSpeed)
                {
                    score++;
                }
            }
        }

        private Rectangle GetBirdHitbox()
        {
            const int horizontalInset = 18;
            const int verticalInset = 11;
            return new Rectangle(
                BirdX + horizontalInset,
                (int)birdY + verticalInset,
                BirdWidth - horizontalInset * 2,
                BirdHeight - verticalInset * 2);
        }

        private static Rectangle GetPipeCapRectangle(Rectangle pipe)
        {
            bool isTopPipe = pipe.Y == 0;
            int capY = isTopPipe ? pipe.Bottom - PipeCapHeight : pipe.Y;
            return new Rectangle(
                pipe.X - PipeCapOverhang,
                capY,
                pipe.Width + PipeCapOverhang * 2,
                Math.Min(PipeCapHeight, pipe.Height));
        }

        private void Flap()
        {
            if (currentScreen != Screen.Playing || paused)
            {
                return;
            }

            if (gameOver)
            {
                BeginGame();
                return;
            }

            birdVelocity = FlapStrength;
        }

        private void Form1_KeyDown(object? sender, KeyEventArgs e)
        {
            if (currentScreen == Screen.MainMenu)
            {
                if (e.KeyCode is Keys.Enter or Keys.Space)
                {
                    BeginGame();
                }
                else if (e.KeyCode == Keys.T)
                {
                    currentScreen = Screen.ThemePicker;
                }
                else if (e.KeyCode == Keys.B)
                {
                    currentScreen = Screen.SkinPicker;
                }

                Invalidate();
                return;
            }

            if (currentScreen == Screen.ThemePicker)
            {
                if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter)
                {
                    ReturnToMenu();
                }
                else if (e.KeyCode == Keys.Left)
                {
                    CycleTheme(-1);
                }
                else if (e.KeyCode == Keys.Right)
                {
                    CycleTheme(1);
                }

                return;
            }

            if (currentScreen == Screen.SkinPicker)
            {
                if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter)
                {
                    ReturnToMenu();
                }
                else if (e.KeyCode == Keys.Left)
                {
                    CycleSkin(-1);
                }
                else if (e.KeyCode == Keys.Right)
                {
                    CycleSkin(1);
                }

                return;
            }

            if (gameOver)
            {
                if (e.KeyCode is Keys.Enter or Keys.Space)
                {
                    BeginGame();
                }
                else if (e.KeyCode is Keys.M or Keys.Escape)
                {
                    ReturnToMenu();
                }

                return;
            }

            if (e.KeyCode is Keys.Escape or Keys.P)
            {
                paused = !paused;
                Invalidate();
                return;
            }

            if (paused)
            {
                if (e.KeyCode == Keys.M)
                {
                    ReturnToMenu();
                }
                else if (e.KeyCode is Keys.Enter or Keys.Space)
                {
                    paused = false;
                }

                return;
            }

            if (e.KeyCode is Keys.Space or Keys.Up or Keys.W)
            {
                Flap();
            }
        }

        private void CycleTheme(int direction)
        {
            int index = Array.IndexOf(ThemeChoices, options.Theme);
            index = (index + direction + ThemeChoices.Length) % ThemeChoices.Length;
            options.Theme = ThemeChoices[index];
            options.Save();
            Invalidate();
        }

        private void CycleSkin(int direction)
        {
            int index = Array.IndexOf(SkinChoices, options.BirdSkin);
            index = (index + direction + SkinChoices.Length) % SkinChoices.Length;
            options.BirdSkin = SkinChoices[index];
            options.Save();
            Invalidate();
        }

        private void Form1_MouseDown(object? sender, MouseEventArgs e)
        {
            if (currentScreen == Screen.MainMenu)
            {
                for (int i = 0; i < 4; i++)
                {
                    if (!GetMainMenuButton(i).Contains(e.Location))
                    {
                        continue;
                    }

                    switch (i)
                    {
                        case 0:
                            BeginGame();
                            break;
                        case 1:
                            currentScreen = Screen.ThemePicker;
                            break;
                        case 2:
                            currentScreen = Screen.SkinPicker;
                            break;
                        case 3:
                            Close();
                            break;
                    }

                    Invalidate();
                    return;
                }

                return;
            }

            if (currentScreen == Screen.ThemePicker)
            {
                if (GetBackButton().Contains(e.Location))
                {
                    ReturnToMenu();
                    return;
                }

                for (int i = 0; i < ThemeChoices.Length; i++)
                {
                    if (GetPickerCard(i, ThemeChoices.Length).Contains(e.Location))
                    {
                        options.Theme = ThemeChoices[i];
                        options.Save();
                        Invalidate();
                        return;
                    }
                }

                return;
            }

            if (currentScreen == Screen.SkinPicker)
            {
                if (GetBackButton().Contains(e.Location))
                {
                    ReturnToMenu();
                    return;
                }

                for (int i = 0; i < SkinChoices.Length; i++)
                {
                    if (GetPickerCard(i, SkinChoices.Length).Contains(e.Location))
                    {
                        options.BirdSkin = SkinChoices[i];
                        options.Save();
                        Invalidate();
                        return;
                    }
                }

                return;
            }

            if (gameOver || paused)
            {
                if (GetOverlayButton(0).Contains(e.Location))
                {
                    if (gameOver)
                    {
                        BeginGame();
                    }
                    else
                    {
                        paused = false;
                    }

                    Invalidate();
                }
                else if (GetOverlayButton(1).Contains(e.Location))
                {
                    ReturnToMenu();
                }

                return;
            }

            Flap();
        }

        private void Form1_MouseMove(object? sender, MouseEventArgs e)
        {
            mousePosition = e.Location;
        }

        private void Form1_MouseLeave(object? sender, EventArgs e)
        {
            mousePosition = new Point(-1, -1);
        }

        private void Form1_Paint(object? sender, PaintEventArgs e)
        {
            Graphics graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;

            DrawThemeBackground(graphics, options.Theme);

            switch (currentScreen)
            {
                case Screen.MainMenu:
                    DrawMainMenu(graphics);
                    break;
                case Screen.ThemePicker:
                    DrawThemePicker(graphics);
                    break;
                case Screen.SkinPicker:
                    DrawSkinPicker(graphics);
                    break;
                case Screen.Playing:
                    DrawGameplay(graphics);
                    break;
            }
        }

        private void DrawGameplay(Graphics graphics)
        {
            foreach (Rectangle pipe in pipes)
            {
                DrawPillar(graphics, pipe, pipe.Y == 0);
            }

            DrawBird(
                graphics,
                options.BirdSkin,
                new RectangleF(BirdX, birdY, BirdWidth, BirdHeight),
                Math.Clamp(birdVelocity * 3f, -18f, 58f));

            DrawTextCentered(graphics, score.ToString(), scoreFont, Color.White, 20);

            if (gameOver)
            {
                DrawGameOver(graphics);
            }
            else if (paused)
            {
                DrawPause(graphics);
            }
        }

        private void DrawMainMenu(Graphics graphics)
        {
            ThemePalette palette = GetPalette(options.Theme);
            Rectangle panel = new(
                ClientSize.Width / 2 - 250,
                46,
                500,
                ClientSize.Height - 92);
            DrawPanel(graphics, panel, palette.Panel);

            DrawTextCentered(graphics, "FLAPPY BIRDS", titleFont, palette.Text, 83);
            DrawTextCentered(
                graphics,
                "Choose your sky. Choose your bird.",
                bodyFont,
                Color.FromArgb(220, palette.Text),
                151);

            Bitmap preview = birdSkins[options.BirdSkin];
            DrawBirdImage(
                graphics,
                preview,
                new RectangleF(ClientSize.Width / 2f - 54, 188, 108, 59));

            string[] labels =
            {
                "PLAY",
                $"THEMES   ·   {GetThemeName(options.Theme).ToUpperInvariant()}",
                $"BIRD SKINS   ·   {GetSkinName(options.BirdSkin).ToUpperInvariant()}",
                "QUIT"
            };

            for (int i = 0; i < labels.Length; i++)
            {
                DrawButton(graphics, GetMainMenuButton(i), labels[i], false);
            }

            DrawTextCentered(
                graphics,
                "SPACE / CLICK TO FLAP   ·   P TO PAUSE",
                smallFont,
                Color.FromArgb(185, palette.Text),
                ClientSize.Height - 70);
        }

        private void DrawThemePicker(Graphics graphics)
        {
            ThemePalette palette = GetPalette(options.Theme);
            DrawButton(graphics, GetBackButton(), "BACK", false);
            DrawTextCentered(graphics, "CHOOSE A THEME", headingFont, palette.Text, 82);
            DrawTextCentered(
                graphics,
                "Click a world or use the left and right arrow keys.",
                bodyFont,
                Color.FromArgb(215, palette.Text),
                128);

            for (int i = 0; i < ThemeChoices.Length; i++)
            {
                GameTheme theme = ThemeChoices[i];
                Rectangle card = GetPickerCard(i, ThemeChoices.Length);
                bool selected = options.Theme == theme;
                DrawChoiceCard(graphics, card, selected);

                Rectangle preview = new(card.X + 14, card.Y + 14, card.Width - 28, 112);
                DrawThemePreview(graphics, preview, theme);
                DrawTextCenteredInRectangle(
                    graphics,
                    GetThemeName(theme).ToUpperInvariant(),
                    buttonFont,
                    palette.Text,
                    new Rectangle(card.X, card.Y + 139, card.Width, 32));

                if (selected)
                {
                    DrawTextCenteredInRectangle(
                        graphics,
                        "SELECTED",
                        smallFont,
                        palette.Accent,
                        new Rectangle(card.X, card.Bottom - 34, card.Width, 22));
                }
            }
        }

        private void DrawSkinPicker(Graphics graphics)
        {
            ThemePalette palette = GetPalette(options.Theme);
            DrawButton(graphics, GetBackButton(), "BACK", false);
            DrawTextCentered(graphics, "CHOOSE YOUR BIRD", headingFont, palette.Text, 82);
            DrawTextCentered(
                graphics,
                "Every skin keeps the same fair hitbox.",
                bodyFont,
                Color.FromArgb(215, palette.Text),
                128);

            for (int i = 0; i < SkinChoices.Length; i++)
            {
                BirdSkin skin = SkinChoices[i];
                Rectangle card = GetPickerCard(i, SkinChoices.Length);
                bool selected = options.BirdSkin == skin;
                DrawChoiceCard(graphics, card, selected);

                RectangleF preview = new(
                    card.X + card.Width / 2f - 58,
                    card.Y + 47,
                    116,
                    63);
                DrawBirdImage(graphics, birdSkins[skin], preview);

                DrawTextCenteredInRectangle(
                    graphics,
                    GetSkinName(skin).ToUpperInvariant(),
                    buttonFont,
                    palette.Text,
                    new Rectangle(card.X, card.Y + 139, card.Width, 32));

                if (selected)
                {
                    DrawTextCenteredInRectangle(
                        graphics,
                        "SELECTED",
                        smallFont,
                        palette.Accent,
                        new Rectangle(card.X, card.Bottom - 34, card.Width, 22));
                }
            }
        }

        private void DrawGameOver(Graphics graphics)
        {
            ThemePalette palette = GetPalette(options.Theme);
            DrawDimmer(graphics);

            Rectangle panel = new(
                ClientSize.Width / 2 - 285,
                ClientSize.Height / 2 - 145,
                570,
                290);
            DrawPanel(graphics, panel, palette.Panel);
            DrawTextCentered(graphics, "GAME OVER", headingFont, palette.Text, panel.Y + 40);
            DrawTextCentered(
                graphics,
                $"SCORE   {score}",
                buttonFont,
                palette.Accent,
                panel.Y + 92);
            DrawButton(graphics, GetOverlayButton(0), "PLAY AGAIN", true);
            DrawButton(graphics, GetOverlayButton(1), "MENU", false);
        }

        private void DrawPause(Graphics graphics)
        {
            ThemePalette palette = GetPalette(options.Theme);
            DrawDimmer(graphics);

            Rectangle panel = new(
                ClientSize.Width / 2 - 285,
                ClientSize.Height / 2 - 145,
                570,
                290);
            DrawPanel(graphics, panel, palette.Panel);
            DrawTextCentered(graphics, "PAUSED", headingFont, palette.Text, panel.Y + 52);
            DrawTextCentered(
                graphics,
                "Take a breath. The pipes can wait.",
                bodyFont,
                Color.FromArgb(215, palette.Text),
                panel.Y + 98);
            DrawButton(graphics, GetOverlayButton(0), "RESUME", true);
            DrawButton(graphics, GetOverlayButton(1), "MENU", false);
        }

        private void DrawThemeBackground(Graphics graphics, GameTheme theme)
        {
            ThemePalette palette = GetPalette(theme);
            int playAreaBottom = GetPlayAreaBottom();
            Rectangle skyRectangle = new(0, 0, ClientSize.Width, playAreaBottom);

            using (LinearGradientBrush skyBrush = new(
                       skyRectangle,
                       palette.SkyTop,
                       palette.SkyBottom,
                       LinearGradientMode.Vertical))
            {
                graphics.FillRectangle(skyBrush, skyRectangle);
            }

            DrawSkyDetails(graphics, theme, palette, playAreaBottom);

            using SolidBrush groundBrush = new(palette.Ground);
            using SolidBrush groundDarkBrush = new(palette.GroundDark);
            using SolidBrush accentBrush = new(palette.Accent);

            graphics.FillRectangle(
                groundBrush,
                0,
                playAreaBottom,
                ClientSize.Width,
                ClientSize.Height - playAreaBottom);
            graphics.FillRectangle(accentBrush, 0, playAreaBottom, ClientSize.Width, 11);
            graphics.FillRectangle(
                groundDarkBrush,
                0,
                playAreaBottom + 25,
                ClientSize.Width,
                ClientSize.Height - playAreaBottom - 25);

            int tileWidth = 34;
            int tileOffset = (int)(backgroundOffset * 2) % tileWidth;
            for (int x = -tileWidth - tileOffset; x < ClientSize.Width; x += tileWidth)
            {
                graphics.FillRectangle(
                    groundBrush,
                    x,
                    playAreaBottom + 31,
                    tileWidth / 2,
                    8);
            }
        }

        private void DrawSkyDetails(
            Graphics graphics,
            GameTheme theme,
            ThemePalette palette,
            int playAreaBottom)
        {
            if (theme == GameTheme.Midnight)
            {
                using SolidBrush starBrush = new(Color.FromArgb(215, palette.Text));
                (float X, float Y)[] stars =
                {
                    (0.08f, 0.14f), (0.17f, 0.28f), (0.28f, 0.10f),
                    (0.40f, 0.22f), (0.54f, 0.12f), (0.66f, 0.31f),
                    (0.77f, 0.16f), (0.89f, 0.27f), (0.95f, 0.09f)
                };

                foreach ((float x, float y) in stars)
                {
                    graphics.FillRectangle(
                        starBrush,
                        (int)(ClientSize.Width * x),
                        (int)(playAreaBottom * y),
                        4,
                        4);
                }

                using SolidBrush moonBrush = new(Color.FromArgb(241, 238, 196));
                graphics.FillEllipse(
                    moonBrush,
                    ClientSize.Width - 178,
                    68,
                    74,
                    74);
            }
            else
            {
                Color sunColor = theme == GameTheme.Sunset
                    ? Color.FromArgb(255, 211, 113)
                    : Color.FromArgb(255, 231, 112);
                int sunX = theme == GameTheme.Sunset
                    ? ClientSize.Width - 220
                    : ClientSize.Width - 165;
                int sunY = theme == GameTheme.Sunset ? 185 : 64;
                int sunSize = theme == GameTheme.Sunset ? 108 : 72;
                using SolidBrush sunBrush = new(sunColor);
                graphics.FillEllipse(sunBrush, sunX, sunY, sunSize, sunSize);
            }

            (int X, int Y, float Scale)[] clouds =
            {
                (70, 118, 0.9f),
                (390, 204, 0.7f),
                (720, 104, 1.1f),
                (1050, 232, 0.8f),
                (1390, 150, 0.95f)
            };

            int loopWidth = ClientSize.Width + 320;
            foreach ((int baseX, int y, float scale) in clouds)
            {
                int x = (int)(baseX - backgroundOffset);
                while (x < -180)
                {
                    x += loopWidth;
                }

                while (x > ClientSize.Width + 100)
                {
                    x -= loopWidth;
                }

                DrawPixelCloud(graphics, x, y, scale, palette.Cloud);
            }
        }

        private static void DrawPixelCloud(
            Graphics graphics,
            int x,
            int y,
            float scale,
            Color color)
        {
            int unit = Math.Max(5, (int)(10 * scale));
            using SolidBrush brush = new(color);
            graphics.FillRectangle(brush, x + unit, y + unit, unit * 6, unit * 2);
            graphics.FillRectangle(brush, x + unit * 2, y, unit * 2, unit * 3);
            graphics.FillRectangle(brush, x + unit * 4, y + unit / 2, unit * 2, unit * 3);
        }

        private static void DrawThemePreview(
            Graphics graphics,
            Rectangle rectangle,
            GameTheme theme)
        {
            ThemePalette palette = GetPalette(theme);
            using (GraphicsPath path = CreateRoundedRectangle(rectangle, 10))
            {
                graphics.SetClip(path);
                using LinearGradientBrush skyBrush = new(
                    rectangle,
                    palette.SkyTop,
                    palette.SkyBottom,
                    LinearGradientMode.Vertical);
                graphics.FillRectangle(skyBrush, rectangle);

                using SolidBrush accentBrush = new(palette.Accent);
                graphics.FillEllipse(
                    accentBrush,
                    rectangle.Right - 55,
                    rectangle.Y + 16,
                    30,
                    30);

                using SolidBrush groundBrush = new(palette.Ground);
                using SolidBrush groundDarkBrush = new(palette.GroundDark);
                graphics.FillRectangle(
                    groundBrush,
                    rectangle.X,
                    rectangle.Bottom - 29,
                    rectangle.Width,
                    29);
                graphics.FillRectangle(
                    groundDarkBrush,
                    rectangle.X,
                    rectangle.Bottom - 13,
                    rectangle.Width,
                    13);
                graphics.ResetClip();
            }
        }

        private void DrawPillar(Graphics graphics, Rectangle rectangle, bool flip)
        {
            if (!flip)
            {
                DrawPillarUpright(graphics, rectangle);
                return;
            }

            GraphicsState state = graphics.Save();
            graphics.TranslateTransform(
                rectangle.X + rectangle.Width / 2f,
                rectangle.Y + rectangle.Height / 2f);
            graphics.RotateTransform(180);
            DrawPillarUpright(
                graphics,
                new Rectangle(
                    -rectangle.Width / 2,
                    -rectangle.Height / 2,
                    rectangle.Width,
                    rectangle.Height));
            graphics.Restore(state);
        }

        private void DrawPillarUpright(Graphics graphics, Rectangle rectangle)
        {
            int capHeight = Math.Min(PipeCapHeight, rectangle.Height);
            Rectangle shaftRectangle = rectangle;
            Rectangle capRectangle = new(
                rectangle.X - PipeCapOverhang,
                rectangle.Y,
                rectangle.Width + PipeCapOverhang * 2,
                capHeight);

            FillPipeTube(graphics, shaftRectangle);
            FillPipeTube(graphics, capRectangle);

            ThemePalette palette = GetPalette(options.Theme);
            using Pen border = new(palette.PipeDark, 4);
            graphics.DrawRectangle(border, shaftRectangle);
            graphics.DrawRectangle(border, capRectangle);
        }

        private void FillPipeTube(Graphics graphics, Rectangle rectangle)
        {
            if (rectangle.Width <= 0 || rectangle.Height <= 0)
            {
                return;
            }

            ThemePalette palette = GetPalette(options.Theme);
            using LinearGradientBrush brush = new(
                rectangle,
                palette.PipeDark,
                palette.PipeDark,
                LinearGradientMode.Horizontal);
            brush.InterpolationColors = new ColorBlend
            {
                Colors = new[]
                {
                    palette.PipeDark,
                    palette.PipeLight,
                    palette.PipeMid,
                    palette.PipeDark
                },
                Positions = new[] { 0f, 0.22f, 0.58f, 1f }
            };
            graphics.FillRectangle(brush, rectangle);
        }

        private void DrawBird(
            Graphics graphics,
            BirdSkin skin,
            RectangleF destination,
            float rotation)
        {
            GraphicsState state = graphics.Save();
            graphics.TranslateTransform(
                destination.X + destination.Width / 2f,
                destination.Y + destination.Height / 2f);
            graphics.RotateTransform(rotation);
            DrawBirdImage(
                graphics,
                birdSkins[skin],
                new RectangleF(
                    -destination.Width / 2f,
                    -destination.Height / 2f,
                    destination.Width,
                    destination.Height));
            graphics.Restore(state);
        }

        private static void DrawBirdImage(
            Graphics graphics,
            Image image,
            RectangleF destination)
        {
            graphics.DrawImage(
                image,
                destination,
                new RectangleF(0, 0, image.Width, image.Height),
                GraphicsUnit.Pixel);
        }

        private void DrawButton(
            Graphics graphics,
            Rectangle rectangle,
            string text,
            bool emphasized)
        {
            ThemePalette palette = GetPalette(options.Theme);
            bool hovered = rectangle.Contains(mousePosition);
            bool active = hovered || emphasized;
            Color fillColor = active
                ? palette.Accent
                : Color.FromArgb(34, palette.Text);
            Color textColor = active
                ? Color.FromArgb(25, 35, 45)
                : palette.Text;
            Color borderColor = active
                ? palette.Accent
                : Color.FromArgb(105, palette.Text);

            using GraphicsPath path = CreateRoundedRectangle(rectangle, 10);
            using SolidBrush fillBrush = new(fillColor);
            using Pen borderPen = new(borderColor, 2);
            graphics.FillPath(fillBrush, path);
            graphics.DrawPath(borderPen, path);
            DrawTextCenteredInRectangle(
                graphics,
                text,
                buttonFont,
                textColor,
                rectangle);
        }

        private void DrawChoiceCard(Graphics graphics, Rectangle rectangle, bool selected)
        {
            ThemePalette palette = GetPalette(options.Theme);
            bool hovered = rectangle.Contains(mousePosition);
            Color borderColor = selected || hovered
                ? palette.Accent
                : Color.FromArgb(90, palette.Text);
            Color fillColor = hovered
                ? Color.FromArgb(225, palette.Panel)
                : palette.Panel;

            using GraphicsPath path = CreateRoundedRectangle(rectangle, 12);
            using SolidBrush fillBrush = new(fillColor);
            using Pen borderPen = new(borderColor, selected ? 4 : 2);
            graphics.FillPath(fillBrush, path);
            graphics.DrawPath(borderPen, path);
        }

        private static void DrawPanel(Graphics graphics, Rectangle rectangle, Color color)
        {
            using GraphicsPath path = CreateRoundedRectangle(rectangle, 14);
            using SolidBrush brush = new(color);
            graphics.FillPath(brush, path);
        }

        private void DrawDimmer(Graphics graphics)
        {
            using SolidBrush dimmer = new(Color.FromArgb(118, 4, 10, 18));
            graphics.FillRectangle(dimmer, ClientRectangle);
        }

        private static GraphicsPath CreateRoundedRectangle(Rectangle rectangle, int radius)
        {
            int diameter = radius * 2;
            GraphicsPath path = new();
            path.AddArc(rectangle.X, rectangle.Y, diameter, diameter, 180, 90);
            path.AddArc(rectangle.Right - diameter, rectangle.Y, diameter, diameter, 270, 90);
            path.AddArc(
                rectangle.Right - diameter,
                rectangle.Bottom - diameter,
                diameter,
                diameter,
                0,
                90);
            path.AddArc(
                rectangle.X,
                rectangle.Bottom - diameter,
                diameter,
                diameter,
                90,
                90);
            path.CloseFigure();
            return path;
        }

        private Rectangle GetMainMenuButton(int index)
        {
            const int width = 390;
            const int height = 52;
            const int gap = 12;
            int x = (ClientSize.Width - width) / 2;
            int firstY = ClientSize.Height / 2 - 27;
            return new Rectangle(x, firstY + index * (height + gap), width, height);
        }

        private Rectangle GetBackButton()
        {
            return new Rectangle(32, 30, 118, 46);
        }

        private Rectangle GetPickerCard(int index, int count)
        {
            const int cardWidth = 240;
            const int cardHeight = 220;
            const int gap = 18;
            int totalWidth = cardWidth * count + gap * (count - 1);
            int firstX = (ClientSize.Width - totalWidth) / 2;
            return new Rectangle(
                firstX + index * (cardWidth + gap),
                202,
                cardWidth,
                cardHeight);
        }

        private Rectangle GetOverlayButton(int index)
        {
            const int width = 205;
            const int height = 50;
            const int gap = 18;
            int totalWidth = width * 2 + gap;
            int firstX = (ClientSize.Width - totalWidth) / 2;
            return new Rectangle(
                firstX + index * (width + gap),
                ClientSize.Height / 2 + 62,
                width,
                height);
        }

        private static ThemePalette GetPalette(GameTheme theme)
        {
            return theme switch
            {
                GameTheme.Sunset => new ThemePalette(
                    Color.FromArgb(89, 60, 139),
                    Color.FromArgb(244, 151, 98),
                    Color.FromArgb(111, 72, 81),
                    Color.FromArgb(70, 43, 65),
                    Color.FromArgb(91, 54, 48),
                    Color.FromArgb(211, 101, 63),
                    Color.FromArgb(244, 169, 95),
                    Color.FromArgb(255, 218, 113),
                    Color.FromArgb(224, 47, 36, 68),
                    Color.FromArgb(232, 215, 205, 229),
                    Color.White),
                GameTheme.Midnight => new ThemePalette(
                    Color.FromArgb(7, 22, 52),
                    Color.FromArgb(27, 61, 105),
                    Color.FromArgb(30, 78, 68),
                    Color.FromArgb(18, 48, 49),
                    Color.FromArgb(22, 72, 58),
                    Color.FromArgb(57, 140, 102),
                    Color.FromArgb(113, 204, 155),
                    Color.FromArgb(177, 218, 255),
                    Color.FromArgb(228, 8, 24, 49),
                    Color.FromArgb(155, 178, 205, 226),
                    Color.FromArgb(237, 246, 255)),
                _ => new ThemePalette(
                    Color.FromArgb(38, 171, 235),
                    Color.FromArgb(151, 226, 245),
                    Color.FromArgb(91, 179, 67),
                    Color.FromArgb(48, 122, 62),
                    Color.FromArgb(38, 84, 35),
                    Color.FromArgb(91, 177, 68),
                    Color.FromArgb(158, 225, 91),
                    Color.FromArgb(255, 218, 72),
                    Color.FromArgb(220, 17, 51, 69),
                    Color.FromArgb(224, 255, 255, 255),
                    Color.White)
            };
        }

        private static string GetThemeName(GameTheme theme)
        {
            return theme switch
            {
                GameTheme.Day => "Bright Day",
                GameTheme.Sunset => "Sunset",
                GameTheme.Midnight => "Midnight",
                _ => theme.ToString()
            };
        }

        private static string GetSkinName(BirdSkin skin)
        {
            return skin switch
            {
                BirdSkin.Classic => "Classic",
                BirdSkin.Ocean => "Ocean",
                BirdSkin.Rose => "Rose",
                BirdSkin.Mint => "Mint",
                _ => skin.ToString()
            };
        }

        private static void DrawTextCentered(
            Graphics graphics,
            string text,
            Font font,
            Color color,
            int y)
        {
            SizeF size = graphics.MeasureString(text, font);
            float x = (graphics.VisibleClipBounds.Width - size.Width) / 2f;

            using SolidBrush shadowBrush = new(Color.FromArgb(105, 0, 0, 0));
            using SolidBrush textBrush = new(color);
            graphics.DrawString(text, font, shadowBrush, x + 2, y + 3);
            graphics.DrawString(text, font, textBrush, x, y);
        }

        private static void DrawTextCenteredInRectangle(
            Graphics graphics,
            string text,
            Font font,
            Color color,
            Rectangle rectangle)
        {
            SizeF size = graphics.MeasureString(text, font);
            float x = rectangle.X + (rectangle.Width - size.Width) / 2f;
            float y = rectangle.Y + (rectangle.Height - size.Height) / 2f;
            using SolidBrush brush = new(color);
            graphics.DrawString(text, font, brush, x, y);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            options.Save();
            foreach (Bitmap bitmap in birdSkins.Values)
            {
                bitmap.Dispose();
            }

            titleFont.Dispose();
            headingFont.Dispose();
            buttonFont.Dispose();
            bodyFont.Dispose();
            smallFont.Dispose();
            scoreFont.Dispose();
            base.OnFormClosed(e);
        }
    }
}
