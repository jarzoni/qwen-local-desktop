using Microsoft.Web.WebView2.Core;

namespace QwenDesktop;

internal static class SmokeTest
{
    public static async Task<int> RunAsync()
    {
        QwenServerManager? server = null;
        try
        {
            server = new QwenServerManager();
            var webViewVersion = CoreWebView2Environment.GetAvailableBrowserVersionString();
            var contextSize = DesktopSettings.Load(server.ProjectRoot).ContextSize;
            var result = await server.StartAsync(contextSize);
            var logPath = Path.Combine(server.ProjectRoot, "logs", "desktop-smoke-test.log");
            File.WriteAllText(
                logPath,
                $"PASS{Environment.NewLine}" +
                $"WebView2={webViewVersion}{Environment.NewLine}" +
                $"Context={result.ContextSize}{Environment.NewLine}" +
                $"Folders={result.FolderCount}{Environment.NewLine}" +
                $"Tools={result.ToolCount}{Environment.NewLine}");
            return result.FolderCount > 0 && result.ToolCount == 0 ? 2 : 0;
        }
        catch (Exception exception)
        {
            if (server is not null)
            {
                var logPath = Path.Combine(server.ProjectRoot, "logs", "desktop-smoke-test.log");
                File.WriteAllText(logPath, "FAIL" + Environment.NewLine + exception);
            }
            return 1;
        }
        finally
        {
            server?.Dispose();
        }
    }
}
