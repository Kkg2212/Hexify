using Avalonia.Controls.Primitives;

namespace Hexify.Controls;

/// <summary>Compact on/off switch with an optional label.</summary>
public sealed class Switch : ToggleButton
{
    protected override Type StyleKeyOverride => typeof(Switch);
}
