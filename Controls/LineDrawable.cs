using Microsoft.Maui.Graphics;

namespace ThreadsES.Controls;

internal sealed class LineDrawable : IDrawable
{
    public float TrackInset { get; set; } // pixels from each side where thumb center can reach
    public float ThumbHalf { get; set; } = 0f;
    public Color LineColor { get; set; } = Colors.Black;
    public float LineThickness { get; set; } = 2f;
    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        canvas.FillColor = Colors.Transparent;
        canvas.FillRectangle(dirtyRect);
        float y = dirtyRect.Height / 2f;
        float left = TrackInset + ThumbHalf; if(left < 0) left = 0;
        float right = dirtyRect.Width - (TrackInset + ThumbHalf); if(right < left) right = left;
        canvas.StrokeSize = LineThickness;
        canvas.StrokeColor = LineColor;
        canvas.DrawLine(left, y, right, y);
    }
}
