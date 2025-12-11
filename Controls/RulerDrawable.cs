using Microsoft.Maui.Graphics;
using Microsoft.Maui.Devices;
using ThreadsES; // global enum

namespace ThreadsES.Controls;

public sealed class RulerDrawable : IDrawable
{
    public bool Enabled { get; set; } = true;
    public RulerSides Sides { get; set; } = RulerSides.Top | RulerSides.Left; // default top & left only
    public float Thickness { get; set; } = 32f;
    public Color StripColor { get; set; } = Color.FromArgb("#F7F1AD");
    public Color LineColor { get; set; } = Color.FromArgb("#C0C0C0");
    public Color TickMajorColor { get; set; } = Colors.Black; // NEW
    public Color TickMinorColor { get; set; } = Colors.DarkGray; // NEW
    public int Divisions { get; set; } = 10; // NEW: major divisions per 100 mm span
    public int MmSpan { get; set; } = 500; // half range each side of center (raw span)
    // When set, the bottom `BottomInset` region is excluded from ruler drawing so rulers don't draw beneath overlays
    public float BottomInset { get; set; } = 0f;

    public void Draw(ICanvas canvas, RectF rect)
    {
        canvas.FillColor = Colors.White;
        canvas.FillRectangle(rect);
        if (Sides == RulerSides.None) return;

        float thickness = Thickness;
        // px per mm crude; allow scaling divisions by user preference
        float mmPxBase = (float)(DeviceDisplay.MainDisplayInfo.Density * 2.54); // ~px per mm
        // Adjust spacing using Divisions (higher Divisions => denser ticks)
        float mmPx = mmPxBase * (10f / System.Math.Max(1, Divisions));

        float centerX = rect.Width / 2f;
        // Adjust drawing area to exclude bottom inset (e.g., status bar) so rulers draw above it
        float effectiveHeight = rect.Height - BottomInset;
        float centerY = effectiveHeight / 2f;

        // Background strips
        // When disabled, render muted strips and borders without ticks to indicate inactive state.
        var stripColor = Enabled ? StripColor : StripColor.WithAlpha(0.35f);
        var lineColor = Enabled ? LineColor : LineColor.WithAlpha(0.35f);
        canvas.FillColor = stripColor;
        if (Sides.HasFlag(RulerSides.Top)) canvas.FillRectangle(0, 0, rect.Width, thickness);
        if (Sides.HasFlag(RulerSides.Left)) canvas.FillRectangle(0, 0, thickness, effectiveHeight);
        if (Sides.HasFlag(RulerSides.Right)) canvas.FillRectangle(rect.Width - thickness, 0, thickness, effectiveHeight);
        if (Sides.HasFlag(RulerSides.Bottom)) canvas.FillRectangle(0, effectiveHeight - thickness, rect.Width, thickness);

        // Border lines
        canvas.StrokeColor = lineColor; canvas.StrokeSize = 1f;
        if (Sides.HasFlag(RulerSides.Left)) canvas.DrawLine(thickness, 0, thickness, effectiveHeight);
        if (Sides.HasFlag(RulerSides.Top)) canvas.DrawLine(0, thickness, rect.Width, thickness);
        if (Sides.HasFlag(RulerSides.Right)) canvas.DrawLine(rect.Width - thickness, 0, rect.Width - thickness, effectiveHeight);
        if (Sides.HasFlag(RulerSides.Bottom)) canvas.DrawLine(0, effectiveHeight - thickness, rect.Width, effectiveHeight - thickness);

        canvas.FontColor = TickMajorColor;
        float fontSize = 11f;
        canvas.FontSize = fontSize;

        int span = MmSpan;
        float majorTickLen = 18f;
        float minorTickLen = 10f;

        // Helper local function to draw ticks horizontally (top/bottom) or vertically (left/right)
        void DrawHorizontal(float yOrigin, bool topSide)
        {
            for (int mm = -span; mm <= span; mm++)
            {
                float x = centerX + mm * mmPx;
                float leftBound = Sides.HasFlag(RulerSides.Left) ? thickness : 0;
                float rightBound = rect.Width - (Sides.HasFlag(RulerSides.Right) ? thickness : 0);
                if (x < leftBound || x > rightBound) continue;
                bool isCM = mm % 10 == 0;
                canvas.StrokeColor = isCM ? TickMajorColor : TickMinorColor;
                canvas.StrokeSize = isCM ? 2 : 1;
                float len = isCM ? majorTickLen : minorTickLen;
                if (topSide)
                {
                    canvas.DrawLine(x, 0, x, len);
                    if (isCM) canvas.DrawString(mm.ToString(), x - 8, thickness - 15, 40, 14, HorizontalAlignment.Left, VerticalAlignment.Top);
                }
                else // bottom
                {
                    // use effectiveHeight to avoid drawing into the bottom inset
                    canvas.DrawLine(x, effectiveHeight, x, effectiveHeight - len);
                    if (isCM) canvas.DrawString(mm.ToString(), x - 8, effectiveHeight - thickness + 4, 40, 14, HorizontalAlignment.Left, VerticalAlignment.Top);
                }
            }
        }

        void DrawVertical(float xOrigin, bool leftSide)
        {
            for (int mm = -span; mm <= span; mm++)
            {
                float y = centerY + mm * mmPx;
                float topBound = Sides.HasFlag(RulerSides.Top) ? thickness : 0;
                float bottomBound = effectiveHeight - (Sides.HasFlag(RulerSides.Bottom) ? thickness : 0);
                if (y < topBound || y > bottomBound) continue;
                bool isCM = mm % 10 == 0;
                canvas.StrokeColor = isCM ? TickMajorColor : TickMinorColor;
                canvas.StrokeSize = isCM ? 2 : 1;
                float len = isCM ? majorTickLen : minorTickLen;
                if (leftSide)
                {
                    canvas.DrawLine(0, y, len, y);
                    if (isCM)
                    {
                        // Move numeric label up by approximately half a character height so it sits above the thick line
                        float labelOffset = fontSize / 2f;
                        canvas.DrawString(mm.ToString(), thickness - 30, y - 8 - labelOffset, 40, 14, HorizontalAlignment.Left, VerticalAlignment.Top);
                    }
                }
                else // right
                {
                    canvas.DrawLine(rect.Width, y, rect.Width - len, y);
                    if (isCM)
                    {
                        // Move numeric label up by approximately half a character height so it sits above the thick line
                        float labelOffset = fontSize / 2f;
                        canvas.DrawString(mm.ToString(), rect.Width - thickness + 8, y - 8 - labelOffset, 40, 14, HorizontalAlignment.Left, VerticalAlignment.Top);
                    }
                }
            }
        }

        // Draw requested sides ticks only if enabled
        if (Enabled)
        {
            if (Sides.HasFlag(RulerSides.Top)) DrawHorizontal(0, true);
            if (Sides.HasFlag(RulerSides.Bottom)) DrawHorizontal(rect.Height - thickness, false);
            if (Sides.HasFlag(RulerSides.Left)) DrawVertical(0, true);
            if (Sides.HasFlag(RulerSides.Right)) DrawVertical(rect.Width - thickness, false);
        }
    }
}
