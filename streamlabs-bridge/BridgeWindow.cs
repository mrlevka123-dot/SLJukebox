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

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(2) };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1200 };
    private bool _polling;
    private bool _bridgeFailed;

    private readonly Label _connectionValue = new();
    private readonly Label _connectionDetail = new();
    private readonly Label _audioValue = new();
    private readonly Label _audioDetail = new();
    private readonly Label _songValue = new();
    private readonly Label _songDetail = new();
    private readonly Label _footer = new();
    private readonly Label _error = new();

    public BridgeWindow()
    {
        Text = "Streamlabs Jukebox Bridge";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(780, 560);
        Size = new Size(850, 620);
        BackColor = Color.FromArgb(12, 18, 31);
        ForeColor = Color.FromArgb(232, 238, 248);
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
            Padding = new Padding(24, 20, 24, 16),
            BackColor = BackColor
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 164));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        Controls.Add(root);

        var header = new Panel { Dock = DockStyle.Fill, BackColor = BackColor };
        var title = new Label
        {
            Text = "Streamlabs Jukebox",
            Font = new Font("Segoe UI Semibold", 21F, FontStyle.Bold),
            ForeColor = Color.White,
            AutoSize = true,
            Location = new Point(0, 0)
        };
        var subtitle = new Label
        {
            Text = "Your local audio bridge is running on this PC.",
            Font = new Font("Segoe UI", 9.5F),
            ForeColor = Color.FromArgb(159, 174, 197),
            AutoSize = true,
            Location = new Point(2, 42)
        };
        header.Controls.Add(title);
        header.Controls.Add(subtitle);
        root.Controls.Add(header, 0, 0);

        var cards = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = BackColor,
            Padding = new Padding(0, 6, 0, 6)
        };
        cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333F));
        cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333F));
        cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.334F));
        cards.Controls.Add(CreateCard("GEOMETRY DASH", _connectionValue, _connectionDetail), 0, 0);
        cards.Controls.Add(CreateCard("AUDIO CAPTURE", _audioValue, _audioDetail), 1, 0);
        cards.Controls.Add(CreateCard("REPLACEMENT SONG", _songValue, _songDetail), 2, 0);
        root.Controls.Add(cards, 0, 1);

        var details = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(19, 28, 45),
            Padding = new Padding(18)
        };
        var detailsTitle = new Label
        {
            Text = "Connection details",
            Font = new Font("Segoe UI Semibold", 11F, FontStyle.Bold),
            ForeColor = Color.White,
            AutoSize = true,
            Location = new Point(18, 14)
        };
        var detailText = new Label
        {
            Text = "Geometry Dash communicates with this app over your own PC. Nothing needs to be exposed to your network.\nUDP 39022  •  Browser source and dashboard 39023",
            Font = new Font("Segoe UI", 9F),
            ForeColor = Color.FromArgb(159, 174, 197),
            AutoSize = true,
            Location = new Point(19, 43)
        };
        _error.Text = "";
        _error.Font = new Font("Segoe UI", 8.5F);
        _error.ForeColor = Color.FromArgb(255, 164, 164);
        _error.AutoSize = true;
        _error.MaximumSize = new Size(720, 42);
        _error.Location = new Point(19, 91);
        _error.Visible = false;
        details.Controls.Add(detailsTitle);
        details.Controls.Add(detailText);
        details.Controls.Add(_error);
        root.Controls.Add(details, 0, 2);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(0, 10, 0, 0),
            BackColor = BackColor
        };
        buttons.Controls.Add(CreateButton("Open Streamlabs source", () => OpenUrl(SourceUrl), primary: true));
        buttons.Controls.Add(CreateButton("Open health dashboard", () => OpenUrl(DashboardUrl)));
        buttons.Controls.Add(CreateButton("Copy source URL", () => CopySourceUrl()));
        root.Controls.Add(buttons, 0, 3);

        _footer.Text = "Starting local audio bridge…";
        _footer.Font = new Font("Segoe UI", 8.5F);
        _footer.ForeColor = Color.FromArgb(159, 174, 197);
        _footer.TextAlign = ContentAlignment.MiddleLeft;
        root.Controls.Add(_footer, 0, 4);

        _connectionValue.Text = "Starting…";
        _connectionDetail.Text = "Waiting for the local bridge";
        _audioValue.Text = "Waiting…";
        _audioDetail.Text = "Play a level to test audio";
        _songValue.Text = "No song yet";
        _songDetail.Text = "Choose a Streamlabs song in Jukebox";
    }

    private static Panel CreateCard(string heading, Label value, Label detail)
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 10, 0),
            BackColor = Color.FromArgb(24, 35, 55),
            Padding = new Padding(14)
        };
        var title = new Label
        {
            Text = heading,
            Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold),
            ForeColor = Color.FromArgb(145, 164, 192),
            AutoSize = true,
            Location = new Point(14, 14)
        };
        value.Font = new Font("Segoe UI Semibold", 15F, FontStyle.Bold);
        value.ForeColor = Color.FromArgb(230, 238, 250);
        value.AutoSize = false;
        value.Location = new Point(14, 48);
        value.Size = new Size(220, 30);
        detail.Font = new Font("Segoe UI", 8.5F);
        detail.ForeColor = Color.FromArgb(159, 174, 197);
        detail.AutoSize = false;
        detail.Location = new Point(14, 86);
        detail.Size = new Size(220, 44);
        card.Controls.Add(title);
        card.Controls.Add(value);
        card.Controls.Add(detail);
        return card;
    }

    private static Button CreateButton(string text, Action action, bool primary = false)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            Height = 36,
            Padding = new Padding(10, 0, 10, 0),
            Margin = new Padding(0, 0, 10, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Color.FromArgb(91, 126, 235) : Color.FromArgb(31, 45, 68),
            ForeColor = Color.White,
            Cursor = Cursors.Hand,
            Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold)
        };
        button.FlatAppearance.BorderSize = 0;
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
            _connectionValue.ForeColor = connected ? Color.FromArgb(111, 226, 164) : Color.FromArgb(247, 190, 100);
            _connectionDetail.Text = keyPresent
                ? "Geometry Dash link key found"
                : "Waiting for the Geode mod's link key";

            _audioValue.Text = !captureEnabled ? "Capture off" : audioSeen ? "Audio detected" : "Waiting for audio";
            _audioValue.ForeColor = !captureEnabled
                ? Color.FromArgb(247, 190, 100)
                : audioSeen ? Color.FromArgb(111, 226, 164) : Color.FromArgb(247, 190, 100);
            _audioDetail.Text = !captureEnabled
                ? "Enable Streamlabs audio in the mod settings"
                : audioSeen ? "Geometry Dash audio is reaching the bridge" : "Start or resume a level to test audio";

            var track = SelectTrack(root);
            if (track is null)
            {
                _songValue.Text = "No song yet";
                _songDetail.Text = "Choose a Streamlabs song in Jukebox";
                _songValue.ForeColor = Color.FromArgb(230, 238, 250);
            }
            else
            {
                var name = GetString(track.Value, "name", "Selected song");
                var exists = GetBool(track.Value, "fileExists");
                var playing = GetBool(track.Value, "playing");
                _songValue.Text = name.Length > 20 ? name[..17] + "…" : name;
                _songValue.ForeColor = exists && playing
                    ? Color.FromArgb(111, 226, 164)
                    : Color.FromArgb(247, 190, 100);
                _songDetail.Text = !exists
                    ? "Waiting for the replacement audio file"
                    : playing ? "File found • playing" : "File found • not playing";
            }

            var voicePackets = GetLong(root, "voicePacketsReceived");
            var status = GetString(root, "status", "Bridge is running");
            _footer.Text = $"{status}    •    Song packets received: {voicePackets:N0}    •    UDP 39022 / HTTP 39023";
            _footer.ForeColor = connected ? Color.FromArgb(159, 174, 197) : Color.FromArgb(247, 190, 100);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _connectionValue.Text = "Starting…";
            _connectionValue.ForeColor = Color.FromArgb(247, 190, 100);
            _connectionDetail.Text = "Waiting for the local web service";
            _audioValue.Text = "Not available";
            _audioDetail.Text = "The bridge is still starting";
            _songValue.Text = "Not available";
            _songDetail.Text = "Song information will appear here";
            _footer.Text = "Starting local audio bridge…";
            _footer.ForeColor = Color.FromArgb(159, 174, 197);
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
        _connectionValue.Text = "Could not start";
        _connectionValue.ForeColor = Color.FromArgb(255, 135, 135);
        _connectionDetail.Text = "A required local port may already be in use";
        _audioValue.Text = "Unavailable";
        _audioDetail.Text = "Close any other StreamlabsBridge.exe window";
        _songValue.Text = "Unavailable";
        _songDetail.Text = "Restart this app after closing the other copy";
        _error.Text = exception.Message;
        _error.Visible = true;
        _footer.Text = "Bridge did not start. Close another bridge instance, then try again.";
        _footer.ForeColor = Color.FromArgb(255, 164, 164);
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
            MessageBox.Show("Browser Source URL copied to clipboard.", "Copied", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
