using System.Diagnostics;

namespace RepoForge;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            LogException("Windows Forms UI thread exception", e.Exception);
            ShowStartupError(e.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception exception)
                LogException("Unhandled application exception", exception);
            else
                LogMessage("Unhandled application exception: " + e.ExceptionObject);
        };

        try
        {
            ApplicationConfiguration.Initialize();
            Application.Run(new MainForm());
        }
        catch (Exception ex)
        {
            LogException("RepoForge failed to start", ex);
            ShowStartupError(ex);
        }
    }

    private static string LogPath
    {
        get
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(root, "RepoForge", "logs", "startup.log");
        }
    }

    private static void LogException(string heading, Exception exception) =>
        LogMessage(heading + Environment.NewLine + exception);

    private static void LogMessage(string message)
    {
        try
        {
            var directory = Path.GetDirectoryName(LogPath);
            if (!string.IsNullOrWhiteSpace(directory))
                Directory.CreateDirectory(directory);

            File.AppendAllText(
                LogPath,
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}{Environment.NewLine}{Environment.NewLine}");
        }
        catch
        {
            // Diagnostics must never cause a second startup failure.
        }
    }

    private static void ShowStartupError(Exception exception)
    {
        try
        {
            MessageBox.Show(
                "RepoForge could not start. The error details have been saved to:" +
                Environment.NewLine + Environment.NewLine + LogPath +
                Environment.NewLine + Environment.NewLine +
                exception.GetType().Name + ": " + exception.Message,
                "RepoForge — Startup error",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        catch
        {
            // The log remains available even if Windows cannot show a dialog.
        }
    }
}
