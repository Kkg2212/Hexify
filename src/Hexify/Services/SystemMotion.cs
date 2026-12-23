using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Hexify.Services;

/// <summary>Reads the system's "reduce motion" setting, which Avalonia doesn't report.</summary>
public static partial class SystemMotion
{
    /// <summary>Whether the user asked their system for less motion. Quick on macOS and Windows; on Linux it starts a small program.</summary>
    public static bool Reduced()
    {
        try
        {
            if (OperatingSystem.IsMacOS()) return Mac();
            if (OperatingSystem.IsWindows()) return SystemParametersInfo(GetClientAreaAnimation, 0, out var animate, 0) != 0 && animate == 0;
            if (OperatingSystem.IsLinux()) return Gnome();
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException or System.ComponentModel.Win32Exception or IOException) { }
        return false;
    }

    private static bool Mac()
    {
        var workspace = objc_getClass("NSWorkspace");
        if (workspace == 0) // no window system in this process
            return false;
        var shared = objc_msgSend(workspace, sel_registerName("sharedWorkspace"));
        return shared != 0 && objc_msgSend_bool(shared, sel_registerName("accessibilityDisplayShouldReduceMotion")) != 0;
    }

    private static bool Gnome()
    {
        using var p = Process.Start(new ProcessStartInfo("gsettings") { ArgumentList = { "get", "org.gnome.desktop.interface", "enable-animations" }, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false });
        if (p is null || !p.WaitForExit(1500))
            return false;
        return p.StandardOutput.ReadToEnd().Trim() == "false";
    }

    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)] private static partial nint objc_getClass(string name);
    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)] private static partial nint sel_registerName(string name);
    [LibraryImport(ObjC)] private static partial nint objc_msgSend(nint target, nint selector);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] private static partial byte objc_msgSend_bool(nint target, nint selector);

    private const uint GetClientAreaAnimation = 0x1042;
    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW")] private static partial int SystemParametersInfo(uint action, uint param, out int value, uint flags);
}
