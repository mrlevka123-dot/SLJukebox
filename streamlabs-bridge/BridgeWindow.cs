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

    // Magnific-inspired palette: cinematic charcoal, warm off-white, and restrained hot-pink.
    private static readonly Color Page = Color.FromArgb(16, 16, 16);
    private static readonly Color Surface = Color.FromArgb(31, 31, 31);
    private static readonly Color Line = Color.FromArgb(58, 55, 56);
    private static readonly Color MainText = Color.FromArgb(244, 243, 239);
    private static readonly Color MutedText = Color.FromArgb(177, 172, 168);
    private static readonly Color Green = Color.FromArgb(255, 88, 174);
    private static readonly Color Amber = Color.FromArgb(224, 194, 157);
    private static readonly Color Red = Color.FromArgb(255, 116, 145);
    private static readonly Color Pink = Color.FromArgb(255, 88, 174);
    private static readonly Color ToolIndigo = Color.FromArgb(79, 105, 242);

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
        MinimumSize = new Size(720, 650);
        Size = new Size(860, 700);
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
            RowCount = 5,
            Padding = new Padding(26, 22, 26, 18),
            BackColor = Page
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
        Controls.Add(root);

        var header = new Panel { Dock = DockStyle.Fill, BackColor = Page };
        var mark = new Panel { BackColor = Green, Location = new Point(0, 3), Size = new Size(4, 43) };
        var eyebrow = new Label
        {
            Text = "STREAMLABS  /  LOCAL AUDIO",
            Font = new Font("Segoe UI", 8F, FontStyle.Bold),
            ForeColor = Pink,
            AutoSize = true,
            Location = new Point(16, 0)
        };
        var title = new Label
        {
            Text = "Jukebox bridge",
            Font = new Font("Segoe UI Semibold", 22F, FontStyle.Bold),
            ForeColor = MainText,
            AutoSize = true,
            Location = new Point(14, 17)
        };
        _safeMode.Text = "Streamer Safe Mode";
        _safeMode.Checked = true;
        _safeMode.AutoSize = true;
        _safeMode.ForeColor = Green;
        _safeMode.BackColor = Page;
        _safeMode.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _safeMode.Location = new Point(500, 14);
        _safeMode.CheckedChanged += (_, _) =>
        {
            _streamerSafeMode = _safeMode.Checked;
            _safeMode.ForeColor = _streamerSafeMode ? Green : MutedText;
            _footer.Text = _streamerSafeMode ? "Safe mode on · private diagnostics hidden" : "Detailed diagnostics visible";
        };
        header.Resize += (_, _) => _safeMode.Left = Math.Max(280, header.ClientSize.Width - _safeMode.Width - 4);
        header.Controls.AddRange(new Control[] { mark, eyebrow, title, _safeMode });
        root.Controls.Add(header, 0, 0);

        var summary = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Padding = new Padding(15, 7, 15, 7) };
        var summaryLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Surface,
            ColumnCount = 2,
            RowCount = 2,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        summaryLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        summaryLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        summaryLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        summaryLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var summaryTitle = new Label
        {
            Text = "Local audio service",
            Font = new Font("Segoe UI Semibold", 9.5F, FontStyle.Bold),
            ForeColor = MainText,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };
        _overall.Text = "Checking…";
        _overall.Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold);
        _overall.ForeColor = Amber;
        _overall.Dock = DockStyle.Fill;
        _overall.AutoSize = false;
        _overall.AutoEllipsis = true;
        _overall.TextAlign = ContentAlignment.MiddleRight;
        var summaryText = new Label
        {
            Text = "Connects Geometry Dash to your Streamlabs Browser Source on this PC.",
            Font = new Font("Segoe UI", 8.5F),
            ForeColor = MutedText,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };
        summaryLayout.Controls.Add(summaryTitle, 0, 0);
        summaryLayout.Controls.Add(_overall, 1, 0);
        summaryLayout.Controls.Add(summaryText, 0, 1);
        summaryLayout.SetColumnSpan(summaryText, 2);
        summary.Controls.Add(summaryLayout);
        root.Controls.Add(summary, 0, 1);

        var statusPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, BackColor = Surface,
            Padding = new Padding(16, 12, 16, 8),
            Margin = new Padding(0, 16, 0, 0), ColumnCount = 1, RowCount = 4
        };
        statusPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        statusPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        for (var i = 0; i < 3; i++)
            statusPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 33.333F));
        var heading = new Label
        {
            Text = "SETUP STATUS", Font = new Font("Segoe UI", 8F, FontStyle.Bold),
            ForeColor = MutedText, Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        statusPanel.Controls.Add(heading, 0, 0);
        AddStatusRow(statusPanel, "Geometry Dash", _connectionValue, _connectionDetail);
        AddStatusRow(statusPanel, "Audio capture", _audioValue, _audioDetail);
        AddStatusRow(statusPanel, "Streamlabs song", _songValue, _songDetail);
        root.Controls.Add(statusPanel, 0, 2);

        var notePanel = new Panel { Dock = DockStyle.Fill, BackColor = Page, Padding = new Padding(0, 11, 0, 0) };
        var noteTitle = new Label
        {
            Text = "Privacy",
            Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold),
            ForeColor = MainText,
            AutoSize = true,
            Location = new Point(0, 12)
        };
        var note = new Label
        {
            Text = "Audio is handled locally on this computer. No Streamlabs account login or password is needed.",
            Font = new Font("Segoe UI", 8.5F),
            ForeColor = MutedText,
            AutoSize = false,
            Location = new Point(0, 34),
            Size = new Size(660, 32)
        };
        _error.Text = "";
        _error.Font = new Font("Segoe UI", 8F);
        _error.ForeColor = Red;
        _error.AutoSize = false;
        _error.Location = new Point(0, 66);
        _error.Size = new Size(660, 30);
        _error.Visible = false;
        notePanel.Controls.AddRange(new Control[] { noteTitle, note, _error });
        notePanel.Resize += (_, _) => { note.Width = Math.Max(240, notePanel.ClientSize.Width); _error.Width = Math.Max(240, notePanel.ClientSize.Width); };
        root.Controls.Add(notePanel, 0, 3);

        var bottom = new Panel { Dock = DockStyle.Fill, BackColor = Page };
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            WrapContents = true,
            FlowDirection = FlowDirection.LeftToRight,
            BackColor = Page,
            Padding = new Padding(0, 5, 0, 0)
        };
        buttons.Controls.Add(CreateButton("Open Streamlabs source", () => OpenUrl(SourceUrl), primary: true));
        buttons.Controls.Add(CreateButton("Health page", () => OpenUrl(DashboardUrl)));
        buttons.Controls.Add(CreateButton("Copy source URL", CopySourceUrl));
        bottom.Controls.Add(buttons);
        _footer.Font = new Font("Segoe UI", 8F);
        _footer.ForeColor = MutedText;
        _footer.AutoSize = false;
        _footer.TextAlign = ContentAlignment.MiddleRight;
        _footer.Height = 22;
        _footer.Dock = DockStyle.Bottom;
        _footer.TextAlign = ContentAlignment.MiddleLeft;
        bottom.Controls.Add(_footer);
        root.Controls.Add(bottom, 0, 4);

        _connectionValue.Text = "Starting…";
        _connectionDetail.Text = "Waiting for the Geode mod";
        _audioValue.Text = "Waiting…";
        _audioDetail.Text = "Play a level to check the audio";
        _songValue.Text = "No song yet";
        _songDetail.Text = "Choose a Streamlabs song in Jukebox";
        _footer.Text = "Streamer Safe Mode is on · waiting for the local service";
    }

    private static void AddStatusRow(TableLayoutPanel parent, string title, Label value, Label detail)
    {
        var row = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, BackColor = Surface, ColumnCount = 2, RowCount = 2,
            Margin = new Padding(0), Padding = new Padding(0, 4, 0, 4),
            Cursor = Cursors.Hand
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 52));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 48));
        var name = new Label
        {
            Text = title, Font = new Font("Segoe UI Semibold", 9.5F, FontStyle.Bold),
            ForeColor = MainText, Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.BottomLeft, AutoEllipsis = true
        };
        detail.Font = new Font("Segoe UI", 8F);
        detail.ForeColor = MutedText;
        detail.Dock = DockStyle.Fill;
        detail.AutoSize = false;
        detail.TextAlign = ContentAlignment.TopLeft;
        detail.AutoEllipsis = true;
        value.Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold);
        value.ForeColor = MainText;
        value.Dock = DockStyle.Fill;
        value.AutoSize = false;
        value.TextAlign = ContentAlignment.MiddleRight;
        value.AutoEllipsis = true;
        row.Controls.Add(name, 0, 0);
        row.Controls.Add(detail, 0, 1);
        row.Controls.Add(value, 1, 0);
        row.SetRowSpan(value, 2);

        // Clicking any part of a status row copies its current status for easy sharing.
        void CopyStatus()
        {
            try
            {
                Clipboard.SetText($"{title}: {value.Text} — {detail.Text}");
                ToolTip tip = new() { ShowAlways = true };
                tip.SetToolTip(row, "Status copied");
                tip.Show("Status copied", row, row.Width / 2, row.Height / 2, 1200);
            }
            catch
            {
                // Clipboard access can be unavailable in remote desktop or restricted sessions.
            }
        }
        row.Click += (_, _) => CopyStatus();
        name.Click += (_, _) => CopyStatus();
        detail.Click += (_, _) => CopyStatus();
        value.Click += (_, _) => CopyStatus();
        name.Cursor = detail.Cursor = value.Cursor = Cursors.Hand;
        parent.Controls.Add(row);
    }

    private static Button CreateButton(string text, Action action, bool primary = false)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            Height = 34,
            Padding = new Padding(10, 0, 10, 0),
            Margin = new Padding(0, 0, 9, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? ToolIndigo : Surface,
            ForeColor = MainText,
            Cursor = Cursors.Hand,
            Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold)
        };
        button.FlatAppearance.BorderColor = primary ? ToolIndigo : Line;
        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.MouseOverBackColor = primary
            ? Color.FromArgb(99, 122, 250) : Color.FromArgb(47, 43, 45);
        button.FlatAppearance.MouseDownBackColor = primary
            ? Color.FromArgb(61, 80, 196) : Color.FromArgb(24, 22, 23);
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
            _connectionValue.ForeColor = connected ? Green : Amber;
            _connectionDetail.Text = keyPresent
                ? "The Geode mod has supplied its local link key."
                : "Waiting for the Geode mod's local link key.";

            _audioValue.Text = !captureEnabled ? "Capture off" : audioSeen ? "Audio detected" : "Waiting for audio";
            _audioValue.ForeColor = !captureEnabled ? Amber : audioSeen ? Green : Amber;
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
                _songValue.Text = name.Length > 25 ? name[..22] + "…" : name;
                _songValue.ForeColor = exists && playing ? Green : Amber;
                _songDetail.Text = !exists
                    ? "Waiting for the replacement audio file."
                    : playing ? "Audio file found · playing." : "Audio file found · not playing.";
            }

            var voicePackets = GetLong(root, "voicePacketsReceived");
            _overall.Text = connected && keyPresent ? "Connection looks good" : "Waiting for Geometry Dash";
            _overall.ForeColor = connected && keyPresent ? Green : Amber;
            _footer.Text = _streamerSafeMode ? "Streamer Safe Mode · private diagnostics hidden" : $"Packets received: {voicePackets:N0}";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _overall.Text = "Starting local service…";
            _overall.ForeColor = Amber;
            _connectionValue.Text = "Starting…";
            _connectionValue.ForeColor = Amber;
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
        _overall.ForeColor = Red;
        _connectionValue.Text = "Not running";
        _connectionValue.ForeColor = Red;
        _connectionDetail.Text = "A required local port may already be in use.";
        _audioValue.Text = "Unavailable";
        _audioValue.ForeColor = MutedText;
        _audioDetail.Text = "Close any other StreamlabsBridge window.";
        _songValue.Text = "Unavailable";
        _songValue.ForeColor = MutedText;
        _songDetail.Text = "Then start this app again.";
        _error.Text = _streamerSafeMode ? "The bridge could not start. Check that another copy is not already running." : exception.Message;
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