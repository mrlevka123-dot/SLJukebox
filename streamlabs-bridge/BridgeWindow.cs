using System.Diagnostics;
using System.Drawing;
using System.Net.Http;
using System.Text.Json;
using System.Windows.Forms;

public sealed class BridgeWindow : Form
{
    private const string SourceUrl = "http://127.0.0.1:39023/?debug=1";
    private const string DashboardUrl = "http://127.0.0.1:39023/health";
    private const string HealthUrl = "http://127.0.0.1:39023/health.json";

    // Original dark creative-workspace styling, inspired by Magnific's spacious dark UI.
    private static readonly Color Page = Color.FromArgb(17, 15, 20);
    private static readonly Color Sidebar = Color.FromArgb(21, 19, 25);
    private static readonly Color Surface = Color.FromArgb(29, 26, 34);
    private static readonly Color SurfaceRaised = Color.FromArgb(36, 32, 42);
    private static readonly Color Line = Color.FromArgb(55, 49, 62);
    private static readonly Color MainText = Color.FromArgb(246, 242, 247);
    private static readonly Color MutedText = Color.FromArgb(169, 160, 174);
    private static readonly Color Accent = Color.FromArgb(238, 83, 164);
    private static readonly Color Violet = Color.FromArgb(131, 109, 232);
    private static readonly Color Good = Color.FromArgb(151, 218, 180);
    private static readonly Color Waiting = Color.FromArgb(232, 192, 137);
    private static readonly Color Bad = Color.FromArgb(239, 133, 151);

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(2) };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1800 };
    private bool _polling;
    private bool _bridgeFailed;
    private bool _streamerSafeMode = true;

    private readonly CheckBox _safeMode = new();
    private readonly Label _connectionValue = new();
    private readonly Label _connectionDetail = new();
    private readonly Label _audioValue = new();
    private readonly Label _audioDetail = new();
    private readonly Label _songValue = new();
    private readonly Label _songDetail = new();
    private readonly Label _footer = new();
    private readonly Label _error = new();
    private readonly Label _overall = new();

    public BridgeWindow()
    {
        Text = "Streamlabs Jukebox Bridge";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(800, 700);
        Size = new Size(1060, 790);
        BackColor = Page;
        ForeColor = MainText;
        Font = new Font("Segoe UI", 9F);
        AutoScaleMode = AutoScaleMode.Dpi;

        BuildLayout();
        _timer.Tick += async (_, _) => await RefreshStatusAsync();
        Shown += async (_, _) =>
        {
            _timer.Start();
            await RefreshStatusAsync();
        };
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Page,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        root.Controls.Add(BuildTopBar(), 0, 0);

        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Page,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.Controls.Add(body, 0, 1);
        body.Controls.Add(BuildSidebar(), 0, 0);
        body.Controls.Add(BuildWorkspace(), 1, 0);
    }

    private Control BuildTopBar()
    {
        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Page,
            Padding = new Padding(22, 10, 24, 10),
            Margin = new Padding(0)
        };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var identity = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Page,
            Margin = new Padding(0),
            Padding = new Padding(0),
            Anchor = AnchorStyles.Left
        };
        var mark = new Panel
        {
            Size = new Size(38, 38),
            BackColor = Accent,
            Margin = new Padding(0, 7, 12, 0)
        };
        var markText = new Label
        {
            Text = "SJ",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold),
            BackColor = Accent
        };
        mark.Controls.Add(markText);

        var titles = new Panel { Size = new Size(300, 50), BackColor = Page, Margin = new Padding(0, 1, 0, 0) };
        var brand = new Label
        {
            Text = "STREAMLABS JUKEBOX",
            Location = new Point(0, 2),
            AutoSize = true,
            ForeColor = MainText,
            Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold)
        };
        var subtitle = new Label
        {
            Text = "DESKTOP AUDIO BRIDGE",
            Location = new Point(0, 24),
            AutoSize = true,
            ForeColor = MutedText,
            Font = new Font("Segoe UI", 7.5F, FontStyle.Bold)
        };
        titles.Controls.AddRange(new Control[] { brand, subtitle });
        identity.Controls.Add(mark);
        identity.Controls.Add(titles);

        _safeMode.Text = "Streamer Safe Mode";
        _safeMode.Checked = true;
        _safeMode.AutoSize = true;
        _safeMode.ForeColor = Accent;
        _safeMode.BackColor = Page;
        _safeMode.Anchor = AnchorStyles.Right;
        _safeMode.Margin = new Padding(12, 14, 0, 0);
        _safeMode.CheckedChanged += (_, _) =>
        {
            _streamerSafeMode = _safeMode.Checked;
            _safeMode.ForeColor = _streamerSafeMode ? Accent : MutedText;
            _footer.Text = _streamerSafeMode
                ? "Safe Mode is on · private diagnostics hidden"
                : "Detailed diagnostics are visible";
        };

        bar.Controls.Add(identity, 0, 0);
        bar.Controls.Add(_safeMode, 1, 0);
        return bar;
    }

    private Control BuildSidebar()
    {
        var sidebar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Sidebar,
            Padding = new Padding(14, 22, 14, 16),
            Margin = new Padding(0)
        };
        sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 104));

        var section = new Label
        {
            Text = "WORKSPACE",
            Dock = DockStyle.Fill,
            ForeColor = MutedText,
            Font = new Font("Segoe UI", 7.5F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };
        sidebar.Controls.Add(section, 0, 0);

        var nav = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Sidebar,
            Padding = new Padding(0, 10, 0, 0),
            Margin = new Padding(0)
        };
        nav.Controls.Add(CreateNavButton("Overview", true, async () => await RefreshStatusAsync()));
        nav.Controls.Add(CreateNavButton("Browser source", false, () => OpenUrl(SourceUrl)));
        nav.Controls.Add(CreateNavButton("Health dashboard", false, () => OpenUrl(DashboardUrl)));
        sidebar.Controls.Add(nav, 0, 1);

        var localCard = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Surface,
            Padding = new Padding(11),
            Margin = new Padding(0)
        };
        var localDot = new Panel
        {
            BackColor = Good,
            Size = new Size(7, 7),
            Location = new Point(12, 15)
        };
        var localTitle = new Label
        {
            Text = "RUNNING LOCALLY",
            AutoSize = true,
            Location = new Point(26, 10),
            ForeColor = Good,
            Font = new Font("Segoe UI", 7.5F, FontStyle.Bold)
        };
        var localInfo = new Label
        {
            Text = "Audio stays on this PC.\nNo account login required.",
            AutoSize = false,
            Location = new Point(12, 34),
            Size = new Size(142, 43),
            ForeColor = MutedText,
            Font = new Font("Segoe UI", 8F)
        };
        localCard.Controls.AddRange(new Control[] { localDot, localTitle, localInfo });
        sidebar.Controls.Add(localCard, 0, 2);
        return sidebar;
    }

    private Button CreateNavButton(string text, bool selected, Action action)
    {
        var button = new Button
        {
            Text = text,
            Width = 160,
            Height = 40,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(12, 0, 0, 0),
            Margin = new Padding(0, 0, 0, 7),
            FlatStyle = FlatStyle.Flat,
            BackColor = selected ? SurfaceRaised : Sidebar,
            ForeColor = selected ? MainText : MutedText,
            Cursor = Cursors.Hand,
            Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold)
        };
        button.FlatAppearance.BorderSize = selected ? 1 : 0;
        button.FlatAppearance.BorderColor = Line;
        button.FlatAppearance.MouseOverBackColor = SurfaceRaised;
        button.FlatAppearance.MouseDownBackColor = Color.FromArgb(47, 39, 53);
        button.Click += (_, _) => action();
        return button;
    }

    private Control BuildWorkspace()
    {
        var workspace = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 6,
            BackColor = Page,
            Padding = new Padding(28, 22, 28, 18),
            Margin = new Padding(0)
        };
        workspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        workspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 122));
        workspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        workspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 164));
        workspace.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        workspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));

        workspace.Controls.Add(BuildPageHeading(), 0, 0);
        workspace.Controls.Add(BuildHero(), 0, 1);

        var statusHeading = new Label
        {
            Text = "LIVE STATUS",
            Dock = DockStyle.Fill,
            ForeColor = MutedText,
            Font = new Font("Segoe UI", 8F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };
        workspace.Controls.Add(statusHeading, 0, 2);
        workspace.Controls.Add(BuildStatusCards(), 0, 3);
        workspace.Controls.Add(BuildSetupPanel(), 0, 4);
        workspace.Controls.Add(BuildActionBar(), 0, 5);
        return workspace;
    }

    private Control BuildPageHeading()
    {
        var panel = new Panel { Dock = DockStyle.Fill, BackColor = Page };
        var title = new Label
        {
            Text = "Your audio workspace",
            AutoSize = true,
            Location = new Point(0, 0),
            ForeColor = MainText,
            Font = new Font("Segoe UI Semibold", 19F, FontStyle.Bold)
        };
        var subtitle = new Label
        {
            Text = "Manage your Geometry Dash music routing for Streamlabs.",
            AutoSize = true,
            Location = new Point(2, 38),
            ForeColor = MutedText,
            Font = new Font("Segoe UI", 8.5F)
        };
        panel.Controls.AddRange(new Control[] { title, subtitle });
        return panel;
    }

    private Control BuildHero()
    {
        var hero = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = SurfaceRaised,
            Padding = new Padding(18, 14, 18, 12),
            Margin = new Padding(0, 2, 0, 8)
        };
        hero.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 72));
        hero.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28));
        hero.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        hero.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var eyebrow = new Label
        {
            Text = "LOCAL AUDIO BRIDGE",
            Dock = DockStyle.Fill,
            ForeColor = Accent,
            Font = new Font("Segoe UI", 7.5F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };
        _overall.Text = "Checking connection…";
        _overall.ForeColor = Waiting;
        _overall.Dock = DockStyle.Fill;
        _overall.TextAlign = ContentAlignment.MiddleRight;
        _overall.Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold);
        _overall.AutoEllipsis = true;

        var heroTitle = new Label
        {
            Text = "Separate your game and stream audio.",
            Dock = DockStyle.Fill,
            ForeColor = MainText,
            Font = new Font("Segoe UI Semibold", 14F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };
        var heroDescription = new Label
        {
            Text = "The bridge sends your selected Jukebox track to a Streamlabs Browser Source.",
            Dock = DockStyle.Fill,
            ForeColor = MutedText,
            Font = new Font("Segoe UI", 8F),
            TextAlign = ContentAlignment.MiddleRight,
            AutoEllipsis = true
        };
        hero.Controls.Add(eyebrow, 0, 0);
        hero.Controls.Add(_overall, 1, 0);
        hero.Controls.Add(heroTitle, 0, 1);
        hero.Controls.Add(heroDescription, 1, 1);
        return hero;
    }

    private Control BuildStatusCards()
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Page,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        for (var i = 0; i < 3; i++)
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333F));

        grid.Controls.Add(CreateStatusCard("01  /  GAME", "Geometry Dash", _connectionValue, _connectionDetail), 0, 0);
        grid.Controls.Add(CreateStatusCard("02  /  AUDIO", "Capture", _audioValue, _audioDetail), 1, 0);
        grid.Controls.Add(CreateStatusCard("03  /  TRACK", "Replacement song", _songValue, _songDetail), 2, 0);
        return grid;
    }

    private Control CreateStatusCard(string eyebrowText, string titleText, Label value, Label detail)
    {
        var card = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = Surface,
            Padding = new Padding(12, 10, 12, 9),
            Margin = new Padding(0, 0, 10, 0),
            Cursor = Cursors.Hand
        };
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 29));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var eyebrow = new Label
        {
            Text = eyebrowText,
            Dock = DockStyle.Fill,
            ForeColor = Accent,
            Font = new Font("Segoe UI", 7F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };
        var title = new Label
        {
            Text = titleText,
            Dock = DockStyle.Fill,
            ForeColor = MutedText,
            Font = new Font("Segoe UI", 8F),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };
        value.Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold);
        value.ForeColor = MainText;
        value.Dock = DockStyle.Fill;
        value.AutoSize = false;
        value.AutoEllipsis = true;
        value.TextAlign = ContentAlignment.MiddleLeft;

        detail.Font = new Font("Segoe UI", 7.5F);
        detail.ForeColor = MutedText;
        detail.Dock = DockStyle.Fill;
        detail.AutoSize = false;
        detail.AutoEllipsis = true;
        detail.TextAlign = ContentAlignment.TopLeft;

        card.Controls.Add(eyebrow, 0, 0);
        card.Controls.Add(title, 0, 1);
        card.Controls.Add(value, 0, 2);
        card.Controls.Add(detail, 0, 3);

        void CopyStatus()
        {
            try
            {
                Clipboard.SetText($"{titleText}: {value.Text} — {detail.Text}");
                var tip = new ToolTip { ShowAlways = true };
                tip.SetToolTip(card, "Status copied");
                tip.Show("Status copied", card, card.Width / 2, card.Height / 2, 1100);
            }
            catch
            {
                // Clipboard may be unavailable in remote or restricted sessions.
            }
        }

        foreach (Control control in new Control[] { card, eyebrow, title, value, detail })
        {
            control.Cursor = Cursors.Hand;
            control.Click += (_, _) => CopyStatus();
        }
        card.MouseEnter += (_, _) => card.BackColor = SurfaceRaised;
        card.MouseLeave += (_, _) => card.BackColor = Surface;
        return card;
    }

    private Control BuildSetupPanel()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Page,
            Margin = new Padding(0, 10, 0, 0),
            Padding = new Padding(0, 7, 0, 0)
        };
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var heading = new Label
        {
            Text = "QUICK SETUP",
            Dock = DockStyle.Fill,
            ForeColor = MutedText,
            Font = new Font("Segoe UI", 8F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };
        var steps = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Page,
            Margin = new Padding(0)
        };
        for (var i = 0; i < 3; i++)
            steps.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333F));

        steps.Controls.Add(CreateStep("1", "Launch Geometry Dash", "Open the game with the Geode mod enabled."), 0, 0);
        steps.Controls.Add(CreateStep("2", "Choose a track", "Select a Streamlabs song in the Jukebox."), 1, 0);
        steps.Controls.Add(CreateStep("3", "Add Browser Source", "Use the source URL in Streamlabs Desktop."), 2, 0);

        _error.Text = "";
        _error.Dock = DockStyle.Fill;
        _error.ForeColor = Bad;
        _error.Font = new Font("Segoe UI", 8F);
        _error.AutoEllipsis = true;
        _error.Visible = false;

        panel.Controls.Add(heading, 0, 0);
        panel.Controls.Add(steps, 0, 1);
        panel.Controls.Add(_error, 0, 2);
        return panel;
    }

    private Control CreateStep(string number, string title, string description)
    {
        var wrap = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = Page,
            Margin = new Padding(0, 0, 12, 0),
            Padding = new Padding(0)
        };
        wrap.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28));
        wrap.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        wrap.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        wrap.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var numberLabel = new Label
        {
            Text = number,
            Dock = DockStyle.Fill,
            BackColor = SurfaceRaised,
            ForeColor = Accent,
            Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleCenter,
            Margin = new Padding(0, 1, 7, 0)
        };
        var titleLabel = new Label
        {
            Text = title,
            Dock = DockStyle.Fill,
            ForeColor = MainText,
            Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };
        var descriptionLabel = new Label
        {
            Text = description,
            Dock = DockStyle.Fill,
            ForeColor = MutedText,
            Font = new Font("Segoe UI", 7.5F),
            TextAlign = ContentAlignment.TopLeft,
            AutoEllipsis = true
        };
        wrap.Controls.Add(numberLabel, 0, 0);
        wrap.Controls.Add(titleLabel, 1, 0);
        wrap.Controls.Add(descriptionLabel, 1, 1);
        return wrap;
    }

    private Control BuildActionBar()
    {
        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Page,
            Padding = new Padding(0, 8, 0, 0),
            Margin = new Padding(0)
        };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _footer.Text = "Safe Mode is on · private diagnostics hidden";
        _footer.Dock = DockStyle.Fill;
        _footer.ForeColor = MutedText;
        _footer.Font = new Font("Segoe UI", 7.5F);
        _footer.TextAlign = ContentAlignment.MiddleLeft;
        _footer.AutoEllipsis = true;

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Page,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        actions.Controls.Add(CreateButton("Open Browser Source", () => OpenUrl(SourceUrl), true));
        actions.Controls.Add(CreateButton("Health page", () => OpenUrl(DashboardUrl), false));
        actions.Controls.Add(CreateButton("Copy URL", CopySourceUrl, false));

        bar.Controls.Add(_footer, 0, 0);
        bar.Controls.Add(actions, 1, 0);
        return bar;
    }

    private static Button CreateButton(string text, Action action, bool primary)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            Height = 34,
            Padding = new Padding(11, 0, 11, 0),
            Margin = new Padding(0, 0, 8, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Violet : Surface,
            ForeColor = MainText,
            Cursor = Cursors.Hand,
            Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold)
        };
        button.FlatAppearance.BorderSize = primary ? 0 : 1;
        button.FlatAppearance.BorderColor = Line;
        button.FlatAppearance.MouseOverBackColor = primary
            ? Color.FromArgb(151, 130, 244) : SurfaceRaised;
        button.FlatAppearance.MouseDownBackColor = primary
            ? Color.FromArgb(100, 82, 195) : Color.FromArgb(25, 22, 29);
        button.Click += (_, _) => action();
        return button;
    }

    private async Task RefreshStatusAsync()
    {
        if (_polling || _bridgeFailed || IsDisposed) return;
        _polling = true;
        try
        {
            using var response = await _http.GetAsync(HealthUrl);
            response.EnsureSuccessStatusCode();
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = document.RootElement;

            var connected = GetBool(root, "connected");
            var audioSeen = GetBool(root, "audioSeen");
            var captureEnabled = GetBool(root, "captureEnabled");
            var keyPresent = GetBool(root, "linkKeyPresent");

            _connectionValue.Text = connected ? "Connected" : "Not connected";
            _connectionValue.ForeColor = connected ? Good : Waiting;
            _connectionDetail.Text = keyPresent
                ? "The Geode mod has supplied its local link key."
                : "Waiting for the Geode mod's local link key.";

            _audioValue.Text = !captureEnabled ? "Capture off" : audioSeen ? "Audio detected" : "Waiting for audio";
            _audioValue.ForeColor = !captureEnabled ? Waiting : audioSeen ? Good : Waiting;
            _audioDetail.Text = !captureEnabled
                ? "Turn on Streamlabs audio in the mod settings."
                : audioSeen ? "Geometry Dash audio is reaching the bridge." : "Start or resume a level to test it.";

            var track = SelectTrack(root);
            if (track is null)
            {
                _songValue.Text = "No song yet";
                _songDetail.Text = "Choose a Streamlabs song in Jukebox.";
                _songValue.ForeColor = MutedText;
            }
            else
            {
                var name = GetString(track.Value, "name", "Selected song");
                var exists = GetBool(track.Value, "fileExists");
                var playing = GetBool(track.Value, "playing");
                _songValue.Text = name.Length > 23 ? name[..20] + "…" : name;
                _songValue.ForeColor = exists && playing ? Good : Waiting;
                _songDetail.Text = !exists
                    ? "Waiting for the replacement audio file."
                    : playing ? "Audio file found · playing." : "Audio file found · not playing.";
            }

            var voicePackets = GetLong(root, "voicePacketsReceived");
            _overall.Text = connected && keyPresent ? "Connection looks good" : "Waiting for Geometry Dash";
            _overall.ForeColor = connected && keyPresent ? Good : Waiting;
            _footer.Text = _streamerSafeMode
                ? "Safe Mode is on · private diagnostics hidden"
                : $"Packets received: {voicePackets:N0}";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _overall.Text = "Starting local service…";
            _overall.ForeColor = Waiting;
            _connectionValue.Text = "Starting…";
            _connectionValue.ForeColor = Waiting;
            _connectionDetail.Text = "Waiting for the local web service.";
            _audioValue.Text = "Not available";
            _audioValue.ForeColor = MutedText;
            _audioDetail.Text = "Audio status will appear when the bridge is ready.";
            _songValue.Text = "Not available";
            _songValue.ForeColor = MutedText;
            _songDetail.Text = "Song information will appear here.";
            _footer.Text = "Waiting for StreamlabsBridge to finish starting…";
        }
        finally
        {
            _polling = false;
        }
    }

    private static JsonElement? SelectTrack(JsonElement root)
    {
        if (!root.TryGetProperty("songTracks", out var tracks) || tracks.ValueKind != JsonValueKind.Array)
            return null;
        JsonElement? first = null;
        foreach (var track in tracks.EnumerateArray())
        {
            first ??= track;
            if (GetBool(track, "playing")) return track;
        }
        return first;
    }

    private static bool GetBool(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) &&
        (value.ValueKind == JsonValueKind.True || value.ValueKind == JsonValueKind.False) &&
        value.GetBoolean();

    private static long GetLong(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.TryGetInt64(out var number) ? number : 0;

    private static string GetString(JsonElement element, string property, string fallback) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? fallback
            : fallback;

    public void ShowBridgeError(Exception exception)
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action(() => ShowBridgeError(exception))); } catch { }
            return;
        }

        _bridgeFailed = true;
        _overall.Text = "Bridge could not start";
        _overall.ForeColor = Bad;
        _connectionValue.Text = "Not running";
        _connectionValue.ForeColor = Bad;
        _connectionDetail.Text = "A required local port may already be in use.";
        _audioValue.Text = "Unavailable";
        _audioValue.ForeColor = MutedText;
        _audioDetail.Text = "Close any other StreamlabsBridge window.";
        _songValue.Text = "Unavailable";
        _songValue.ForeColor = MutedText;
        _songDetail.Text = "Then start this app again.";
        _error.Text = _streamerSafeMode
            ? "The bridge could not start. Check that another copy is not already running."
            : exception.Message;
        _error.Visible = true;
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Could not open link", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static void CopySourceUrl()
    {
        try
        {
            Clipboard.SetText(SourceUrl);
            MessageBox.Show("The Browser Source URL has been copied.", "Copied", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Could not copy URL", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _timer.Stop();
        _http.Dispose();
        base.OnFormClosing(e);
    }
}