using Hexify.Editors;
using PKHeX.Core;

namespace Hexify.Tests;

/// <summary>
/// Screenshots of every save tool in the real window, for checking layouts by eye. Off unless HEXIFY_TOOL_SHOTS is set,
/// for example "E,FR" for every tool of those games or "E:frontier3" for one. Pictures go to artifacts/shots/tools.
/// </summary>
[Trait("Suite", "ToolShots")]
public class ToolShotTests
{
    [Fact]
    public Task Tools() => Ux.Run(async () =>
    {
        if (Environment.GetEnvironmentVariable("HEXIFY_TOOL_SHOTS") is not { Length: > 0 } spec)
            return;
        var folder = Directory.CreateDirectory(Path.Combine(Ux.Shots, "tools")).FullName;
        var dark = Environment.GetEnvironmentVariable("HEXIFY_TOOL_SHOTS_LIGHT") is not { Length: > 0 };
        // HEXIFY_TOOL_SHOTS_SIZE="1100x700" checks how pages fit a smaller window.
        var size = (Environment.GetEnvironmentVariable("HEXIFY_TOOL_SHOTS_SIZE") ?? "1440x900").Split('x').Select(double.Parse).ToArray();
        foreach (var part in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var bits = part.Split(':');
            var game = Enum.Parse<GameVersion>(bits[0]);
            var sav = game == GameVersion.X ? ScreenTests.LoadXY() : SampleSaves.Make(game);
            var shell = await ScreenTests.Launch(sav, dark, size[0], size[1]);
            foreach (var tool in EditorRegistry.All.Where(t => t.Available(sav) && (bits.Length < 2 || t.Id == bits[1])))
            {
                shell.Navigate("tool:" + tool.Id);
                await Ux.Settle(4);
                var path = await Ux.Shot(shell, $"tools/{game}-{tool.Id}", 1);
                TestContext.Current.SendDiagnosticMessage(path);
            }
            Services.Session.Current.FlushPage = null;
            shell.Close();
        }
        Assert.True(Directory.Exists(folder));
    });
}
