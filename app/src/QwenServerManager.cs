using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace QwenDesktop;

internal sealed record ServerStartResult(int FolderCount, int ToolCount, int ContextSize);

internal sealed class QwenServerManager : IDisposable
{
    private static readonly Uri HealthUri = new("http://127.0.0.1:8080/health");
    private static readonly Uri ToolsUri = new("http://127.0.0.1:8080/tools");
    private readonly HttpClient _httpClient = new() { Timeout = TimeSpan.FromSeconds(4) };
    private Process? _serverProcess;

    public QwenServerManager()
    {
        ProjectRoot = FindProjectRoot();
    }

    public string ProjectRoot { get; }

    public async Task<ServerStartResult> StartAsync(int contextSize, CancellationToken cancellationToken = default)
    {
        if (contextSize < 4096 || contextSize > 1048576)
        {
            throw new ArgumentOutOfRangeException(nameof(contextSize), "Context size must be between 4K and 1M tokens.");
        }

        Stop();
        KillExistingProjectServers();

        var serverPath = Path.Combine(ProjectRoot, "runtime", "llama-server.exe");
        var modelPath = Path.Combine(ProjectRoot, "models", "Qwen3.5-9B-Q4_K_M.gguf");
        var logPath = Path.Combine(ProjectRoot, "logs", "server.log");

        if (!File.Exists(serverPath))
        {
            throw new FileNotFoundException("The llama.cpp server is missing.", serverPath);
        }

        if (!File.Exists(modelPath))
        {
            throw new FileNotFoundException("The Qwen model is missing.", modelPath);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
        var validFolders = WorkspaceConfig.Load(ProjectRoot).Folders
            .Where(Directory.Exists)
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var arguments = new List<string>
        {
            "--model", modelPath,
            "--alias", "qwen3.5-9b",
            "--host", "127.0.0.1",
            "--port", "8080",
            "--ctx-size", contextSize.ToString(CultureInfo.InvariantCulture),
            "--parallel", "1",
            "--gpu-layers", "auto",
            "--fit", "on",
            "--fit-target", "768",
            "--flash-attn", "on",
            "--cache-type-k", "q8_0",
            "--cache-type-v", "q8_0",
            "--threads", "12",
            "--threads-batch", "20",
            "--jinja",
            "--reasoning", "on",
            "--reasoning-budget", "1024",
            "--no-reasoning-preserve",
            "--chat-template-kwargs", "{\"enable_thinking\":true}",
            "--cors-origins", "http://127.0.0.1:8080,http://localhost:8080",
            "--webui",
            "--ui-config-file", QwenBehavior.WriteUiDefaults(ProjectRoot),
            "--log-file", logPath
        };

        const int nativeContextSize = 262144;
        if (contextSize > nativeContextSize)
        {
            var ropeScale = contextSize / (double)nativeContextSize;
            arguments.AddRange([
                "--rope-scaling", "yarn",
                "--rope-scale", ropeScale.ToString("0.########", CultureInfo.InvariantCulture),
                "--yarn-orig-ctx", nativeContextSize.ToString(CultureInfo.InvariantCulture)
            ]);
        }

        var generatedMcpPath = Path.Combine(ProjectRoot, "config", "mcp-servers.generated.json");
        if (validFolders.Count > 0)
        {
            var nodePath = FindNode();
            var filesystemServer = Path.Combine(
                ProjectRoot,
                "mcp-filesystem",
                "node_modules",
                "@modelcontextprotocol",
                "server-filesystem",
                "dist",
                "index.js");

            if (!File.Exists(filesystemServer))
            {
                throw new FileNotFoundException("The restricted filesystem tool server is missing.", filesystemServer);
            }

            var mcp = new
            {
                mcpServers = new Dictionary<string, object>
                {
                    ["workspace"] = new
                    {
                        command = nodePath,
                        args = new[] { filesystemServer }.Concat(validFolders).ToArray(),
                        cwd = ProjectRoot,
                        timeout_ms = 30000
                    }
                }
            };
            var mcpJson = JsonSerializer.Serialize(mcp, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(generatedMcpPath, mcpJson + Environment.NewLine, new UTF8Encoding(false));
            arguments.Add("--mcp-servers-config");
            arguments.Add(generatedMcpPath);
        }
        else if (File.Exists(generatedMcpPath))
        {
            File.Delete(generatedMcpPath);
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = serverPath,
            WorkingDirectory = ProjectRoot,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        _serverProcess = Process.Start(startInfo)
            ?? throw new InvalidOperationException("The Qwen server could not be started.");

        await WaitUntilHealthyAsync(cancellationToken);
        var toolCount = validFolders.Count > 0 ? await GetToolCountAsync(cancellationToken) : 0;
        return new ServerStartResult(validFolders.Count, toolCount, contextSize);
    }

    public void Stop()
    {
        var process = _serverProcess;
        _serverProcess = null;
        if (process is null)
        {
            return;
        }

        try
        {
            if (!process.HasExited)
            {
                process.Kill(true);
                process.WaitForExit(5000);
            }
        }
        catch
        {
            // The process may already have stopped while the app was closing.
        }
        finally
        {
            process.Dispose();
        }
    }

    public void Dispose()
    {
        Stop();
        _httpClient.Dispose();
    }

    private async Task WaitUntilHealthyAsync(CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow.AddSeconds(90);
        while (DateTime.UtcNow < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_serverProcess is { HasExited: true })
            {
                throw new InvalidOperationException("The Qwen server exited during startup." + ReadLogTail());
            }

            try
            {
                using var response = await _httpClient.GetAsync(HealthUri, cancellationToken);
                if (response.StatusCode == HttpStatusCode.OK)
                {
                    return;
                }
            }
            catch (HttpRequestException)
            {
                // The local endpoint is not listening yet.
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // A single health request timed out; keep waiting until the overall deadline.
            }

            await Task.Delay(500, cancellationToken);
        }

        throw new TimeoutException("Qwen did not become ready within 90 seconds." + ReadLogTail());
    }

    private async Task<int> GetToolCountAsync(CancellationToken cancellationToken)
    {
        using var response = await _httpClient.GetAsync(ToolsUri, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        return document.RootElement.ValueKind == JsonValueKind.Array
            ? document.RootElement.GetArrayLength()
            : 0;
    }

    private void KillExistingProjectServers()
    {
        var expectedPath = Path.GetFullPath(Path.Combine(ProjectRoot, "runtime", "llama-server.exe"));
        foreach (var process in Process.GetProcessesByName("llama-server"))
        {
            try
            {
                var processPath = process.MainModule?.FileName;
                if (processPath is not null && string.Equals(
                        Path.GetFullPath(processPath),
                        expectedPath,
                        StringComparison.OrdinalIgnoreCase))
                {
                    process.Kill(true);
                    process.WaitForExit(5000);
                }
            }
            catch
            {
                // Ignore unrelated or already-exited processes.
            }
            finally
            {
                process.Dispose();
            }
        }
    }

    private string ReadLogTail()
    {
        try
        {
            var path = Path.Combine(ProjectRoot, "logs", "server.log");
            if (!File.Exists(path))
            {
                return string.Empty;
            }

            var lines = File.ReadLines(path).TakeLast(12);
            return Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine, lines);
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string FindProjectRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        for (var depth = 0; directory is not null && depth < 6; depth++, directory = directory.Parent)
        {
            var server = Path.Combine(directory.FullName, "runtime", "llama-server.exe");
            var model = Path.Combine(directory.FullName, "models", "Qwen3.5-9B-Q4_K_M.gguf");
            if (File.Exists(server) && File.Exists(model))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException(
            "Qwen Desktop must be kept inside the Qwen project folder so it can find the model and runtime.");
    }

    private static string FindNode()
    {
        var candidates = new List<string>();
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        candidates.AddRange(path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(entry => Path.Combine(entry.Trim().Trim('"'), "node.exe")));
        candidates.Add(@"D:\Node\node.exe");

        var match = candidates.FirstOrDefault(File.Exists);
        return match ?? throw new FileNotFoundException(
            "Node.js is required for folder tools but node.exe could not be found.");
    }
}
