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

    private static readonly Color Canvas = Color.FromArgb(8, 12, 13);
    private static readonly Color Surface = Color.FromArgb(17, 24, 25);
    private static readonly Color Raised = Color.FromArgb(22, 31, 31);
    private static readonly Color GlassInset = Color.FromArgb(14, 21, 21);
    private static readonly Color GlassLine = Color.FromArgb(47, 62, 59);
    private static readonly Color MainText = Color.FromArgb(239, 244, 238);
    private static readonly Color MutedText = Color.FromArgb(157, 170, 161);
    private static readonly Color Accent = Color.FromArgb(194, 238, 104);
    private static readonly Color Cyan = Color.FromArgb(106, 211, 183);
    private static readonly Color Violet = Color.FromArgb(194, 238, 104);
    private static readonly Color ElectricBlue = Color.FromArgb(194, 238, 104);
    private static readonly Color Magenta = Color.FromArgb(194, 238, 104);
    private static readonly Color Good = Color.FromArgb(147, 220, 147);
    private static readonly Color Waiting = Color.FromArgb(241, 190, 96);
    private static readonly Color Bad = Color.FromArgb(237, 112, 105);

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(2) };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1800 };
    private bool _polling;
    private bool _bridgeFailed;
    private string _bridgeErrorDetails = "";
    private bool _streamerSafeMode = true;
    private TableLayoutPanel? _setupLayout;
    private readonly ToolTip _toolTip = new() { ShowAlways = true };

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
        Size = new Size(1024, 700);
        BackColor = Canvas;
        ForeColor = MainText;
        Font = new Font("Segoe UI", 9F);
        AutoScaleMode = AutoScaleMode.Dpi;
        DoubleBuffered = true;
        ResizeRedraw = true;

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
            Text = "STREAMLABS JUKEBOX",
            Dock = DockStyle.Fill,
            ForeColor = MainText,
            Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold),
            TextAlign = ContentAlignment.BottomLeft
        }, 0, 0);
        titles.Controls.Add(new Label
        {
            Text = "BRIDGE CONTROL",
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
        workspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        workspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 152));
        workspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
        workspace.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        workspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 80));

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
            Text = "Connection",
            Dock = DockStyle.Fill,
            ForeColor = MainText,
            Font = new Font("Segoe UI Semibold", 17F, FontStyle.Bold),
            TextAlign = ContentAlignment.BottomLeft
        }, 0, 0);
        heading.Controls.Add(new Label
        {
            Text = "Game, capture and replacement track status.",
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

        grid.Controls.Add(CreateStatusCard("GAME", "Geometry Dash", _connectionValue, _connectionDetail, Accent), 0, 0);
        grid.Controls.Add(CreateStatusCard("AUDIO", "Capture", _audioValue, _audioDetail, Accent), 1, 0);
        var trackCard = CreateStatusCard("TRACK", "Replacement song", _songValue, _songDetail, Accent);
        trackCard.Margin = new Padding(0);
        grid.Controls.Add(trackCard, 2, 0);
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
                _toolTip.Show("Status copied", card, Math.Max(0, card.Width / 2), Math.Max(0, card.Height / 2), 1100);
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
            RowCount = 3,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
        _setupLayout = layout;

        layout.Controls.Add(new Label
        {
            Text = "QUICK SETUP",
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
        steps.Controls.Add(CreateStep("1", "Start Geometry Dash", "Geode enabled."), 0, 0);
        steps.Controls.Add(CreateStep("2", "Choose replacement", "Select a track in Jukebox."), 1, 0);
        steps.Controls.Add(CreateStep("3", "Add Browser Source", "Paste the local URL."), 2, 0);
        layout.Controls.Add(steps, 0, 1);

        _error.Text = "";
        _error.Visible = false;
        _error.ForeColor = Bad;
        _error.Dock = DockStyle.Fill;
        _error.Height = 22;
        _error.Font = new Font("Segoe UI", 8F);
        _error.AutoEllipsis = true;
        layout.Controls.Add(_error, 0, 2);

        panel.Controls.Add(layout);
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
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _safeMode.Text = "Safe Mode";
        _safeMode.Checked = true;
        _safeMode.AutoSize = true;
        _safeMode.ForeColor = Cyan;
        _safeMode.BackColor = Color.Transparent;
        _safeMode.Cursor = Cursors.Hand;
        _safeMode.Anchor = AnchorStyles.Left;
        _safeMode.Margin = new Padding(0, 4, 8, 0);
        _safeMode.Padding = new Padding(0);
        _safeMode.AccessibleName = "Streamer Safe Mode";
        _safeMode.AccessibleDescription = "Hides private diagnostic details from the bridge interface.";
        _toolTip.SetToolTip(_safeMode, "Hides detailed diagnostics and error information.");
        _safeMode.CheckedChanged += (_, _) =>
        {
            _streamerSafeMode = _safeMode.Checked;
            _safeMode.ForeColor = _streamerSafeMode ? Cyan : MutedText;
            _footer.Text = _streamerSafeMode ? "Private details hidden" : "Diagnostics visible";
            if (_bridgeFailed)
                _error.Text = _streamerSafeMode
                    ? "Bridge failed to start. Close any other copy and retry."
                    : _bridgeErrorDetails;
        };

        _footer.Text = "Private details hidden";
        _footer.Dock = DockStyle.Fill;
        _footer.AutoSize = false;
        _footer.Height = 24;
        _footer.ForeColor = MutedText;
        _footer.Font = new Font("Segoe UI", 7.5F);
        _footer.TextAlign = ContentAlignment.MiddleLeft;
        _footer.AutoEllipsis = true;
        _footer.Margin = new Padding(0);

        var modeRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        modeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 178));
        modeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        modeRow.Controls.Add(_safeMode, 0, 0);
        modeRow.Controls.Add(_footer, 1, 0);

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
            BackColor = primary ? Accent : Raised,
            ForeColor = primary ? Canvas : MainText,
            Cursor = Cursors.Hand,
            Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold)
        };
        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.BorderColor = primary ? Accent : GlassLine;
        button.FlatAppearance.MouseOverBackColor = primary
            ? Color.FromArgb(211, 248, 139) : Color.FromArgb(31, 43, 42);
        button.FlatAppearance.MouseDownBackColor = Color.FromArgb(166, 207, 84);
        button.Click += (_, _) => action();
        return button;
    }

    private async Task RefreshStatusAsync()
    {
        if (_polling || _bridgeFailed || IsDisposed) return;
        _polling = true;
        try
        {
            var healthUrl = _streamerSafeMode ? HealthUrl : HealthUrl + "?details=1";
            using var response = await _http.GetAsync(healthUrl);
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
                var supported = !track.Value.TryGetProperty("fileSupported", out var supportedValue) ||
                    supportedValue.ValueKind != JsonValueKind.False;
                var playing = GetBool(track.Value, "playing");
                var filePath = GetString(track.Value, "filePath", "");
                _songValue.Text = name.Length > 22 ? name[..19] + "…" : name;
                _songValue.ForeColor = exists && supported && playing ? Good : Waiting;
                _songDetail.Text = !supported
                    ? "Unsupported audio format."
                    : !exists ? "Replacement file not found."
                    : playing ? "File ready · playing." : "File ready · paused.";
                if (!_streamerSafeMode && !string.IsNullOrWhiteSpace(filePath))
                    _songDetail.Text = filePath;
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
        _bridgeErrorDetails = exception.Message;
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
        if (_setupLayout is not null)
        {
            _setupLayout.RowStyles[2].SizeType = SizeType.Absolute;
            _setupLayout.RowStyles[2].Height = 24;
            _setupLayout.PerformLayout();
        }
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
        _timer.Dispose();
        _http.Dispose();
        _toolTip.Dispose();
        base.OnFormClosing(e);
    }
}

internal sealed class GlowCanvas : Panel
{
    public GlowCanvas()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Color.FromArgb(8, 12, 13);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Color.FromArgb(8, 12, 13));
    }
}

internal sealed class GlassPanel : Panel
{
    private Color _accent;

    public Color GlowColor
    {
        get => _accent;
        set { _accent = value; Invalidate(); }
    }

    public GlassPanel(Color accent)
    {
        _accent = accent;
        DoubleBuffered = true;
        BackColor = Color.FromArgb(17, 24, 25);
        ResizeRedraw = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Color.FromArgb(17, 24, 25));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var rect = ClientRectangle;
        if (rect.Width < 2 || rect.Height < 2) return;

        using var border = new Pen(Color.FromArgb(255, 47, 62, 59), 1F);
        e.Graphics.DrawRectangle(border, 0, 0, rect.Width - 1, rect.Height - 1);

        // A small signal strip replaces the old glass edge and glowing curves.
        using var accent = new SolidBrush(_accent);
        e.Graphics.FillRectangle(accent, 0, 0, 3, rect.Height);
    }
}

