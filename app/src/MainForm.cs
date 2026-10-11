using System.Diagnostics;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace QwenDesktop;

internal sealed class MainForm : Form
{
    private static readonly Uri ChatUri = new("http://127.0.0.1:8080/");
    private readonly QwenServerManager _server = new();
    private readonly SemaphoreSlim _restartGate = new(1, 1);
    private readonly WebView2 _webView = new() { Dock = DockStyle.Fill, Visible = false };
    private readonly Label _loadingLabel = new();
    private readonly Label _statusLabel = new();
    private readonly Label _folderCountLabel = new();
    private readonly ComboBox _contextComboBox = new();
    private readonly Button _addFolderButton;
    private readonly Button _foldersButton;
    private readonly Button _restartButton;
    private readonly ContextOption[] _contextOptions =
    [
        new("8K", 8192),
        new("16K", 16384),
        new("32K", 32768),
        new("64K", 65536),
        new("128K", 131072),
        new("256K native", 262144),
        new("300K experimental", 307200)
    ];
    private bool _closing;
    private bool _contextSelectionReady;

    public MainForm()
    {
        Text = "Qwen 3.5 Local";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1320, 860);
        MinimumSize = new Size(900, 620);
        BackColor = Color.FromArgb(24, 24, 27);
        Font = new Font("Segoe UI", 9F);

        var toolbar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 52,
            BackColor = Color.FromArgb(24, 24, 27),
            Padding = new Padding(14, 8, 12, 8)
        };

        var titleLabel = new Label
        {
            AutoSize = true,
            Text = "Qwen 3.5 Local",
            Font = new Font("Segoe UI Semibold", 12F),
            ForeColor = Color.White,
            Location = new Point(16, 15)
        };

        _statusLabel.AutoSize = true;
        _statusLabel.Text = "Starting…";
        _statusLabel.ForeColor = Color.FromArgb(250, 204, 21);
        _statusLabel.Location = new Point(158, 18);

        _folderCountLabel.AutoSize = true;
        _folderCountLabel.ForeColor = Color.FromArgb(161, 161, 170);
        _folderCountLabel.Location = new Point(250, 18);

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            WrapContents = false,
            FlowDirection = FlowDirection.RightToLeft,
            BackColor = Color.Transparent,
            Padding = new Padding(0)
        };

        _restartButton = MakeToolbarButton("Restart Qwen");
        _restartButton.Click += async (_, _) => await StartOrRestartAsync();
        _foldersButton = MakeToolbarButton("Manage folders");
        _foldersButton.Click += async (_, _) => await ManageFoldersAsync();
        _addFolderButton = MakeToolbarButton("Add folder");
        _addFolderButton.Click += async (_, _) => await AddFolderAsync();

        _contextComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
        _contextComboBox.Width = 150;
        _contextComboBox.Height = 34;
        _contextComboBox.Margin = new Padding(8, 3, 0, 1);
        _contextComboBox.FlatStyle = FlatStyle.Flat;
        _contextComboBox.BackColor = Color.FromArgb(39, 39, 42);
        _contextComboBox.ForeColor = Color.White;
        _contextComboBox.Items.AddRange(_contextOptions.Cast<object>().ToArray());

        var savedContext = DesktopSettings.Load(_server.ProjectRoot).ContextSize;
        _contextComboBox.SelectedItem = _contextOptions.FirstOrDefault(option => option.Tokens == savedContext)
            ?? _contextOptions[^1];
        _contextComboBox.SelectedIndexChanged += async (_, _) => await ContextSelectionChangedAsync();
        _contextSelectionReady = true;

        var contextLabel = new Label
        {
            AutoSize = true,
            Text = "Context",
            ForeColor = Color.FromArgb(212, 212, 216),
            Margin = new Padding(8, 10, 0, 0)
        };

        actions.Controls.AddRange([_restartButton, _foldersButton, _addFolderButton, _contextComboBox, contextLabel]);

        toolbar.Controls.Add(actions);
        toolbar.Controls.Add(titleLabel);
        toolbar.Controls.Add(_statusLabel);
        toolbar.Controls.Add(_folderCountLabel);

        var content = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(250, 250, 250) };
        _loadingLabel.Dock = DockStyle.Fill;
        _loadingLabel.Text = "Starting Qwen…";
        _loadingLabel.TextAlign = ContentAlignment.MiddleCenter;
        _loadingLabel.Font = new Font("Segoe UI Semibold", 14F);
        _loadingLabel.ForeColor = Color.FromArgb(82, 82, 91);
        content.Controls.Add(_webView);
        content.Controls.Add(_loadingLabel);

        Controls.Add(content);
        Controls.Add(toolbar);

        Shown += async (_, _) => await InitializeAsync();
        FormClosing += (_, _) =>
        {
            _closing = true;
            _server.Stop();
        };
        FormClosed += (_, _) =>
        {
            _webView.Dispose();
            _server.Dispose();
            _restartGate.Dispose();
        };
    }

    private async Task InitializeAsync()
    {
        try
        {
            SetBusy(true, "Preparing window…");
            var runtimeVersion = CoreWebView2Environment.GetAvailableBrowserVersionString();
            if (string.IsNullOrWhiteSpace(runtimeVersion))
            {
                throw new InvalidOperationException("Microsoft Edge WebView2 Runtime is not installed.");
            }

            var profilePath = Path.Combine(_server.ProjectRoot, "work", "webview-profile");
            Directory.CreateDirectory(profilePath);
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: profilePath);
            await _webView.EnsureCoreWebView2Async(environment);
            await _webView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(
                QwenBehavior.BuildBrowserSettingsScript());
            await _webView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(
                QwenBehavior.BuildFileLinksScript());
            _webView.CoreWebView2.Settings.AreDevToolsEnabled = false;
            _webView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
            _webView.CoreWebView2.Settings.AreBrowserAcceleratorKeysEnabled = true;
            _webView.CoreWebView2.NavigationStarting += WebViewNavigationStarting;
            _webView.CoreWebView2.NewWindowRequested += WebViewNewWindowRequested;
            _webView.CoreWebView2.WebMessageReceived += WebViewMessageReceived;
            _webView.CoreWebView2.DOMContentLoaded += async (_, _) =>
            {
                if (!_closing)
                {
                    await _webView.CoreWebView2.ExecuteScriptAsync(QwenBehavior.BuildFileLinksScript());
                }
            };
            _webView.CoreWebView2.NavigationCompleted += (_, eventArgs) =>
            {
                if (eventArgs.IsSuccess && !_closing)
                {
                    _loadingLabel.Visible = false;
                    _webView.Visible = true;
                }
            };

            await StartOrRestartAsync();
        }
        catch (Exception exception)
        {
            ShowFatalError(exception);
        }
    }

    private async Task StartOrRestartAsync()
    {
        if (_closing || !await _restartGate.WaitAsync(0))
        {
            return;
        }

        try
        {
            SetBusy(true, "Starting model…");
            _webView.Visible = false;
            _loadingLabel.Visible = true;
            _loadingLabel.Text = "Starting Qwen…";

            var contextSize = (_contextComboBox.SelectedItem as ContextOption)?.Tokens ?? 307200;
            var result = await _server.StartAsync(contextSize);
            if (_closing)
            {
                return;
            }

            var contextLabel = FormatContext(result.ContextSize);
            _folderCountLabel.Text = result.FolderCount == 0
                ? $"{contextLabel} · No folders shared"
                : $"{contextLabel} · {result.FolderCount} folder{(result.FolderCount == 1 ? string.Empty : "s")} · {result.ToolCount} tools";
            _statusLabel.Text = "Ready";
            _statusLabel.ForeColor = Color.FromArgb(74, 222, 128);
            _webView.CoreWebView2.Navigate(ChatUri.AbsoluteUri);
        }
        catch (Exception exception)
        {
            _statusLabel.Text = "Error";
            _statusLabel.ForeColor = Color.FromArgb(248, 113, 113);
            _loadingLabel.Visible = true;
            _loadingLabel.Text = "Qwen could not start. Use Restart Qwen to try again.";
            MessageBox.Show(this, exception.Message, "Qwen could not start", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            SetBusy(false);
            _restartGate.Release();
        }
    }

    private async Task AddFolderAsync()
    {
        using var picker = new FolderBrowserDialog
        {
            Description = "Choose a folder Qwen may read and edit",
            ShowNewFolderButton = true,
            UseDescriptionForTitle = true
        };
        if (picker.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            var selected = WorkspaceConfig.ValidateFolder(picker.SelectedPath);
            var settings = WorkspaceConfig.Load(_server.ProjectRoot);
            if (!settings.Folders.Any(folder =>
                    string.Equals(Path.GetFullPath(folder), selected, StringComparison.OrdinalIgnoreCase)))
            {
                settings.Folders.Add(selected);
                WorkspaceConfig.Save(_server.ProjectRoot, settings.Folders);
            }

            await StartOrRestartAsync();
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, exception.Message, "Cannot add folder", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private async Task ManageFoldersAsync()
    {
        var existing = WorkspaceConfig.Load(_server.ProjectRoot).Folders;
        using var dialog = new FolderManagerDialog(existing);
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        WorkspaceConfig.Save(_server.ProjectRoot, dialog.Folders);
        await StartOrRestartAsync();
    }

    private async Task ContextSelectionChangedAsync()
    {
        if (!_contextSelectionReady || _contextComboBox.SelectedItem is not ContextOption option)
        {
            return;
        }

        DesktopSettings.Save(_server.ProjectRoot, new DesktopPreferences { ContextSize = option.Tokens });
        await StartOrRestartAsync();
    }

    private void SetBusy(bool busy, string? status = null)
    {
        _addFolderButton.Enabled = !busy;
        _foldersButton.Enabled = !busy;
        _restartButton.Enabled = !busy;
        _contextComboBox.Enabled = !busy;
        if (status is not null)
        {
            _statusLabel.Text = status;
            _statusLabel.ForeColor = Color.FromArgb(250, 204, 21);
        }
    }

    private void WebViewNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs eventArgs)
    {
        if (!Uri.TryCreate(eventArgs.Uri, UriKind.Absolute, out var uri) ||
            uri.Scheme == "about" ||
            uri.IsLoopback)
        {
            return;
        }

        eventArgs.Cancel = true;
        OpenExternal(uri.AbsoluteUri);
    }

    private void WebViewNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs eventArgs)
    {
        eventArgs.Handled = true;
        if (Uri.TryCreate(eventArgs.Uri, UriKind.Absolute, out var uri))
        {
            OpenExternal(uri.AbsoluteUri);
        }
    }

    private void WebViewMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs eventArgs)
    {
        if (!Uri.TryCreate(eventArgs.Source, UriKind.Absolute, out var source) || !source.IsLoopback)
        {
            return;
        }

        try
        {
            using var message = System.Text.Json.JsonDocument.Parse(eventArgs.TryGetWebMessageAsString());
            var root = message.RootElement;
            if (!root.TryGetProperty("type", out var type) ||
                type.GetString() != "open-file-location" ||
                !root.TryGetProperty("path", out var pathElement))
            {
                return;
            }

            var requestedPath = pathElement.GetString();
            if (string.IsNullOrWhiteSpace(requestedPath))
            {
                return;
            }

            var resolvedPath = SharedFileResolver.Resolve(_server.ProjectRoot, requestedPath);
            if (resolvedPath is null)
            {
                ShowTransientStatus($"File not found in shared folders: {requestedPath}", isError: true);
                return;
            }

            OpenFileLocation(resolvedPath);
            ShowTransientStatus("Opened file location", isError: false);
        }
        catch
        {
            ShowTransientStatus("Could not open that file location", isError: true);
        }
    }

    private static void OpenFileLocation(string path)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "explorer.exe",
            UseShellExecute = true,
            Arguments = File.Exists(path) ? $"/select,\"{path}\"" : $"\"{path}\""
        };
        Process.Start(startInfo);
    }

    private void ShowTransientStatus(string text, bool isError)
    {
        _statusLabel.Text = text;
        _statusLabel.ForeColor = isError
            ? Color.FromArgb(248, 113, 113)
            : Color.FromArgb(74, 222, 128);

        var timer = new System.Windows.Forms.Timer { Interval = 3000 };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            timer.Dispose();
            if (!_closing)
            {
                _statusLabel.Text = "Ready";
                _statusLabel.ForeColor = Color.FromArgb(74, 222, 128);
            }
        };
        timer.Start();
    }

    private static void OpenExternal(string address)
    {
        try
        {
            Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
        }
        catch
        {
            // Ignore links the operating system cannot open.
        }
    }

    private void ShowFatalError(Exception exception)
    {
        _statusLabel.Text = "Error";
        _statusLabel.ForeColor = Color.FromArgb(248, 113, 113);
        _loadingLabel.Text = exception.Message;
        MessageBox.Show(this, exception.Message, "Qwen Desktop", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    private static Button MakeToolbarButton(string text) => new()
    {
        AutoSize = true,
        Text = text,
        Height = 34,
        Margin = new Padding(8, 1, 0, 1),
        Padding = new Padding(8, 0, 8, 0),
        FlatStyle = FlatStyle.Flat,
        BackColor = Color.FromArgb(39, 39, 42),
        ForeColor = Color.White,
        UseVisualStyleBackColor = false,
        Cursor = Cursors.Hand
    };

    private static string FormatContext(int tokens) => tokens == 307200
        ? "300K context"
        : $"{tokens / 1024}K context";

    private sealed record ContextOption(string Label, int Tokens)
    {
        public override string ToString() => Label;
    }
}
