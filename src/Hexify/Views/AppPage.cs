using Avalonia.Controls;

namespace Hexify.Views;

/// <summary>A screen shown in the main area.</summary>
public abstract class AppPage : UserControl
{
    public abstract string Title { get; }
    public virtual string? Subtitle => null;
    /// <summary>Buttons for the top bar.</summary>
    public virtual IEnumerable<Control> Actions => [];
    /// <summary>Called before the page is replaced.</summary>
    public virtual void Leaving() { }
    /// <summary>Whether the Pokémon editor is useful next to this page.</summary>
    public virtual bool ShowsEntity => true;
    public event Action? HeaderChanged;
    protected void RaiseHeaderChanged() => HeaderChanged?.Invoke();
}
