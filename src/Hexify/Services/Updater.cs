using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace Hexify.Services;

public enum UpdateStatus
{
    /// <summary>Nothing has been checked yet.</summary>
    Idle,
    Checking,
    UpToDate,
    /// <summary>There is a newer version. Nothing is downloaded until the user says so (<see cref="Updater.Fetch"/>).</summary>
    Available,
    Downloading,
    /// <summary>Downloaded and verified. Installed when the app closes.</summary>
    Ready,
    /// <summary>There is a newer version, but this copy can't replace itself.</summary>
    Manual,
    Failed,
}

/// <summary>A published version that fits this computer.</summary>
public sealed record UpdateInfo(Version Version, string Page, string FileName, string Url, string Sha256);

/// <summary>
/// Keeps the app current from the project's GitHub releases. Once the user agrees, the package is downloaded and checked against the SHA-256 GitHub publishes,
/// unpacked next to the settings, and put in place by the new version itself once this one has closed (<see cref="Apply"/>).
/// </summary>
public static class Updater
{
    public const string ProjectPage = "https://github.com/krishnav2007/Hexify";
    public const string ApplyArgument = "--apply-update", UpdateNowArgument = "--update-now";
    private const string LatestRelease = "https://api.github.com/repos/krishnav2007/Hexify/releases/latest";
    private static readonly StringComparison PathCase = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    public static Version Current { get; } = Normalize(typeof(Updater).Assembly.GetName().Version ?? new Version(0, 0, 0));
    public static UpdateStatus State { get; private set; }
    public static UpdateInfo? Update { get; private set; }
    public static string? Problem { get; private set; }
    public static int Percent { get; private set; }
    /// <summary>Open the app again after installing. Set by "Restart to update", not when the user simply quits.</summary>
    public static bool RestartAfterInstall { get; set; }
    /// <summary>Raised on the thread that started the check.</summary>
    public static event Action? Changed;

    private static string ErrorFile => Path.Combine(AppPaths.Updates, "failed.txt");
    private static string Staged(Version v) => Path.Combine(AppPaths.Updates, v.ToString(3));

    private static void Set(UpdateStatus state, string? problem = null)
    {
        (State, Problem) = (state, problem);
        Changed?.Invoke();
    }

    /// <summary>Puts the updater in a state without a network, for the interface tests.</summary>
    internal static void Preview(UpdateStatus state, UpdateInfo? update, string? problem = null, int percent = 0)
    {
        (Update, Percent) = (update, percent);
        Set(state, problem);
    }

    // Checking and downloading

    private static HttpClient Client()
    {
        var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Hexify", Current.ToString(3)));
        return http;
    }

    /// <summary>Looks for a newer version. Never throws: the result is in <see cref="State"/>.</summary>
    public static async Task Run()
    {
        if (State is UpdateStatus.Checking or UpdateStatus.Downloading or UpdateStatus.Ready)
            return;
        Set(UpdateStatus.Checking);
        await Guard(async () =>
        {
            using var http = Client();
            var feed = Environment.GetEnvironmentVariable("HEXIFY_UPDATE_FEED") is { Length: > 0 } custom ? custom : LatestRelease; // the override is for scripts/test-update.py
            using var response = await http.GetAsync(feed);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                Set(UpdateStatus.Failed, "No published version was found.");
                return;
            }
            response.EnsureSuccessStatusCode();
            Update = Parse(await response.Content.ReadAsStringAsync(), PackageSuffix);
            if (Update is null || Update.Version <= Current)
            {
                Set(UpdateStatus.UpToDate);
                return;
            }
            Set(InstallLocation() is null || FailedBefore(Update.Version) ? UpdateStatus.Manual : UpdateStatus.Available);
        });
    }

    /// <summary>Downloads and unpacks the version that <see cref="Run"/> found. Never throws: the result is in <see cref="State"/>.</summary>
    public static async Task Fetch()
    {
        if (State is not (UpdateStatus.Available or UpdateStatus.Failed) || Update is not { } update || update.Version <= Current)
            return;
        Percent = 0;
        Set(UpdateStatus.Downloading);
        await Guard(async () =>
        {
            if (!Directory.Exists(Staged(update.Version)))
            {
                using var http = Client();
                await Prepare(http, update);
            }
            Set(UpdateStatus.Ready);
        });
    }

    private static async Task Guard(Func<Task> work)
    {
        try { await work(); }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or InvalidDataException or JsonException or OperationCanceledException or System.ComponentModel.Win32Exception)
        {
            Trace.WriteLine($"Update failed: {ex}");
            Set(UpdateStatus.Failed, ex is HttpRequestException { StatusCode: null } ? "Couldn't reach GitHub. Check your internet connection." : ex.Message);
        }
    }

    /// <summary>The end of the release file this computer needs.</summary>
    public static string PackageSuffix => OperatingSystem.IsWindows() ? "-Windows.zip"
        : OperatingSystem.IsMacOS() ? RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "-Mac-AppleSilicon.dmg" : "-Mac-Intel.dmg"
        : "-unsupported";

    /// <summary>Reads GitHub's description of a release. Null when it has no usable, checksummed package for this computer.</summary>
    public static UpdateInfo? Parse(string json, string suffix)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        if (!Version.TryParse(r.GetProperty("tag_name").GetString()?.TrimStart('v'), out var version))
            return null;
        foreach (var a in r.GetProperty("assets").EnumerateArray())
        {
            var name = a.GetProperty("name").GetString() ?? "";
            if (!name.EndsWith(suffix, StringComparison.Ordinal) || name != Path.GetFileName(name))
                continue;
            if (!a.TryGetProperty("digest", out var digest) || digest.GetString() is not { } sum || !sum.StartsWith("sha256:", StringComparison.Ordinal))
                continue;
            return new(Normalize(version), $"{ProjectPage}/releases/tag/v{version}", name, a.GetProperty("browser_download_url").GetString()!, sum[7..]);
        }
        return null;
    }

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    private static async Task Prepare(HttpClient http, UpdateInfo update)
    {
        var work = AppPaths.Ensure(Path.Combine(AppPaths.Updates, $"tmp-{Guid.NewGuid():N}"));
        try
        {
            var package = Path.Combine(work, update.FileName);
            await Download(http, update, package);
            var unpacked = AppPaths.Ensure(Path.Combine(work, "app"));
            await Task.Run(() => Unpack(package, unpacked));
            if (!File.Exists(Executable(Path.Combine(unpacked, AppFolder))))
                throw new InvalidDataException("The downloaded package doesn't contain the app.");
            if (!Directory.Exists(Staged(update.Version)))
                Directory.Move(unpacked, Staged(update.Version)); // appears complete or not at all
        }
        finally { TryDelete(work); }
    }

    private static async Task Download(HttpClient http, UpdateInfo update, string path)
    {
        using var response = await http.GetAsync(update.Url, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength ?? 0;
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var from = await response.Content.ReadAsStreamAsync())
        await using (var to = File.Create(path))
        {
            var buffer = new byte[1 << 17];
            long done = 0;
            while (true)
            {
                using var stalled = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                int n = await from.ReadAsync(buffer, stalled.Token);
                if (n == 0)
                    break;
                sha.AppendData(buffer, 0, n);
                await to.WriteAsync(buffer.AsMemory(0, n));
                done += n;
                var percent = total == 0 ? 0 : (int)(done * 100 / total);
                if (percent != Percent)
                {
                    Percent = percent;
                    Changed?.Invoke();
                }
            }
        }
        if (!Convert.ToHexString(sha.GetHashAndReset()).Equals(update.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The download was damaged, so it was thrown away. Try again later.");
    }

    private static void Unpack(string package, string into)
    {
        if (!OperatingSystem.IsMacOS())
        {
            ZipFile.ExtractToDirectory(package, into);
            return;
        }
        var mount = into + "-mount";
        Directory.CreateDirectory(mount);
        Tool("/usr/bin/hdiutil", "attach", "-nobrowse", "-readonly", "-noautoopen", "-mountpoint", mount, package);
        try { Tool("/usr/bin/ditto", Path.Combine(mount, AppFolder), Path.Combine(into, AppFolder)); }
        finally { Tool("/usr/bin/hdiutil", "detach", "-force", mount); }
        Tool("/usr/bin/codesign", "--verify", "--deep", "--strict", Path.Combine(into, AppFolder));
    }

    private static void Tool(string file, params string[] args)
    {
        using var p = Process.Start(new ProcessStartInfo(file, args) { RedirectStandardOutput = true, RedirectStandardError = true })!;
        var output = p.StandardOutput.ReadToEndAsync();
        var error = p.StandardError.ReadToEnd();
        p.WaitForExit();
        _ = output.Result;
        if (p.ExitCode != 0)
            throw new IOException($"{Path.GetFileName(file)} failed: {error.Trim()}");
    }

    // Installing

    private static string AppFolder => OperatingSystem.IsMacOS() ? "Hexify.app" : "Hexify";
    private static string Executable(string app) => OperatingSystem.IsMacOS() ? Path.Combine(app, "Contents", "MacOS", "Hexify") : Path.Combine(app, "Hexify.exe");

    /// <summary>The .app bundle or Windows folder this process runs from; null for anything that isn't a packaged copy.</summary>
    private static string? PackagedApp()
    {
        var dir = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        if (OperatingSystem.IsWindows())
            return File.Exists(Path.Combine(dir, "Hexify.exe")) && File.Exists(Path.Combine(dir, "coreclr.dll")) ? dir : null;
        var bundle = Path.GetDirectoryName(Path.GetDirectoryName(dir));
        return OperatingSystem.IsMacOS() && bundle?.EndsWith(".app", PathCase) == true ? bundle : null;
    }

    /// <summary>What to replace, or null when it can't be: a development build, the disk image itself, or a folder without write access.</summary>
    private static string? InstallLocation()
    {
        if (PackagedApp() is not { } app || app.Contains("/AppTranslocation/", StringComparison.Ordinal))
            return null;
        try
        {
            var probe = Path.Combine(OperatingSystem.IsMacOS() ? Path.GetDirectoryName(app)! : app, $".hexify-{Guid.NewGuid():N}");
            File.WriteAllBytes(probe, []);
            File.Delete(probe);
            return app;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The app can't be replaced while a second copy is using it.</summary>
    public static bool OtherCopyRunning()
    {
        var others = Process.GetProcessesByName("Hexify");
        try { return others.Any(p => p.Id != Environment.ProcessId); }
        finally { foreach (var p in others) p.Dispose(); }
    }

    /// <summary>Call while closing: hands over to the prepared version, which waits for this process to end. False when there was nothing to do.</summary>
    public static bool InstallOnExit()
    {
        if (State != UpdateStatus.Ready || Update is null || InstallLocation() is not { } target || OtherCopyRunning())
            return false;
        var app = Path.Combine(Staged(Update.Version), AppFolder);
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Executable(app), [ApplyArgument, target, Environment.ProcessId.ToString(), RestartAfterInstall ? "restart" : "quit"]) { WorkingDirectory = Staged(Update.Version) });
            return p is not null;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Fail(Update.Version, ex);
            return false;
        }
    }

    /// <summary>Runs in the new version: waits for the old one to close, then replaces it. Arguments: target, process id, "restart" or "quit".</summary>
    public static int Apply(string[] args)
    {
        if (args.Length != 3 || !int.TryParse(args[1], out var id) || PackagedApp() is not { } source)
            return 2;
        var target = args[0];
        int result = 0;
        try
        {
            try
            {
                using var old = Process.GetProcessById(id);
                if (!old.WaitForExit(TimeSpan.FromMinutes(1)))
                    throw new IOException("The previous version didn't close.");
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { } // already closed
            if (OperatingSystem.IsMacOS()) ReplaceBundle(source, target);
            else ReplaceFiles(source, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Fail(Current, ex);
            result = 1;
        }
        if (args[2] == "restart")
        {
            using var p = OperatingSystem.IsMacOS() ? Process.Start("/usr/bin/open", ["-n", target])
                : Process.Start(new ProcessStartInfo(Executable(target)) { WorkingDirectory = target });
        }
        return result;
    }

    private static void ReplaceBundle(string source, string target)
    {
        var parent = Path.GetDirectoryName(target)!;
        string fresh = Path.Combine(parent, ".Hexify-new.app"), old = Path.Combine(parent, ".Hexify-old.app");
        TryDelete(fresh);
        TryDelete(old);
        try
        {
            Tool("/usr/bin/ditto", source, fresh);
            Directory.Move(target, old);
            try { Directory.Move(fresh, target); }
            catch { Directory.Move(old, target); throw; }
        }
        finally { TryDelete(fresh); }
        TryDelete(old);
    }

    /// <summary>Copies every file over the old one. Files that aren't part of the app are left alone, and a failure puts everything back.</summary>
    public static void ReplaceFiles(string source, string target)
    {
        var backup = Path.Combine(target, ".update-backup");
        TryDelete(backup);
        var done = new List<(string File, string? Old)>();
        try
        {
            foreach (var from in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(source, from);
                string to = Path.Combine(target, relative), old = Path.Combine(backup, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                if (File.Exists(to))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(old)!);
                    Retry(() => File.Move(to, old));
                    done.Add((to, old));
                }
                else
                {
                    done.Add((to, null));
                }
                Retry(() => File.Copy(from, to, true));
            }
        }
        catch
        {
            foreach (var (file, old) in Enumerable.Reverse(done))
            {
                if (old is not null) File.Move(old, file, true);
                else File.Delete(file);
            }
            throw;
        }
        TryDelete(backup);
    }

    /// <summary>Virus scanners briefly lock new files on Windows.</summary>
    private static void Retry(Action action)
    {
        for (int i = 0; ; i++)
        {
            try { action(); return; }
            catch (Exception ex) when (i < 8 && ex is (IOException or UnauthorizedAccessException) and not FileNotFoundException) { Thread.Sleep(OperatingSystem.IsWindows() ? 250 : 10); }
        }
    }

    // Housekeeping

    private static void Fail(Version version, Exception ex)
    {
        try
        {
            AppPaths.Ensure(AppPaths.Updates);
            File.WriteAllText(ErrorFile, $"{version.ToString(3)}\n{ex}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Trace.WriteLine($"Update failed: {ex}"); }
    }

    /// <summary>A version that couldn't be installed isn't tried again by itself; the user gets a download link instead.</summary>
    private static bool FailedBefore(Version version)
    {
        try { return File.Exists(ErrorFile) && File.ReadLines(ErrorFile).FirstOrDefault() == version.ToString(3); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Removes downloads that are installed, or were interrupted.</summary>
    public static void CleanUp()
    {
        if (!Directory.Exists(AppPaths.Updates))
            return;
        foreach (var dir in Directory.EnumerateDirectories(AppPaths.Updates))
        {
            var name = Path.GetFileName(dir);
            if (Version.TryParse(name, out var v) ? v <= Current : name.StartsWith("tmp-", StringComparison.Ordinal) && Directory.GetCreationTimeUtc(dir) < DateTime.UtcNow.AddDays(-1))
                TryDelete(dir);
        }
    }

    private static void TryDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.WriteLine($"Could not remove {dir}: {ex.Message}"); }
    }

    /// <summary>Updates without opening a window. Exit code: 0 installing, 1 failed, 3 nothing to install.</summary>
    public static async Task<int> UpdateNow()
    {
        await Run();
        if (State == UpdateStatus.Available)
            await Fetch();
        Console.WriteLine($"{Current.ToString(3)}: {State} {Update?.Version} {Problem}");
        return State switch { UpdateStatus.Ready => InstallOnExit() ? 0 : 1, UpdateStatus.UpToDate => 3, _ => 1 };
    }
}
