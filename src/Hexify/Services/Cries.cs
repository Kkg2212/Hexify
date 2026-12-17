using System.Diagnostics;
using PKHeX.Core;

namespace Hexify.Services;

/// <summary>Plays a Pokémon's cry from the user's sounds folder, using the player built into each system.</summary>
public static class Cries
{
    private static Process? _current;
    /// <summary>Set by the tests, so pressing every button never makes a sound.</summary>
    public static bool Silent { get; set; }

    public static string? Find(PKM pk)
    {
        var dir = Session.Current.Settings.LocalResources.GetCryPath();
        if (!Directory.Exists(dir))
            return null;
        // Same file names as PKHeX: species, optionally "-form", with the species alone as fallback.
        var name = pk is { Species: (int)Species.Urshifu, Form: 1 } ? "892-1"
            : Sprites.SpriteNames.GetResourceName(pk.Species, pk.Form, 0, 0, pk.Context, false)[1..].Replace('_', '-');
        return new[] { $"{name}.wav", $"{pk.Species}.wav", $"{name}.mp3", $"{pk.Species}.mp3" }.Select(f => Path.Combine(dir, f)).FirstOrDefault(File.Exists);
    }

    public static void Play(PKM pk)
    {
        if (Find(pk) is { } file)
            PlayFile(file);
    }

    /// <summary>Plays a sound file, stopping any sound still playing.</summary>
    public static void PlayFile(string file)
    {
        if (Silent)
            return;
        try
        {
            if (_current is { HasExited: false })
                _current.Kill();
            var info = OperatingSystem.IsMacOS() ? new ProcessStartInfo("/usr/bin/afplay") { ArgumentList = { file } }
                : OperatingSystem.IsLinux() ? new ProcessStartInfo("paplay") { ArgumentList = { file } }
                : new ProcessStartInfo("powershell") { ArgumentList = { "-NoProfile", "-Command", "(New-Object Media.SoundPlayer $args[0]).PlaySync()", file }, CreateNoWindow = true };
            info.UseShellExecute = false;
            _current = Process.Start(info);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { } // no player available
    }
}
