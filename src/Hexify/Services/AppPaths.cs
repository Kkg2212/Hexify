namespace Hexify.Services;

/// <summary>Where Hexify keeps its own files. Override with HEXIFY_HOME (used by the tests so they never touch your real data).</summary>
public static class AppPaths
{
    public static string Root { get; set; } = Environment.GetEnvironmentVariable("HEXIFY_HOME") is { Length: > 0 } custom
        ? custom
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create), "Hexify");

    public static string Settings => Path.Combine(Root, "settings.json");
    /// <summary>Downloaded versions waiting to be installed. Not in the roaming profile on Windows, because they are large.</summary>
    public static string Updates => OperatingSystem.IsWindows() && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HEXIFY_HOME"))
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Hexify", "updates")
        : Path.Combine(Root, "updates");
    public static string Ensure(string path) => Directory.CreateDirectory(path).FullName;
}
