using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace ThreadsES.Controls;

public partial class DrawingSurface : ContentView
{
    private GraphicsView _rulerView;
    // Expose the ruler GraphicsView for external attachment/positioning
    public GraphicsView RulerView => _rulerView;

    public RulerDrawable RulerDrawable { get; private set; }

    public DrawingSurface()
    {
        // Build the UI in code to avoid XAML-generated initialization complexity
        RulerDrawable = new RulerDrawable();
        _rulerView = new GraphicsView { Drawable = RulerDrawable };

        var layout = new AbsoluteLayout();
        layout.Children.Add(_rulerView);
        // Use pixel bounds and update on size change rather than relying on AbsoluteLayout flags
        AbsoluteLayout.SetLayoutBounds(_rulerView, new Rect(0, 0, layout.Width, layout.Height));
        layout.SizeChanged += (_, __) =>
        {
            AbsoluteLayout.SetLayoutBounds(_rulerView, new Rect(0, 0, layout.Width, layout.Height));
        };

        Content = layout;
    }

    public void InvalidateRuler()
    {
        if (_rulerView != null && _rulerView.Handler != null)
            _rulerView.Invalidate();
    }
}
