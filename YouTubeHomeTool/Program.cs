using Avalonia;
using System;

namespace YouTubeHomeTool;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        var appDataDir = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "YouTubeHomeTool");
        if (!System.IO.Directory.Exists(appDataDir))
        {
            try { System.IO.Directory.CreateDirectory(appDataDir); } catch { }
        }
        var logPath = System.IO.Path.Combine(appDataDir, "crash.log");

        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
        {
            try { System.IO.File.AppendAllText(logPath, $"[UnhandledException] {DateTime.Now}: {e.ExceptionObject}\n"); } catch { }
        };

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            try { System.IO.File.AppendAllText(logPath, $"[MainException] {DateTime.Now}: {ex}\n"); } catch { }
            throw;
        }
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
}
