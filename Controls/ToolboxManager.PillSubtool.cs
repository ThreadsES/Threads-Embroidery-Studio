using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using System.Collections.Generic;
using System.Diagnostics;

namespace ThreadsES.Controls
{
    public partial class ToolboxManager
    {
        // State for smoothing pill rotation transitions
        private readonly Dictionary<Border,(double bx,double by)> _prevBoundaryOffset = new();

        // Build the pill subtool UI (narrower, center line) and wire events
        private void CreatePillSubtool(Border orbitNode, int paletteIndex)
        {
            double sliderMin = 0;
            double sliderMax = 100;

            var slider = new Slider
            {
                Minimum=sliderMin, Maximum=sliderMax, Value=sliderMin,
                WidthRequest=SliderSubtoolWidth,
                HeightRequest=20,
                MinimumTrackColor=Colors.Transparent,
                MaximumTrackColor=Colors.Transparent,
                ThumbColor=Colors.Transparent,
                HorizontalOptions=LayoutOptions.Center,
                Margin=new Thickness(0),
                ZIndex=0
            };
            // Hide native slider visuals (we draw the track and provide a separate thumb handle)
            //slider.Opacity = 0;
            //slider.InputTransparent = true;
            // Keep native slider interactive (transparent thumb) so it handles touch input.
            slider.Opacity = 0;
            slider.InputTransparent = false;

            var valueLabel = new Label
            {
                Text="0", FontSize=12, TextColor=Colors.Black,
                HorizontalTextAlignment=TextAlignment.Center,
                VerticalTextAlignment=TextAlignment.Center,
                FontAttributes=FontAttributes.Bold,
                InputTransparent=true
            };

            // Widest text among extremes
            string widest = sliderMax.ToString();
            if(sliderMin.ToString().Length > widest.Length) widest = sliderMin.ToString();
            var measureLabel = new Label { Text=widest, FontSize=valueLabel.FontSize, FontAttributes=valueLabel.FontAttributes };
            var measuredSize = measureLabel.Measure(double.PositiveInfinity,double.PositiveInfinity);
            double thumbWidth = System.Math.Ceiling(measuredSize.Width + 16); // horizontal padding
            double thumbHeight = System.Math.Ceiling(measuredSize.Height + 8); // vertical padding
            if(thumbWidth < 36) thumbWidth = 36;
            if(thumbHeight < 22) thumbHeight = 22;
            if(thumbWidth > 120) thumbWidth = 120;
            if(thumbHeight > 36) thumbHeight = 36;

            // No margin on slider; overlay.Padding will reserve space for labels
            double inset = thumbWidth/2.0; // computed but not applied to slider

            var thumbHandle = new Border
            {
                WidthRequest=thumbWidth,
                HeightRequest=thumbHeight,
                Background=Colors.White,
                StrokeThickness=0,
                StrokeShape=new RoundRectangle{ CornerRadius=new CornerRadius(thumbHeight/2.0) },
                Content=valueLabel,
                ZIndex=2,
                Shadow=new Shadow{ Opacity=0.20f, Radius=4f }
            };

            // Center line drawable spanning full slider width minus travel insets
            var lineDrawable = new LineDrawable { LineColor = Colors.Black.WithAlpha(0.15f), LineThickness = 3f };
            var centerLineView = new GraphicsView
            {
                Drawable = lineDrawable,
                HeightRequest = 4,
                HorizontalOptions = LayoutOptions.Fill,
                VerticalOptions = LayoutOptions.Center,
                Margin = new Thickness(0), // no extra margin; we handle inset inside drawable
                ZIndex = 1,
                InputTransparent = true
            };

            // Single visible thumb (white rounded handle) should act as both display and drag handle.
            // Use a Grid for the visual track (centerLineView + hidden slider) and an AbsoluteLayout overlay
            // on top to position the thumb absolutely.
            var overlay = new Grid { HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center, Padding = new Thickness(0) };
            // visual track elements
            overlay.Children.Add(centerLineView);
            overlay.Children.Add(slider);
            // thumb layer sits on top and provides absolute positioning for the handle
            var thumbLayer = new AbsoluteLayout { HorizontalOptions = LayoutOptions.Fill, VerticalOptions = LayoutOptions.Fill };
            thumbLayer.Children.Add(thumbHandle);
            overlay.Children.Add(thumbLayer);

            void UpdateLineDrawable()
            {
                // Use overlay padding as the left/right visual inset so track does not draw under labels
                double trackInset = overlay.Padding.Left;
                lineDrawable.TrackInset = (float)trackInset;
                lineDrawable.ThumbHalf = (float)(thumbHandle.WidthRequest / 2.0);
                centerLineView.Invalidate();
            }

            slider.ValueChanged += (_, e) =>
            {
                valueLabel.Text = ((int)e.NewValue).ToString();
                PositionThumbCircle(slider, thumbHandle, overlay);
                UpdateLineDrawable();
            };
            slider.SizeChanged += (_, _) => { PositionThumbCircle(slider, thumbHandle, overlay); UpdateLineDrawable(); };
            overlay.SizeChanged += (_, _) => { PositionThumbCircle(slider, thumbHandle, overlay); UpdateLineDrawable(); };
            UpdateLineDrawable();

            var thumbPan = new PanGestureRecognizer();
            double startValue = 0; double usable = 0; double range = 0;
            thumbPan.PanUpdated += (_, e) =>
            {
                switch (e.StatusType)
                {
                    case GestureStatus.Started:
                        startValue = slider.Value;
                        // Compute usable visual width inside padding so dragging maps exactly to displayed track
                        double visualInner = (overlay.Width > 0 ? overlay.Width : (slider.Width > 0 ? slider.Width : SliderSubtoolWidth)) - overlay.Padding.Left - overlay.Padding.Right;
                        usable = System.Math.Max(1, visualInner - thumbHandle.WidthRequest);
                        range = slider.Maximum - slider.Minimum;
                        break;
                    case GestureStatus.Running:
                        if (usable <= 0 || range <= 0) return;
                        double deltaRatio = e.TotalX / usable;
                        double newValue = startValue + deltaRatio * range;
                        if (newValue < slider.Minimum) newValue = slider.Minimum;
                        if (newValue > slider.Maximum) newValue = slider.Maximum;
                        slider.Value = newValue;
                        break;
                }
            };
            thumbHandle.GestureRecognizers.Add(thumbPan);

            // Allow dragging on the track area (overlay) to move the slider as well.
            var trackPan = new PanGestureRecognizer();
            double trackStartValue = 0;
            trackPan.PanUpdated += (_, e) =>
            {
                switch (e.StatusType)
                {
                    case GestureStatus.Started:
                        trackStartValue = slider.Value;
                        break;
                    case GestureStatus.Running:
                        // Map gesture X relative to overlay inner area
                        double innerWidth = System.Math.Max(1, overlay.Width - overlay.Padding.Left - overlay.Padding.Right - thumbHandle.WidthRequest);
                        double delta = e.TotalX;
                        double deltaRatio2 = delta / innerWidth;
                        double newVal2 = trackStartValue + deltaRatio2 * (slider.Maximum - slider.Minimum);
                        newVal2 = System.Math.Max(slider.Minimum, System.Math.Min(slider.Maximum, newVal2));
                        slider.Value = newVal2;
                        break;
                }
            };
            overlay.GestureRecognizers.Add(trackPan);

            // Tap to set slider value at tap location - placeholder (TapGestureRecognizer doesn't provide coordinates reliably)
            var trackTap = new TapGestureRecognizer();
            trackTap.Tapped += (s, a) => { /* no-op */ };
            overlay.GestureRecognizers.Add(trackTap);

            var leftLabel=new Label{ Text="Size:", FontSize=12, FontAttributes=FontAttributes.Bold, VerticalTextAlignment=TextAlignment.Center, Margin=new Thickness(10,0,6,0) };
            var unitLabel=new Label{ Text="mm", FontSize=12, FontAttributes=FontAttributes.Bold, VerticalTextAlignment=TextAlignment.Center, Margin=new Thickness(6,0,10,0) };

            // Measure label widths so we can inset the center overlay and prevent track/slider drawing under the labels
            var leftMeasured = leftLabel.Measure(double.PositiveInfinity, double.PositiveInfinity);
            var unitMeasured = unitLabel.Measure(double.PositiveInfinity, double.PositiveInfinity);
            double leftLabelWidth = System.Math.Ceiling(leftMeasured.Width + leftLabel.Margin.Left + leftLabel.Margin.Right);
            double unitLabelWidth = System.Math.Ceiling(unitMeasured.Width + unitLabel.Margin.Left + unitLabel.Margin.Right);

            var row = new Grid
            {
                ColumnDefinitions=new ColumnDefinitionCollection
                {
                    new ColumnDefinition{Width=GridLength.Auto},
                    new ColumnDefinition{Width=GridLength.Star},
                    new ColumnDefinition{Width=GridLength.Auto}
                },
                VerticalOptions=LayoutOptions.Center
            };
            row.Children.Add(leftLabel);
            Grid.SetColumn(overlay,1); row.Children.Add(overlay);
            Grid.SetColumn(unitLabel,2); row.Children.Add(unitLabel);

            // Add padding to overlay so center line and thumb do not overlap left/right labels
            // small extra gap of 6 logical pixels
            overlay.Padding = new Thickness(leftLabelWidth + 6, 0, unitLabelWidth + 6, 0);

            // Make the slider fill the inner overlay area so touch region aligns with visual track
            slider.HorizontalOptions = LayoutOptions.Fill;
            // Do not set explicit WidthRequest or Margin — let the layout size the slider to the overlay area.

            var subContent = new VerticalStackLayout{ Spacing=2, Children={ row }, HorizontalOptions=LayoutOptions.Center };

            // Compute pill height minimal: max of thumbHeight + 8 vs baseline
            double pillHeight = System.Math.Max(thumbHeight + 8, 32);

            Border sub = new Border();
            sub.WidthRequest = SliderSubtoolWidth;
            sub.HeightRequest = pillHeight;
            // subtools should match orbit color (variant)
            sub.Background = new SolidColorBrush(GetVariantColor(paletteIndex));
            sub.Stroke = GetVariantColor(paletteIndex);
            sub.StrokeThickness = 1;
            sub.StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(pillHeight / 2.0) };
            sub.Opacity = 0;
            sub.Content = subContent;
            // tighter padding for narrower pill and better centerline alignment
            sub.Padding = new Thickness(6, 4);
            sub.HorizontalOptions = LayoutOptions.Center;
            sub.ZIndex = 3;

            subtoolMap[orbitNode] = sub;
            // attach size changed handler to invalidate sampling cache when sub changes size
            EventHandler sizeChanged = (_, __) => InvalidateSubtoolBoundaryCache(sub);
            sub.SizeChanged += sizeChanged;
            _subtoolSizeChangedHandlers[sub] = sizeChanged;
            SafeAdd(sub);
        }

        private void CreateMultiIconSubtool(Border orbitNode, int paletteIndex)
        {
            // Type 2: fixed set of sub-icons replacing slider. Reuse pill visuals with dynamic sizing.
            int count = 5; // initial test count

            // Measure widest label (use last one assuming S{count} widest)
            var sampleLabel = new Label { Text = $"S{count}", FontSize = 13, FontAttributes = FontAttributes.Bold, Padding = new Thickness(0) };
            var sampleSize = sampleLabel.Measure(double.PositiveInfinity, double.PositiveInfinity);
            double labelTextWidth = sampleSize.Width;
            double slotHPad = 12; // horizontal padding inside each slot border
            double slotVPad = 6;  // vertical padding for better height
            double slotStrokeExtra = 2; // stroke thickness allowance
            double slotWidth = System.Math.Ceiling(labelTextWidth + slotHPad*2 + slotStrokeExtra);
            double slotHeight = System.Math.Ceiling(sampleSize.Height + slotVPad*2 + slotStrokeExtra);

            // Compute pill height (ensure roomy) and width from content
            double pillHeight = System.Math.Max(slotHeight + 12, 44); // add breathing room, slightly larger

            // Ensure slot height fits comfortably inside pill
            slotHeight = System.Math.Min(slotHeight, pillHeight - 8);
            if(slotHeight < 20) slotHeight = 20;
            // Recompute corner radius and slot width safety
            double slotCorner = slotHeight/2.5;
            slotWidth = System.Math.Max(slotWidth, slotHeight); // ensure roughly square slots

            // Measure left label
            var tempLeft = new Label { Text = "Select:", FontSize = 12, FontAttributes = FontAttributes.Bold };
            var leftSize = tempLeft.Measure(double.PositiveInfinity, double.PositiveInfinity);
            double leftWidth = System.Math.Ceiling(leftSize.Width + 4);

            double spacing = 8; // slightly larger spacing
            double iconsWidth = slotWidth * count + spacing * (count - 1);
            double internalPad = 16; // padding left/right inside pill
            double desiredWidth = leftWidth + iconsWidth + internalPad * 2;
            double minWidth = 180; double maxWidth = 420;
            double pillWidth = System.Math.Max(minWidth, System.Math.Min(desiredWidth, maxWidth));

            var iconRow = new Grid
            {
                ColumnDefinitions = new ColumnDefinitionCollection(),
                RowDefinitions = new RowDefinitionCollection{ new RowDefinition{ Height=GridLength.Auto } },
                ColumnSpacing = spacing,
                VerticalOptions = LayoutOptions.Center,
                HorizontalOptions = LayoutOptions.Center
            };
            for(int i=0;i<count;i++) iconRow.ColumnDefinitions.Add(new ColumnDefinition{ Width=GridLength.Auto });
            var selectedIndex = -1;
            for(int i=0;i<count;i++)
            {
                int localIndex = i;
                var lbl = new Label
                {
                    Text=$"S{localIndex+1}", FontSize=13, FontAttributes=FontAttributes.Bold,
                    HorizontalTextAlignment=TextAlignment.Center,
                    VerticalTextAlignment=TextAlignment.Center,
                    Padding=new Thickness(slotHPad, (slotHeight - sampleSize.Height)/2.0),
                    TextColor=Colors.Black
                };
                var slot = new Border
                {
                    WidthRequest=slotWidth,
                    HeightRequest=slotHeight,
                    // Use coordinated variant color for each palette
                    Background=new SolidColorBrush(GetVariantColor(paletteIndex)),
                    Stroke=GetVariantColor(paletteIndex),
                    StrokeThickness=1,
                    StrokeShape=new RoundRectangle{ CornerRadius=new CornerRadius(slotCorner) },
                    Content=lbl,
                    Margin=new Thickness(0),
                    VerticalOptions=LayoutOptions.Center,
                    Shadow=new Shadow{ Opacity=0.15f, Radius=4f }
                };
                slot.GestureRecognizers.Add(new TapGestureRecognizer{ Command = new Command(()=>
                {
                    if(selectedIndex == localIndex) return;
                    selectedIndex = localIndex;
                    // Update visual selection
                    for(int k=0;k<iconRow.Children.Count;k++)
                    {
                        if(iconRow.Children[k] is Border b)
                        {
                            var baseVar = GetVariantColor(paletteIndex);
                            var selVar = GetPastelInternal(paletteIndex, true); // darker variant
                            b.Background = new SolidColorBrush(k==selectedIndex ? selVar : baseVar);
                            b.Stroke = k==selectedIndex ? selVar : baseVar;
                        }
                    }
                })});
                Grid.SetColumn(slot,i); iconRow.Children.Add(slot);
            }
            var leftLabel=new Label{ Text="Select:", FontSize=12, FontAttributes=FontAttributes.Bold, VerticalTextAlignment=TextAlignment.Center, Margin=new Thickness(10,0,6,0) };
            var row = new Grid
            {
                ColumnDefinitions=new ColumnDefinitionCollection
                {
                    new ColumnDefinition{Width=GridLength.Auto},
                    new ColumnDefinition{Width=GridLength.Star}
                },
                VerticalOptions=LayoutOptions.Center
            };
            row.Children.Add(leftLabel);
            Grid.SetColumn(iconRow,1); row.Children.Add(iconRow);
            var subContent = new VerticalStackLayout{ Spacing=2, Children={ row }, HorizontalOptions=LayoutOptions.Center };
            var sub = new Border
            {
                WidthRequest = pillWidth,
                HeightRequest = pillHeight,
                Background = new SolidColorBrush(GetVariantColor(paletteIndex)),
                Stroke = GetVariantColor(paletteIndex),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(pillHeight / 2.0) },
                Opacity = 0,
                Content = subContent,
                Padding = new Thickness(internalPad / 2, 4),
                HorizontalOptions = LayoutOptions.Center,
                ZIndex = 3
            };
            subtoolMap[orbitNode]=sub;
            EventHandler sizeChanged = (_, __) => InvalidateSubtoolBoundaryCache(sub);
            sub.SizeChanged += sizeChanged;
            _subtoolSizeChangedHandlers[sub] = sizeChanged;
            SafeAdd(sub);
        }

        private void PositionThumbCircle(Slider slider, Border thumb, Grid overlay)
         {
            // Use overlay width (visual track) for positioning
            double trackW = overlay.Width > 0 ? overlay.Width : slider.Width;
            double range = slider.Maximum - slider.Minimum;
            if (range <= 0) return;
            double ratio = (slider.Value - slider.Minimum) / range;
            double leftInset = overlay?.Padding.Left ?? slider.Margin.Left;
            double rightInset = overlay?.Padding.Right ?? 0;
            double usableWidth = System.Math.Max(0, trackW - leftInset - rightInset - thumb.WidthRequest);
            double x = leftInset + ratio * usableWidth;
            // vertically center thumb inside overlay height
            double trackH = overlay.Height > 0 ? overlay.Height : thumb.HeightRequest;
            double y = System.Math.Max(0, (trackH - thumb.HeightRequest) / 2.0);
            AbsoluteLayout.SetLayoutBounds(thumb, new Rect(x, y, thumb.WidthRequest, thumb.HeightRequest));
         }
    }
}
