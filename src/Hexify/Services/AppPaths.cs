namespace Hexify.Services;

/// <summary>Where Hexify keeps its own files. Override with HEXIFY_HOME (used by the tests so they never touch your real data).</summary>
public static class AppPaths
{
    public static string Root { get; set; } = Environment.GetEnvironmentVariable("HEXIFY_HOME") is { Length: > 0 } custom
        ? custom
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create), "Hexify");

    public static string Settings => Path.Combine(Root, "settings.json");
    public static string Ensure(string path) => Directory.CreateDirectory(path).FullName;
}
