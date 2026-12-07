namespace EnhancedExplorer;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        // must happen before the first window is created; EE_THEME=Dark|Light|System overrides (for testing)
        var mode = Enum.TryParse<ThemeMode>(Environment.GetEnvironmentVariable("EE_THEME"), true, out var m) ? m : AppSettings.Load().Theme;
        Theme.Initialize(mode);
        Application.Run(new MainForm());
    }
}
