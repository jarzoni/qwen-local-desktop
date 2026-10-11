using System.Threading;

namespace QwenDesktop;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Any(argument => string.Equals(argument, "--smoke-test", StringComparison.OrdinalIgnoreCase)))
        {
            return SmokeTest.RunAsync().GetAwaiter().GetResult();
        }

        using var singleInstance = new Mutex(true, "Local\\Qwen3.5Desktop-6D1C2BA7", out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "Qwen Desktop is already running.",
                "Qwen 3.5 Local",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return 0;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
        return 0;
    }
}
