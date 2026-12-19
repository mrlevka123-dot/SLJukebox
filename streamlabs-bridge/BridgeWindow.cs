using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Net.Http;
using System.Text.Json;
using System.Windows.Forms;

public sealed class BridgeWindow : Form
{
    private const string SourceUrl = "http://127.0.0.1:39023/?debug=1";
    private const string DashboardUrl = "http://127.0.0.1:39023/health";
    private const string HealthUrl = "http://127.0.0.1:39023/health.json";

    private static readonly Color Canvas = Color.FromArgb(6, 8, 18);
    private static readonly Color SidebarColor = Color.FromArgb(9, 13, 27);
    private static readonly Color GlassInset = Color.FromArgb(15, 22, 43);
    private static readonly Color GlassLine = Color.FromArgb(55, 75, 125);
    private static readonly Color MainText = Color.FromArgb(245, 247, 255);
    private static readonly Color MutedText = Color.FromArgb(153, 169, 205);
    private static readonly Color Accent = Color.FromArgb(129, 145, 255);
    private static readonly Color Cyan = Color.FromArgb(75, 215, 235);
    private static readonly Color Violet = Color.FromArgb(174, 105, 255);
    private static readonly Color ElectricBlue = Color.FromArgb(92, 126, 255);
    private static readonly Color Magenta = Color.FromArgb(237, 86, 190);
    private static readonly Color Good = Color.FromArgb(105, 224, 172);
    private static readonly Color Waiting = Color.FromArgb(255, 195, 106);
    private static readonly Color Bad = Color.FromArgb(255, 101, 135);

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
        MinimumSize = new Size(860, 600);
        Size = new Size(980, 680);
        BackColor = Canvas;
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
        var canvas = new GlowCanvas { Dock = DockStyle.Fill };
        Controls.Add(canvas);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        canvas.Controls.Add(root);

        root.Controls.Add(BuildTopBar(), 0, 0);

        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(18, 5, 18, 14)
        };
        root.Controls.Add(body, 0, 1);
        body.Controls.Add(BuildWorkspace(), 0, 0);
    }

    private Control BuildTopBar()
    {
        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 1,
            BackColor = Color.Transparent,
            Padding = new Padding(20, 7, 24, 7),
            Margin = new Padding(0)
        };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var identity = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };

        var mark = new GlassPanel(Violet)
        {
            Size = new Size(40, 40),
            Margin = new Padding(0, 3, 10, 0),
            Padding = new Padding(0)
        };
        mark.Controls.Add(new Label
        {
            Text = "SJ",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold),
            BackColor = Color.Transparent
        });

        var titles = new TableLayoutPanel
        {
            Size = new Size(300, 44),
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 1, 0, 0)
        };
        titles.RowStyles.Add(new RowStyle(SizeType.Percent, 56));
        titles.RowStyles.Add(new RowStyle(SizeType.Percent, 44));
        titles.Controls.Add(new Label
        {
            Text = "JUKEBOX BRIDGE",
            Dock = DockStyle.Fill,
            ForeColor = MainText,
            Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold),
            TextAlign = ContentAlignment.BottomLeft
        }, 0, 0);
        titles.Controls.Add(new Label
        {
            Text = "LOCAL AUDIO ROUTING",
            Dock = DockStyle.Fill,
            ForeColor = MutedText,
            Font = new Font("Segoe UI", 7.5F, FontStyle.Bold),
            TextAlign = ContentAlignment.TopLeft
        }, 0, 1);
        identity.Controls.Add(mark);
        identity.Controls.Add(titles);

        bar.Controls.Add(identity, 0, 0);
        return bar;
    }

    private Control BuildSidebar()
    {
        var shell = new GlassPanel(ElectricBlue)
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(13, 17, 13, 13),
            Margin = new Padding(0, 0, 12, 0)
        };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 27));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));

        layout.Controls.Add(new Label
        {
            Text = "BRIDGE",
            Dock = DockStyle.Fill,
            ForeColor = MutedText,
            Font = new Font("Segoe UI", 7.5F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 0);

        var nav = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 10, 0, 0),
            Margin = new Padding(0)
        };
        nav.Controls.Add(CreateNavButton("Refresh status", true, async () => await RefreshStatusAsync()));
        layout.Controls.Add(nav, 0, 1);

        var local = new GlassPanel(Good)
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(9, 8, 9, 7),
            Margin = new Padding(0)
        };
        var localLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent
        };
        localLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        localLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var localTitle = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
        localTitle.Controls.Add(new Panel
        {
            BackColor = Good,
            Size = new Size(7, 7),
            Margin = new Padding(0, 7, 7, 0)
        });
        localTitle.Controls.Add(new Label
        {
            Text = "LOCAL ONLY",
            AutoSize = true,
            ForeColor = Good,
            Font = new Font("Segoe UI", 7.2F, FontStyle.Bold),
            Margin = new Padding(0, 3, 0, 0)
        });
        localLayout.Controls.Add(localTitle, 0, 0);
        localLayout.Controls.Add(new Label
        {
            Text = "Runs on this PC.\nNo account login.",
            Dock = DockStyle.Fill,
            ForeColor = MutedText,
            Font = new Font("Segoe UI", 7.8F),
            TextAlign = ContentAlignment.TopLeft
        }, 0, 1);
        local.Controls.Add(localLayout);
        layout.Controls.Add(local, 0, 2);
        shell.Controls.Add(layout);
        return shell;
    }

    private Button CreateNavButton(string text, bool selected, Action action)
    {
        var button = new Button
        {
            Text = text,
            Width = 158,
            Height = 40,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(12, 0, 0, 0),
            Margin = new Padding(0, 0, 0, 8),
            FlatStyle = FlatStyle.Flat,
            BackColor = selected ? Color.FromArgb(24, 31, 69) : SidebarColor,
            ForeColor = selected ? MainText : MutedText,
            Cursor = Cursors.Hand,
            Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold)
        };
        button.FlatAppearance.BorderSize = selected ? 1 : 0;
        button.FlatAppearance.BorderColor = selected ? ElectricBlue : GlassLine;
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(29, 34, 75);
        button.FlatAppearance.MouseDownBackColor = Color.FromArgb(42, 39, 105);
        button.Click += (_, _) => action();
        return button;
    }

    private Control BuildWorkspace()
    {
        var workspace = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            BackColor = Color.Transparent,
            Padding = new Padding(8, 2, 2, 0),
            Margin = new Padding(0),
            AutoScroll = true
        };
        workspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        workspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 166));
        workspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 100));
        workspace.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        workspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));

        workspace.Controls.Add(BuildPageHeading(), 0, 0);
        workspace.Controls.Add(BuildStatusCards(), 0, 1);
        workspace.Controls.Add(BuildSetupPanel(), 0, 2);
        workspace.Controls.Add(new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent }, 0, 3);
        workspace.Controls.Add(BuildActionBar(), 0, 4);
        return workspace;
    }

    private Control BuildPageHeading()
    {
        var heading = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(1, 0, 0, 3)
        };
        heading.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
        heading.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
        heading.Controls.Add(new Label
        {
            Text = "Bridge status",
            Dock = DockStyle.Fill,
            ForeColor = MainText,
            Font = new Font("Segoe UI Semibold", 17F, FontStyle.Bold),
            TextAlign = ContentAlignment.BottomLeft
        }, 0, 0);
        heading.Controls.Add(new Label
        {
            Text = "Live connection and audio routing.",
            Dock = DockStyle.Fill,
            ForeColor = MutedText,
            Font = new Font("Segoe UI", 8F),
            TextAlign = ContentAlignment.TopLeft
        }, 0, 1);
        return heading;
    }

    private Control BuildStatusCards()
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        for (var i = 0; i < 3; i++)
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333F));

        grid.Controls.Add(CreateStatusCard("01  /  GAME", "Geometry Dash", _connectionValue, _connectionDetail, ElectricBlue), 0, 0);
        grid.Controls.Add(CreateStatusCard("02  /  AUDIO", "Capture", _audioValue, _audioDetail, Cyan), 1, 0);
        grid.Controls.Add(CreateStatusCard("03  /  TRACK", "Replacement song", _songValue, _songDetail, Magenta), 2, 0);
        return grid;
    }

    private Control CreateStatusCard(string eyebrowText, string titleText, Label value, Label detail, Color cardAccent)
    {
        var card = new GlassPanel(cardAccent)
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(11, 10, 11, 9),
            Margin = new Padding(0, 0, 9, 0),
            Cursor = Cursors.Hand
        };
        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 19));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        content.Controls.Add(new Label
        {
            Text = eyebrowText,
            Dock = DockStyle.Fill,
            ForeColor = cardAccent,
            Font = new Font("Segoe UI", 7F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 0);
        content.Controls.Add(new Label
        {
            Text = titleText,
            Dock = DockStyle.Fill,
            ForeColor = MutedText,
            Font = new Font("Segoe UI", 8F),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        }, 0, 1);

        value.Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold);
        value.ForeColor = MainText;
        value.Dock = DockStyle.Fill;
        value.AutoSize = false;
        value.AutoEllipsis = true;
        value.TextAlign = ContentAlignment.MiddleLeft;
        content.Controls.Add(value, 0, 2);

        detail.Font = new Font("Segoe UI", 7.5F);
        detail.ForeColor = MutedText;
        detail.Dock = DockStyle.Fill;
        detail.AutoSize = false;
        detail.AutoEllipsis = true;
        detail.TextAlign = ContentAlignment.TopLeft;
        content.Controls.Add(detail, 0, 3);

        card.Controls.Add(content);
        void CopyStatus()
        {
            try
            {
                Clipboard.SetText($"{titleText}: {value.Text} — {detail.Text}");
                var tip = new ToolTip { ShowAlways = true };
                tip.Show("Status copied", card, Math.Max(0, card.Width / 2), Math.Max(0, card.Height / 2), 1100);
            }
            catch { }
        }
        foreach (Control control in new Control[] { card, content, value, detail })
        {
            control.Cursor = Cursors.Hand;
            control.Click += (_, _) => CopyStatus();
        }
        card.MouseEnter += (_, _) => card.GlowColor = ControlPaint.Light(cardAccent, 0.15f);
        card.MouseLeave += (_, _) => card.GlowColor = cardAccent;
        return card;
    }

    private Control BuildSetupPanel()
    {
        var panel = new GlassPanel(Violet)
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12, 6, 12, 6),
            Margin = new Padding(0, 3, 0, 2)
        };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(new Label
        {
            Text = "SETUP",
            Dock = DockStyle.Fill,
            ForeColor = MutedText,
            Font = new Font("Segoe UI", 8F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 0);

        var steps = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
        for (var i = 0; i < 3; i++)
            steps.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333F));
        steps.Controls.Add(CreateStep("1", "Start Geometry Dash", "Geode mod enabled."), 0, 0);
        steps.Controls.Add(CreateStep("2", "Select a track", "Choose it in Jukebox."), 1, 0);
        steps.Controls.Add(CreateStep("3", "Add Browser Source", "Use the local URL."), 2, 0);
        layout.Controls.Add(steps, 0, 1);

        _error.Text = "";
        _error.Visible = false;
        _error.ForeColor = Bad;
        _error.Dock = DockStyle.Bottom;
        _error.Height = 22;
        _error.Font = new Font("Segoe UI", 8F);
        _error.AutoEllipsis = true;
        panel.Controls.Add(layout);
        panel.Controls.Add(_error);
        return panel;
    }

    private Control CreateStep(string number, string title, string description)
    {
        var wrap = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 10, 0),
            Padding = new Padding(0)
        };
        wrap.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 30));
        wrap.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        wrap.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        wrap.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        wrap.Controls.Add(new Label
        {
            Text = number,
            Dock = DockStyle.Fill,
            BackColor = GlassInset,
            ForeColor = Accent,
            Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleCenter,
            Margin = new Padding(0, 1, 7, 0)
        }, 0, 0);
        wrap.Controls.Add(new Label
        {
            Text = title,
            Dock = DockStyle.Fill,
            ForeColor = MainText,
            Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        }, 1, 0);
        wrap.Controls.Add(new Label
        {
            Text = description,
            Dock = DockStyle.Fill,
            ForeColor = MutedText,
            Font = new Font("Segoe UI", 7.5F),
            TextAlign = ContentAlignment.TopLeft,
            AutoEllipsis = true
        }, 1, 1);
        return wrap;
    }

    private Control BuildActionBar()
    {
        var panel = new GlassPanel(Violet)
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(11, 6, 11, 6),
            Margin = new Padding(0, 4, 0, 0)
        };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _safeMode.Text = "Streamer Safe Mode";
        _safeMode.Checked = true;
        _safeMode.AutoSize = false;
        _safeMode.Size = new Size(154, 23);
        _safeMode.MinimumSize = new Size(154, 23);
        _safeMode.ForeColor = Cyan;
        _safeMode.BackColor = Color.Transparent;
        _safeMode.Cursor = Cursors.Hand;
        _safeMode.Margin = new Padding(0, 0, 12, 0);
        _safeMode.Padding = new Padding(0);
        _safeMode.AccessibleName = "Streamer Safe Mode";
        _safeMode.AccessibleDescription = "Hides private diagnostic details from the bridge interface.";
        var safeTip = new ToolTip();
        safeTip.SetToolTip(_safeMode, "Hides detailed diagnostics and error information.");
        _safeMode.CheckedChanged += (_, _) =>
        {
            _streamerSafeMode = _safeMode.Checked;
            _safeMode.ForeColor = _streamerSafeMode ? Cyan : MutedText;
            _footer.Text = _streamerSafeMode ? "Private diagnostics hidden" : "Diagnostics visible";
        };

        _footer.Text = "Private diagnostics hidden";
        _footer.Dock = DockStyle.None;
        _footer.AutoSize = false;
        _footer.Width = 280;
        _footer.Height = 22;
        _footer.ForeColor = MutedText;
        _footer.Font = new Font("Segoe UI", 7.5F);
        _footer.TextAlign = ContentAlignment.MiddleLeft;
        _footer.AutoEllipsis = true;
        _footer.Margin = new Padding(0);

        var modeRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0),
            AutoScroll = false
        };
        modeRow.Controls.Add(_safeMode);
        modeRow.Controls.Add(_footer);

        var actions = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        for (var i = 0; i < 3; i++)
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333F));
        actions.Controls.Add(CreateButton("Browser Source", () => OpenUrl(SourceUrl), true), 0, 0);
        actions.Controls.Add(CreateButton("Health Dashboard", () => OpenUrl(DashboardUrl), false), 1, 0);
        actions.Controls.Add(CreateButton("Copy URL", CopySourceUrl, false), 2, 0);

        layout.Controls.Add(modeRow, 0, 0);
        layout.Controls.Add(actions, 0, 1);
        panel.Controls.Add(layout);
        return panel;
    }

    private static Button CreateButton(string text, Action action, bool primary)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = false,
            Dock = DockStyle.Fill,
            Height = 34,
            MinimumSize = new Size(0, 34),
            Padding = new Padding(4, 0, 4, 0),
            Margin = new Padding(0, 0, 7, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Color.FromArgb(39, 43, 112) : GlassInset,
            ForeColor = MainText,
            Cursor = Cursors.Hand,
            Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold)
        };
        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.BorderColor = primary ? ElectricBlue : GlassLine;
        button.FlatAppearance.MouseOverBackColor = primary
            ? Color.FromArgb(59, 61, 160) : Color.FromArgb(25, 34, 62);
        button.FlatAppearance.MouseDownBackColor = Color.FromArgb(34, 36, 103);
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
            _connectionDetail.Text = keyPresent ? "Geode mod connected." : "Waiting for Geode.";

            _audioValue.Text = !captureEnabled ? "Capture off" : audioSeen ? "Audio detected" : "Waiting for audio";
            _audioValue.ForeColor = !captureEnabled ? Waiting : audioSeen ? Good : Waiting;
            _audioDetail.Text = !captureEnabled
                ? "Enable capture in mod settings."
                : audioSeen ? "Audio received." : "Start or resume a level.";

            var track = SelectTrack(root);
            if (track is null)
            {
                _songValue.Text = "No song yet";
                _songDetail.Text = "No replacement selected.";
                _songValue.ForeColor = MutedText;
            }
            else
            {
                var name = GetString(track.Value, "name", "Selected song");
                var exists = GetBool(track.Value, "fileExists");
                var playing = GetBool(track.Value, "playing");
                _songValue.Text = name.Length > 22 ? name[..19] + "…" : name;
                _songValue.ForeColor = exists && playing ? Good : Waiting;
                _songDetail.Text = !exists
                    ? "Replacement file unavailable."
                    : playing ? "File ready · playing." : "File ready · paused.";
            }

            var voicePackets = GetLong(root, "voicePacketsReceived");
            _overall.Text = connected && keyPresent ? "Connected" : "Waiting for Geometry Dash";
            _overall.ForeColor = connected && keyPresent ? Good : Waiting;
            _footer.Text = _streamerSafeMode
                ? "Private diagnostics hidden"
                : $"Diagnostics visible · packets: {voicePackets:N0}";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _overall.Text = "Starting local service…";
            _overall.ForeColor = Waiting;
            _connectionValue.Text = "Starting…";
            _connectionValue.ForeColor = Waiting;
            _connectionDetail.Text = "Waiting for local service.";
            _audioValue.Text = "Not available";
            _audioValue.ForeColor = MutedText;
            _audioDetail.Text = "Waiting for audio.";
            _songValue.Text = "Not available";
            _songValue.ForeColor = MutedText;
            _songDetail.Text = "No track data.";
            _footer.Text = "Waiting for bridge…";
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
            ? "Bridge failed to start. Close any other copy and retry."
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

internal sealed class GlowCanvas : Panel
{
    public GlowCanvas()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Color.FromArgb(5, 7, 16);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var rect = ClientRectangle;
        if (rect.Width <= 0 || rect.Height <= 0) return;
        e.Graphics.SmoothingMode = SmoothingMode.HighQuality;

        using var baseGradient = new LinearGradientBrush(
            rect,
            Color.FromArgb(255, 7, 10, 23),
            Color.FromArgb(255, 3, 5, 13),
            42f);
        e.Graphics.FillRectangle(baseGradient, rect);

        // A restrained pair of soft background accents; panels remain flat.
        PaintGlow(e.Graphics, new Rectangle(-Width / 6, -Height / 4, Width / 2, Height / 2),
            Color.FromArgb(42, 48, 62, 210));
        PaintGlow(e.Graphics, new Rectangle(Width * 2 / 3, Height / 4, Width / 2, Height / 2),
            Color.FromArgb(30, 120, 35, 185));
    }

    private static void PaintGlow(Graphics graphics, Rectangle bounds, Color center)
    {
        if (bounds.Width < 2 || bounds.Height < 2) return;
        using var path = new GraphicsPath();
        path.AddEllipse(bounds);
        using var glow = new PathGradientBrush(path)
        {
            CenterColor = center,
            SurroundColors = new[] { Color.FromArgb(0, center.R, center.G, center.B) }
        };
        graphics.FillPath(glow, path);
    }
}

internal sealed class GlassPanel : Panel
{
    private Color _glowColor;
    private Region? _roundedRegion;

    public Color GlowColor
    {
        get => _glowColor;
        set { _glowColor = value; Invalidate(); }
    }

    public GlassPanel(Color glowColor)
    {
        _glowColor = glowColor;
        DoubleBuffered = true;
        BackColor = Color.FromArgb(8, 11, 21);
        ResizeRedraw = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateRoundedRegion();
    }

    private void UpdateRoundedRegion()
    {
        if (ClientSize.Width < 2 || ClientSize.Height < 2) return;

        // Clip the actual child-window region to the same rounded path as the fill.
        // Without this, WinForms leaves square/triangular background fragments in
        // the corners where the parent canvas should show through.
        using var path = Rounded(new Rectangle(0, 0, ClientSize.Width, ClientSize.Height), 13);
        var next = new Region(path);
        var previous = _roundedRegion;
        _roundedRegion = next;
        Region = next;
        previous?.Dispose();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var rect = ClientRectangle;
        if (rect.Width <= 0 || rect.Height <= 0) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

        // Solid near-black navy surface; the parent paints all background gradients.
        using var fill = new SolidBrush(Color.FromArgb(255, 8, 11, 21));
        e.Graphics.FillRectangle(fill, rect);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var rect = ClientRectangle;
        rect.Width -= 1;
        rect.Height -= 1;
        if (rect.Width <= 0 || rect.Height <= 0) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Rounded(rect, 13);
        using var border = new Pen(Color.FromArgb(52, _glowColor), 1F);
        e.Graphics.DrawPath(border, path);
    }

    private static GraphicsPath Rounded(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _roundedRegion?.Dispose();
            _roundedRegion = null;
        }
        base.Dispose(disposing);
    }
}
