using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Storage;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ThreadsES.Icons;

namespace ThreadsES.Controls;

[System.Flags]
public enum RulerSides { None = 0, Top = 1, Left = 2, Bottom = 4, Right = 8 }

public enum DisplayMode { Basic, Full }

public partial class ToolboxManager
{
    // Fields (shared across partials)
    private readonly object layoutLock = new object();
    private readonly AbsoluteLayout mainLayout;
    private double screenWidth; private double screenHeight;
    private const double MinSize = 45; private const double MaxSize = 120; private double maxSizeOverride = 0;
    private double orbitIconSize = 50; private const double SlideUpTrigger = 40; private const double SlideUpMaxLift = 160;
    private const double SubtoolSize = 30; private const double SubtoolOrbitOffset = 8; private const double SliderSubtoolWidth = 160; private const double SliderSubtoolHeight = 70;
    private bool _isRebuildingOrbit = false;

    // Bottom status bar control
    private StatusBar? _bottomStatsBar;
    private const double BottomStatsBarHeight = StatusBar.BarHeight;
    // Option to show/hide the status bar (persisted)
    private bool showStatusBar = true;
    private const string PrefShowStatusBar = "TB_ShowStatusBar";

    // Rulers
    private bool rulersEnabled = true;
    private RulerSides activeRulers = RulerSides.Top | RulerSides.Left;
    private double rulerThickness = 32;
    private Color rulerColor = Colors.Gray;
    private int rulerDivisions = 10;
    // Optional ruler host / drawable to keep visual in sync
    private Microsoft.Maui.Controls.GraphicsView? _rulersHost;
    private RulerDrawable? _rulersDrawable;
    private DrawingSurface? _drawingSurfaceHost;

    // Collections for icons/orbits
    private readonly List<Border> icons = new List<Border>();
    private readonly HashSet<Border> maximizedIcons = new HashSet<Border>();
    private readonly Dictionary<Border, List<Border>> orbitIconMap = new Dictionary<Border, List<Border>>();
    private readonly Dictionary<Border, OrbitGroup> orbitGroups = new Dictionary<Border, OrbitGroup>();
    private readonly HashSet<Border> orbitVisible = new HashSet<Border>();
    private readonly Dictionary<Border, double> orbitAngleOffset = new Dictionary<Border, double>();

    // Subtool maps (used in partial file)
    private readonly Dictionary<Border, Border> subtoolMap = new Dictionary<Border, Border>();
    private readonly HashSet<Border> subtoolVisible = new HashSet<Border>();
    // Track SizeChanged handlers attached to subtools so we can unsubscribe and avoid leaks
    private readonly Dictionary<Border, EventHandler> _subtoolSizeChangedHandlers = new Dictionary<Border, EventHandler>();
    private readonly Dictionary<Border, Point> lastMaxPositions = new Dictionary<Border, Point>();
    private readonly Dictionary<Border, Point> dragStartPositions = new Dictionary<Border, Point>();
    private readonly Dictionary<Border, Point> bottomPositions = new Dictionary<Border, Point>();
    private readonly Dictionary<Border, Icons.IconEntry> iconCatalogMap = new Dictionary<Border, Icons.IconEntry>();
    private readonly Dictionary<Border, Icons.IconState> iconStateMap = new Dictionary<Border, Icons.IconState>();
    // Track pre-hover logical state and backgrounds for hover behavior
    private readonly Dictionary<Border, Icons.IconState> _preHoverState = new Dictionary<Border, Icons.IconState>();
    private readonly Dictionary<Border, Brush> _preHoverBackground = new Dictionary<Border, Brush>();

    // Fields (add saved positions)
    private readonly Dictionary<Border, Point> _savedMinPositions = new Dictionary<Border, Point>();

    private double orbitExtraDistance = 0.0;
    private static readonly string[] ToolNames = {"1","2","3","4","5","6","7","8","9","10","11","12"};

    private readonly int specialHideIndex = 11; // new 12th icon index
    private Border? specialHideIcon;

    public event Action? RulersChanged;

    // Persistence keys
    private const string PrefOrbitOffset = "TB_OrbitOffset"; private const string PrefRulersEnabled = "TB_RulersEnabled"; private const string PrefRulerSides = "TB_RulerSides"; private const string PrefRulerThickness = "TB_RulerThickness"; private const string PrefRulerDivisions = "TB_RulerDivisions"; private const string PrefDrawingFont = "TB_Drawing_FONT";

    private DisplayMode _displayMode = DisplayMode.Basic;

    public ToolboxManager(AbsoluteLayout layout, double width, double height)
    {
        mainLayout = layout;
        screenWidth = width;
        screenHeight = height;
        LoadPersistedSettings();
        CreateIcons();
        // create bottom stats bar
        CreateBottomStatsBar();
        UpdateDrawingSurfaceMargin();
        // Ensure we respond to layout size changes so icons arrange when page is measured
        if (mainLayout != null)
        {
            mainLayout.SizeChanged += (_, __) => Refresh(mainLayout.Width, mainLayout.Height);
            mainLayout.ChildAdded += (_, __) => UpdateDrawingSurfaceMargin();
            // If layout already measured, ensure initial arrangement
            if (mainLayout.Width > 0 && mainLayout.Height > 0)
            {
                Refresh(mainLayout.Width, mainLayout.Height);
            }
        }
    }

    // Attach the GraphicsView host and drawable so ToolboxManager can keep ruler visual in sync
    public void AttachRulersHost(Microsoft.Maui.Controls.GraphicsView host, RulerDrawable drawable)
    {
        _rulersHost = host;
        _rulersDrawable = drawable;
        // Ensure rulers drawn above status bar but below popups
        if (_rulersHost is VisualElement ve) ve.ZIndex = 1;
        UpdateRulersDrawable();
    }

    public void SetDisplayMode(DisplayMode mode)
    {
        if (_displayMode == mode) return;
        _displayMode = mode;
        RemoveAllToolboxElements();
        CreateIcons();
    }

    public DisplayMode GetDisplayMode() => _displayMode;

    private void RemoveAllToolboxElements()
    {
        foreach (var kv in orbitIconMap.ToList()) RemoveOrbitIcons(kv.Key);
    }

    // Public refresh method
    public void Refresh(double width, double height)
    {
        // Prefer actual layout size when available (avoids stale cached values)
        if (mainLayout != null && mainLayout.Width > 0 && mainLayout.Height > 0)
        {
            screenWidth = mainLayout.Width;
            screenHeight = mainLayout.Height;
        }
        else
        {
            screenWidth = width;
            screenHeight = height;
        }

        // Recompute positions only on actual layout changes or explicit requests
        ArrangeRow();
        RepositionMaximizedIcons();
        // Ensure orbit children reposition after maximized icons updated
        RefreshOrbitLayouts();
        // Position bottom stats bar after layout changes
        PositionBottomStatsBar();
    }

    // Safe add/remove
    private void SafeAdd(View v)
    {
        lock (layoutLock)
        {
            if (!mainLayout.Children.Contains(v))
            {
                // Ensure default ZIndex (keep lower than popups/dev options)
                if (v is VisualElement ve && ve.ZIndex == 0)
                {
                    ve.ZIndex = 0;
                }
                mainLayout.Children.Add(v);
                AbsoluteLayout.SetLayoutBounds(v, new Rect(-10000, -10000, v.WidthRequest, v.HeightRequest));
            }
        }
    }

    private void SafeRemove(View v)
    {
        lock (layoutLock)
        {
            if (mainLayout.Children.Contains(v)) mainLayout.Children.Remove(v);
        }
    }

    // Add a view and ensure it is topmost (drawn last). Use this for dev options and popups.
    public void SafeAddTop(View v)
    {
        lock (layoutLock)
        {
            if (!mainLayout.Children.Contains(v))
            {
                // assign very high ZIndex so popups/dev options reliably render above everything else
                if (v is VisualElement ve) ve.ZIndex = 10000;
                mainLayout.Children.Add(v);
                AbsoluteLayout.SetLayoutBounds(v, new Rect(-10000, -10000, v.WidthRequest, v.HeightRequest));
            }
            else
            {
                // already present - bring to front
                BringToFront(v);
            }
        }
    }

    // Bring an existing child to the front by increasing its ZIndex
    public void BringToFront(View v)
    {
        lock (layoutLock)
        {
            if (!mainLayout.Children.Contains(v)) return;
            if (v is VisualElement ve) ve.ZIndex = 10000;
        }
    }

    // Persistence
    public void SavePersistedSettings()
    {
        Preferences.Set(PrefOrbitOffset, orbitExtraDistance);
        Preferences.Set(PrefRulersEnabled, rulersEnabled);
        Preferences.Set(PrefRulerSides, (int)activeRulers);
        Preferences.Set(PrefRulerThickness, rulerThickness);
        Preferences.Set(PrefRulerDivisions, rulerDivisions);
        Preferences.Set(PrefShowStatusBar, showStatusBar);
    }

    public void LoadPersistedSettings()
    {
        if (Preferences.ContainsKey(PrefOrbitOffset)) orbitExtraDistance = Preferences.Get(PrefOrbitOffset, orbitExtraDistance);
        if (Preferences.ContainsKey(PrefRulersEnabled)) rulersEnabled = Preferences.Get(PrefRulersEnabled, rulersEnabled);
        if (Preferences.ContainsKey(PrefRulerSides)) activeRulers = (RulerSides)Preferences.Get(PrefRulerSides, (int)activeRulers);
        if (Preferences.ContainsKey(PrefRulerThickness)) rulerThickness = Preferences.Get(PrefRulerThickness, rulerThickness);
        if (Preferences.ContainsKey(PrefRulerDivisions)) rulerDivisions = Preferences.Get(PrefRulerDivisions, rulerDivisions);
        if (Preferences.ContainsKey(PrefShowStatusBar)) showStatusBar = Preferences.Get(PrefShowStatusBar, showStatusBar);
    }

    // Expose status bar visibility control
    public void SetShowStatusBar(bool show)
    {
        showStatusBar = show;
        if (!show)
        {
            if (_bottomStatsBar != null)
            {
                SafeRemove(_bottomStatsBar);
                _bottomStatsBar = null;
            }
        }
        else
        {
            // create if missing
            if (_bottomStatsBar == null) CreateBottomStatsBar();
        }
        // Persist preference
        Preferences.Set(PrefShowStatusBar, showStatusBar);
        // Update arrangements since insets may change
        ArrangeRow(); RepositionMaximizedIcons(); PositionBottomStatsBar();
        UpdateRulersDrawable();
        UpdateDrawingSurfaceMargin();
    }

    public bool GetShowStatusBar() => showStatusBar;

    // Orbit API
    public void SetOrbitOffset(double pixels) { orbitExtraDistance = pixels < 0 ? 0 : pixels; foreach (var icon in maximizedIcons.Where(m => orbitVisible.Contains(m))) UpdateOrbitIconsFor(icon); }
    public double GetOrbitOffset() => orbitExtraDistance;
    public double GetOrbitAngle(Border maxIcon) => orbitAngleOffset.TryGetValue(maxIcon, out var a) ? a : 0;
    public void SetOrbitAngle(Border maxIcon, double angleRadians) { orbitAngleOffset[maxIcon] = angleRadians; UpdateOrbitIconsFor(maxIcon); }

    // Maximized icon size
    public void SetMaximizedIconSize(double size) { maxSizeOverride = size > 0 ? size : 0; foreach (var icon in maximizedIcons) { icon.WidthRequest = GetMaximizedSize(); icon.HeightRequest = GetMaximizedSize(); } RepositionMaximizedIcons(); }
    public double GetMaximizedIconSize() => maxSizeOverride > 0 ? maxSizeOverride : MaxSize; private double GetMaximizedSize() => GetMaximizedIconSize();

    private void RepositionMaximizedIcons()
    {
        // When layout insets change (rulers enabled/disabled/thickness), do NOT arbitrarily re-center
        // maximized icons. Instead clamp them so they remain at their last known positions (or current
        // absolute bounds) while ensuring they stay within the available area.
        double leftInset = InsetLeft();
        double topInset = InsetTop();
        double rightInset = InsetRight();
        // respect status bar as bottom inset
        double bottomInset = InsetBottomWithStatus();

        foreach (var icon in maximizedIcons.ToList())
        {
            double size = icon.WidthRequest > 0 ? icon.WidthRequest : GetMaximizedSize();

            // Determine the source position to preserve: prefer lastMaxPositions, then current layout bounds
            double srcX = 0, srcY = 0;
            if (lastMaxPositions.TryGetValue(icon, out var p))
            {
                srcX = p.X; srcY = p.Y;
            }
            else
            {
                var b = AbsoluteLayout.GetLayoutBounds(icon);
                srcX = b.X; srcY = b.Y;
            }

            // Compute clamped position so icon stays within available area
            double minX = leftInset;
            double minY = topInset;
            double maxX = Math.Max(minX, screenWidth - rightInset - size);
            double maxY = Math.Max(minY, screenHeight - bottomInset - size);

            double newX = Math.Min(maxX, Math.Max(minX, srcX));
            double newY = Math.Min(maxY, Math.Max(minY, srcY));

            // Persist clamped position and apply
            lastMaxPositions[icon] = new Point(newX, newY);
            AbsoluteLayout.SetLayoutBounds(icon, new Rect(newX, newY, size, size));

            if (orbitVisible.Contains(icon)) UpdateOrbitIconsFor(icon);
        }
    }

    // Rulers API
    public void SetRulersEnabled(bool enabled)
    {
        rulersEnabled = enabled;
        // Do not clear activeRulers when disabling - preserve selections but disable drawing
        ArrangeRow();
        RepositionMaximizedIcons();
        PositionBottomStatsBar();
        UpdateRulersDrawable();
        UpdateDrawingSurfaceMargin();
        RulersChanged?.Invoke();
    }
    public bool AreRulersEnabled()=>rulersEnabled;    
    public void SetRulerSides(RulerSides sides)
    {
        // Preserve the saved sides even if rulers disabled - selection is just inactive when rulersEnabled == false
        activeRulers = sides;
        ArrangeRow();
        RepositionMaximizedIcons();
        PositionBottomStatsBar();
        UpdateRulersDrawable();
        UpdateDrawingSurfaceMargin();
        RulersChanged?.Invoke();
    }
    public RulerSides GetRulerSides()=>activeRulers;    
    public void SetRulerThickness(double thickness)
    {
        if (thickness <= 0) return;
        rulerThickness = thickness;
        ArrangeRow();
        RepositionMaximizedIcons();
        PositionBottomStatsBar();
        UpdateRulersDrawable();
        UpdateDrawingSurfaceMargin();
        RulersChanged?.Invoke();
    }
    public double GetRulerThickness()=>rulerThickness;    
    public void SetRulerColor(Color color)=>rulerColor=color;    public Color GetRulerColor()=>rulerColor;    
    public void SetRulerDivisions(int divisions)
    {
        if (divisions <= 0) return;
        rulerDivisions = divisions;
        UpdateRulersDrawable();
        RulersChanged?.Invoke();
    }
    public int GetRulerDivisions()=>rulerDivisions;

    private double InsetLeft() => rulersEnabled && activeRulers.HasFlag(RulerSides.Left) ? rulerThickness : 0; private double InsetTop() => rulersEnabled && activeRulers.HasFlag(RulerSides.Top) ? rulerThickness : 0; private double InsetRight() => rulersEnabled && activeRulers.HasFlag(RulerSides.Right) ? rulerThickness : 0; private double InsetBottom() => rulersEnabled && activeRulers.HasFlag(RulerSides.Bottom) ? rulerThickness : 0;
    
    // Compute bottom inset that minimized icons should respect. When rulers are enabled the status
    // bar should sit inside the ruler area, so the effective bottom inset is rulerThickness + status bar height.
    // When rulers are disabled, the inset should be the status bar height (if present) so icons sit above it.
    private double InsetBottomWithStatus()
    {
        // If both bottom ruler and status bar visible, rulers draw above the status bar, so
        // the effective bottom inset is rulerThickness + status bar height.
        if (rulersEnabled && activeRulers.HasFlag(RulerSides.Bottom))
        {
            if (showStatusBar && _bottomStatsBar != null)
                return rulerThickness + BottomStatsBarHeight;
            return rulerThickness;
        }

        // No bottom ruler: if status bar present, respect its height as inset, otherwise zero
        return (showStatusBar && _bottomStatsBar != null) ? BottomStatsBarHeight : 0;
    }

    private void UpdateRulersDrawable()
    {
        if (_rulersDrawable == null) return;
        // Ensure host visibility reflects enabled state to avoid ghost rendering
        if (_rulersHost is VisualElement hostVe)
        {
            hostVe.IsVisible = rulersEnabled;
            if (!rulersEnabled)
            {
                hostVe.BackgroundColor = Colors.Transparent;
            }
        }

        _rulersDrawable.Enabled = rulersEnabled;
        _rulersDrawable.Sides = rulersEnabled ? activeRulers : RulerSides.None;
        _rulersDrawable.Thickness = rulersEnabled ? (float)rulerThickness : 0f;
        _rulersDrawable.Divisions = rulerDivisions;
        // bottom inset equals status bar height if shown so ruler drawable stops above it
        var inset = (showStatusBar && _bottomStatsBar != null) ? BottomStatsBarHeight : 0;
        _rulersDrawable.BottomInset = rulersEnabled ? (float)inset : 0f;
        _rulersHost?.Invalidate();
    }

    private void ArrangeRow()
    {
        // Position only minimized (non-maximized) icons in the bottom row using the actual layout size
        double iconSize = MinSize;
        double availableWidth = (mainLayout != null && mainLayout.Width > 0) ? mainLayout.Width : screenWidth;
        double availableHeight = (mainLayout != null && mainLayout.Height > 0) ? mainLayout.Height : screenHeight;

        var minimized = icons.Where(i => !maximizedIcons.Contains(i)).ToList();
        if (minimized.Count == 0) return;

        double minSpacing = 8; // minimum gap between icons
        double leftInset = InsetLeft();
        double rightInset = InsetRight();
        // Use bottom inset that accounts for rulers + status bar positioning
        double bottomInset = InsetBottomWithStatus();

        // additional padding from edges so icons don't touch insets/rulers
        double sidePadding = 12;

        // usable area for icons within horizontal insets and side padding
        double usableWidth = Math.Max(0, availableWidth - leftInset - rightInset - sidePadding * 2);

        // If there's only one icon, center it horizontally within the padded area
        if (minimized.Count == 1)
        {
            double x = leftInset + sidePadding + (usableWidth - iconSize) / 2.0;
            if (double.IsNaN(x) || double.IsInfinity(x)) x = leftInset + sidePadding;
            double y = availableHeight - bottomInset - iconSize - 8; // slight bottom padding
            AbsoluteLayout.SetLayoutBounds(minimized[0], new Rect(x, y, iconSize, iconSize));
            bottomPositions[minimized[0]] = new Point(x, y);
            minimized[0].WidthRequest = iconSize; minimized[0].HeightRequest = iconSize; minimized[0].Opacity = 1; minimized[0].InputTransparent = false;
            return;
        }

        // Compute spacing that will distribute icons across usable width while respecting minSpacing
        double totalIconWidth = minimized.Count * iconSize;
        double spacing = minSpacing;
        double computedSpacing = (usableWidth - totalIconWidth) / (minimized.Count - 1);
        if (computedSpacing >= minSpacing)
        {
            spacing = computedSpacing; // expand spacing to fill available width evenly
        }
        else
        {
            // Not enough room to use minSpacing everywhere -> clamp spacing to available space (can be zero)
            spacing = Math.Max(0, computedSpacing);
            // If spacing is smaller than minSpacing and results in overlap, consider shrinking icons to fit
            double requiredWidth = totalIconWidth + (minimized.Count - 1) * minSpacing;
            if (requiredWidth > usableWidth)
            {
                // compute a reduced icon size that fits with minSpacing
                double reducible = usableWidth - (minimized.Count - 1) * minSpacing;
                if (reducible > 8)
                {
                    double newIconSize = reducible / minimized.Count;
                    if (newIconSize >= MinSize * 0.6)
                    {
                        iconSize = Math.Max(MinSize * 0.6, newIconSize);
                        totalIconWidth = minimized.Count * iconSize;
                        spacing = Math.Max(0, (usableWidth - totalIconWidth) / (minimized.Count - 1));
                    }
                }
            }
        }

        double totalWidth = totalIconWidth + spacing * (minimized.Count - 1);
        // start inside left inset + sidePadding
        double startX = leftInset + sidePadding + (usableWidth - totalWidth) / 2.0;
        if (double.IsNaN(startX) || double.IsInfinity(startX)) startX = leftInset + sidePadding;
        if (startX < leftInset + sidePadding) startX = leftInset + sidePadding;

        double yPos = availableHeight - bottomInset - iconSize - 8; // add a small bottom margin so icons don't touch the edge/ruler
        for (int i = 0; i < minimized.Count; i++)
        {
            var icon = minimized[i];
            double x = startX + i * (iconSize + spacing);
            AbsoluteLayout.SetLayoutBounds(icon, new Rect(x, yPos, iconSize, iconSize));
            // Remember bottom position for this icon
            bottomPositions[icon] = new Point(x, yPos);
            // Also persist a saved minimized anchor for returning to when minimized
            _savedMinPositions[icon] = new Point(x, yPos);

            // Ensure minimized icons are sized and interactive
            icon.WidthRequest = iconSize;
            icon.HeightRequest = iconSize;
            icon.Opacity = 1;
            icon.InputTransparent = false;
        }
    }

    private Border CreateIcon(string text, int index)
    {
        var entry = Icons.IconCatalog.Get(index + 1);
        Border icon;

        // Always use a pastel background so missing images still show a colored icon
        // Use ToolSolidColor for all icons without images; remove pastels entirely
        var bgColor = entry != null ? ToolSolidColor : ToolSolidColor;

        // Create overlay grid to host image and a label so numbers are always visible on minimized icons
        var grid = new Grid();

        Image img = null;
        if (entry != null)
        {
            var src = ResolveImageSource(entry.GetRegularPath());
            System.Diagnostics.Debug.WriteLine($"[CreateIcon] id={entry.Id} iconNumber={entry.IconNumber} path={entry.GetRegularPath()} resolved={(src!=null)}");
            img = new Image { Source = src, Aspect = Aspect.AspectFill, HorizontalOptions = LayoutOptions.Fill, VerticalOptions = LayoutOptions.Fill };
            grid.Children.Add(img);

            var variant = GetVariantColor(index);
            // For image-backed main icons do not draw a circular background or border; show the PNG directly
            icon = new Border
            {
                WidthRequest = MinSize,
                HeightRequest = MinSize,
                Background = Colors.Transparent,
                Stroke = null,
                StrokeThickness = 0,
                // no StrokeShape so no circle is drawn
                Content = grid
            };

            iconCatalogMap[icon] = entry;
            iconStateMap[icon] = Icons.IconState.Regular;
            // Attach platform-specific hover handlers
            try { AttachHoverHandlers(icon); } catch { }
             // Ensure the displayed image matches the regular state
             SetIconState(icon, Icons.IconState.Regular);
        }
        else
        {
            var variant = GetVariantColor(index);
            // For placeholder (no image) icons keep a solid background but do not draw a circular outline
            icon = new Border
            {
                WidthRequest = MinSize,
                HeightRequest = MinSize,
                Background = new SolidColorBrush(variant),
                Stroke = null,
                StrokeThickness = 0,
                Content = grid
            };
        }

        // Tap / drag behavior
        if (index == specialHideIndex)
        {
            // Special hide icon: single tap toggles minimized hide, double tap toggles hide-all
            var singleTap = new TapGestureRecognizer { NumberOfTapsRequired = 1 };
            singleTap.Tapped += (_, _) => ToggleSpecialSingle();
            var doubleTap = new TapGestureRecognizer { NumberOfTapsRequired = 2 };
            doubleTap.Tapped += (_, _) => ToggleSpecialDouble();
            icon.GestureRecognizers.Add(singleTap);
            icon.GestureRecognizers.Add(doubleTap);
        }
        else
        {
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => OnIconTapped(icon);
            icon.GestureRecognizers.Add(tap);

            // Pan for dragging maximized icons
            var pan = new PanGestureRecognizer();
            pan.PanUpdated += (_, e) =>
            {
                try
                {
                    switch (e.StatusType)
                    {
                        case GestureStatus.Started:
                            // record starting top-left for this icon
                            var b = AbsoluteLayout.GetLayoutBounds(icon);
                            dragStartPositions[icon] = new Point(b.X, b.Y);
                            // If this icon is maximized, switch its visual to the rotated-disabled variant while dragging
                            if (maximizedIcons.Contains(icon))
                            {
                                try { SetIconState(icon, Icons.IconState.DisabledR); } catch { }
                                // Bring this icon (and its orbits/subtools) to top while dragging
                                ApplyZForMaxIcon(icon);
                            }
                            break;
                        case GestureStatus.Running:
                            if (!maximizedIcons.Contains(icon)) break;
                            if (!dragStartPositions.TryGetValue(icon, out var start)) start = new Point(0,0);
                            double nx = start.X + e.TotalX; double ny = start.Y + e.TotalY;
                            AbsoluteLayout.SetLayoutBounds(icon, new Rect(nx, ny, icon.WidthRequest, icon.HeightRequest));
                            if (orbitVisible.Contains(icon)) UpdateOrbitIconsFor(icon);
                            // Maintain draw priority while moving
                            ApplyZForMaxIcon(icon);
                            break;
                        case GestureStatus.Completed:
                        case GestureStatus.Canceled:
                            // If the icon was maximized, finalize drag and optionally swipe-down to minimize
                            if (maximizedIcons.Contains(icon))
                            {
                                var final = AbsoluteLayout.GetLayoutBounds(icon);
                                lastMaxPositions[icon] = new Point(final.X, final.Y);
                                dragStartPositions.Remove(icon);
                                // If user swiped down beyond threshold, minimize
                                if (e.TotalY > SlideUpTrigger)
                                {
                                    OnIconTapped(icon); // will minimize
                                }
                                // Restore visual state after drag
                                try { SetIconState(icon, Icons.IconState.Regular); } catch { }
                                // Keep this icon on top after completing the drag
                                ApplyZForMaxIcon(icon);
                                break;
                            }
                            else
                            {
                                // Icon was minimized during interaction: detect swipe-up to maximize
                                if (e.TotalY < -SlideUpTrigger)
                                {
                                    OnIconTapped(icon); // will maximize
                                }
                            }
                            // ensure we remove any stored drag start for safety
                            dragStartPositions.Remove(icon);
                            break;
                    }
                }
                catch { }
            };
            icon.GestureRecognizers.Add(pan);
        }

        return icon;
    }

    // Z-order tracking for maximized icons dominance (earlier opened stays on top)
    private int _maxZCounter = 10; // start above base content but below dev popups

    private void ApplyZForMaxIcon(Border icon)
    {
        // Compute the z value for this maximize operation
        int z = ++_maxZCounter;
        if (icon is VisualElement veIcon)
        {
            veIcon.ZIndex = z;
        }
        // Apply to orbit nodes and subtools tied to this icon
        if (orbitGroups.TryGetValue(icon, out var group))
        {
            foreach (var node in group.Nodes)
            {
                if (node is VisualElement nve) nve.ZIndex = z;
                if (subtoolMap.TryGetValue(node, out var sub) && sub is VisualElement sve)
                {
                    sve.ZIndex = z + 1; // subtools slightly above their orbit node
                }
            }
        }
        else if (orbitIconMap.TryGetValue(icon, out var list))
        {
            foreach (var node in list)
            {
                if (node is VisualElement nve) nve.ZIndex = z;
                if (subtoolMap.TryGetValue(node, out var sub) && sub is VisualElement sve)
                {
                    sve.ZIndex = z + 1;
                }
            }
        }
    }

    private void ResetZForMinIcon(Border icon)
    {
        if (icon is VisualElement ve) ve.ZIndex = 0;
        // Reset orbit nodes and subtools z to base when hidden/minimized
        if (orbitGroups.TryGetValue(icon, out var group))
        {
            foreach (var node in group.Nodes)
            {
                if (node is VisualElement nve) nve.ZIndex = 0;
                if (subtoolMap.TryGetValue(node, out var sub) && sub is VisualElement sve) sve.ZIndex = 0;
            }
        }
        else if (orbitIconMap.TryGetValue(icon, out var list))
        {
            foreach (var node in list)
            {
                if (node is VisualElement nve) nve.ZIndex = 0;
                if (subtoolMap.TryGetValue(node, out var sub) && sub is VisualElement sve) sve.ZIndex = 0;
            }
        }
    }

    private void OnIconTapped(Border icon)
    {
        if (maximizedIcons.Contains(icon))
        {
            // Minimize it
            var currentBounds = AbsoluteLayout.GetLayoutBounds(icon);
            lastMaxPositions[icon] = new Point(currentBounds.X, currentBounds.Y);

            maximizedIcons.Remove(icon);
            icon.WidthRequest = MinSize;
            icon.HeightRequest = MinSize;
            if (orbitVisible.Contains(icon)) HideOrbitIcons(icon);
            // Place the icon back to its minimized anchor if we have one; do not rearrange all icons
            if (bottomPositions.TryGetValue(icon, out var pt))
            {
                AbsoluteLayout.SetLayoutBounds(icon, new Rect(pt.X, pt.Y, MinSize, MinSize));
                _savedMinPositions[icon] = new Point(pt.X, pt.Y);
            }
            else if (_savedMinPositions.TryGetValue(icon, out var saved))
            {
                AbsoluteLayout.SetLayoutBounds(icon, new Rect(saved.X, saved.Y, MinSize, MinSize));
            }
            else
            {
                ArrangeRow();
            }
            icon.Opacity = 1; icon.InputTransparent = false;
            // Reset ZIndex priority when minimized
            ResetZForMinIcon(icon);
        }
        else
        {
            // Maximize it
            maximizedIcons.Add(icon);
            icon.WidthRequest = GetMaximizedSize();
            icon.HeightRequest = GetMaximizedSize();
            if (lastMaxPositions.TryGetValue(icon, out var lastPos))
            {
                double size = icon.WidthRequest > 0 ? icon.WidthRequest : GetMaximizedSize();
                double leftInset = InsetLeft();
                double topInset = InsetTop();
                double rightInset = InsetRight();
                double bottomInset = InsetBottomWithStatus();
                double maxX = screenWidth - rightInset - size;
                double maxY = screenHeight - bottomInset - size;
                double x = System.Math.Max(leftInset, System.Math.Min(lastPos.X, maxX));
                double y = System.Math.Max(topInset, System.Math.Min(lastPos.Y, maxY));
                AbsoluteLayout.SetLayoutBounds(icon, new Rect(x, y, icon.WidthRequest, icon.HeightRequest));
            }
            else
            {
                var pos = ComputeInitialMaxPlacement(icon.WidthRequest);
                AbsoluteLayout.SetLayoutBounds(icon, new Rect(pos.X, pos.Y, icon.WidthRequest, icon.HeightRequest));
            }

            CreateOrbitIconsFor(icon);
            ShowOrbitIcons(icon);
            // Apply ZIndex dominance: this maximized icon and its orbits/subtools should be above previously opened ones
            ApplyZForMaxIcon(icon);
            // Do not call ArrangeRow here so minimized icons keep their fixed positions
        }
    }

    private ImageSource? ResolveImageSource(string relativePath)
    {
        try
        {
            if (string.IsNullOrEmpty(relativePath)) return null;
            // 1) Prefer direct relative path lookup (MAUI resolves Resources/Images automatically via FromFile)
            try
            {
                var direct = ImageSource.FromFile(relativePath);
                if (direct != null) { System.Diagnostics.Debug.WriteLine($"[ResolveImage] FromFile(relative) succeeded: {relativePath}"); return direct; }
            }
            catch { System.Diagnostics.Debug.WriteLine($"[ResolveImage] FromFile(relative) failed: {relativePath}"); }

            // 2) Try platform/app base directory if the file was copied there
            var filePath = System.IO.Path.Combine(AppContext.BaseDirectory, relativePath);
            if (System.IO.File.Exists(filePath))
            {
                System.Diagnostics.Debug.WriteLine($"[ResolveImage] Found file in base dir: {filePath}");
                return ImageSource.FromFile(filePath);
            }

            // 3) Try embedded resource
            var asm = typeof(ToolboxManager).Assembly;
            string resource = $"ThreadsES.Resources.Images.{relativePath}";
            var names = asm.GetManifestResourceNames();
            if (names.Contains(resource))
            {
                System.Diagnostics.Debug.WriteLine($"[ResolveImage] Using embedded resource: {resource}");
                return ImageSource.FromResource(resource, asm);
            }

            // 4) Last resort: try FromFile with path as-is (may work on some platforms)
            try
            {
                var fallback = ImageSource.FromFile(relativePath);
                System.Diagnostics.Debug.WriteLine($"[ResolveImage] Fallback FromFile(relative) attempted: {relativePath}");
                return fallback;
            }
            catch { }

            // 5) Try alternate filename pattern: append 'r' before extension (some assets use trailing 'r')
            try
            {
                if (relativePath.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase))
                {
                    var alt = relativePath.Substring(0, relativePath.Length - 4) + "r.png";
                    var altDirect = ImageSource.FromFile(alt);
                    System.Diagnostics.Debug.WriteLine($"[ResolveImage] Trying alternate filename: {alt}");
                    if (altDirect != null) return altDirect;

                    var altFilePath = System.IO.Path.Combine(AppContext.BaseDirectory, alt);
                    if (System.IO.File.Exists(altFilePath))
                    {
                        System.Diagnostics.Debug.WriteLine($"[ResolveImage] Found alternate file in base dir: {altFilePath}");
                        return ImageSource.FromFile(altFilePath);
                    }

                    if (names.Contains($"ThreadsES.Resources.Images.{alt}"))
                    {
                        System.Diagnostics.Debug.WriteLine($"[ResolveImage] Using embedded resource alternate: ThreadsES.Resources.Images.{alt}");
                        return ImageSource.FromResource($"ThreadsES.Resources.Images.{alt}", asm);
                    }
                }
            }
            catch { }

            System.Diagnostics.Debug.WriteLine($"[ResolveImage] Could not resolve image: {relativePath}");
            return null;
        }
        catch (System.Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[ResolveImage] Exception resolving {relativePath}: {ex.Message}");
            return null;
        }
    }

    private void SetIconState(Border icon, Icons.IconState state)
    {
        if (!iconCatalogMap.TryGetValue(icon, out var entry)) return;
        iconStateMap[icon] = state;
        // Try only canonical catalog paths (do not attempt alternate filename patterns).
        var candidates = new List<string>();
        switch (state)
        {
            case Icons.IconState.Active:
                candidates.Add(entry.GetActivePath());
                break;
            case Icons.IconState.Disabled:
                candidates.Add(entry.GetDisabledPath());
                break;
            case Icons.IconState.DisabledR:
                // Prefer the rotated-disabled variant first, then fall back to the normal disabled variant
                candidates.Add(entry.GetDisabledRPath());
                candidates.Add(entry.GetDisabledPath());
                break;
            case Icons.IconState.Hover:
                // Hover may not have explicit mapping; prefer active then regular
                candidates.Add(entry.GetActivePath());
                candidates.Add(entry.GetRegularPath());
                break;
            default:
                candidates.Add(entry.GetRegularPath());
                break;
        }
        // Add remaining safe fallbacks depending on the requested state
        if (state == Icons.IconState.Regular)
        {
            if (!candidates.Contains(entry.GetActivePath())) candidates.Add(entry.GetActivePath());
            if (!candidates.Contains(entry.GetDisabledPath())) candidates.Add(entry.GetDisabledPath());
            if (!candidates.Contains(entry.GetDisabledRPath())) candidates.Add(entry.GetDisabledRPath());
        }
        else if (state == Icons.IconState.Active)
        {
            if (!candidates.Contains(entry.GetRegularPath())) candidates.Add(entry.GetRegularPath());
            if (!candidates.Contains(entry.GetDisabledPath())) candidates.Add(entry.GetDisabledPath());
        }
        else if (state == Icons.IconState.Disabled)
        {
            if (!candidates.Contains(entry.GetRegularPath())) candidates.Add(entry.GetRegularPath());
        }
        else if (state == Icons.IconState.DisabledR)
        {
            if (!candidates.Contains(entry.GetDisabledPath())) candidates.Add(entry.GetDisabledPath());
            if (!candidates.Contains(entry.GetRegularPath())) candidates.Add(entry.GetRegularPath());
        }
        else if (state == Icons.IconState.Hover)
        {
            if (!candidates.Contains(entry.GetRegularPath())) candidates.Add(entry.GetRegularPath());
        }

        Image? img = null;
        if (icon.Content is Image directImg) img = directImg;
        else if (icon.Content is Layout layout)
        {
            img = layout.Children.OfType<Image>().FirstOrDefault();
        }

        if (img == null) return;

        ImageSource? found = null;
        // Try candidates in order
        foreach (var c in candidates)
        {
            var src = ResolveImageSource(c);
            if (src != null)
            {
                found = src;
                System.Diagnostics.Debug.WriteLine($"[SetIconState] Resolved icon {entry.IconNumber} state={state} via candidate={c}");
                break;
            }
        }

        if (found != null)
        {
            var f = found;
            Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(() =>
            {
                img.Source = f; img.Opacity = 1; img.IsVisible = true;
            });
            return;
        }

        // If none found, attempt fallbacks when requesting regular state
        if (state == Icons.IconState.Regular)
        {
            var fallbackList = new[] { entry.GetActivePath(), entry.GetDisabledPath(), entry.GetDisabledRPath() };
            foreach (var fp in fallbackList)
            {
                var fsrc = ResolveImageSource(fp);
                if (fsrc != null)
                {
                    Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(() =>
                    {
                        img.Source = fsrc; img.Opacity = 1; img.IsVisible = true;
                    });
                    return;
                }
            }
        }

        // Nothing found: hide image content so UI falls back to letter/pastel placeholder
        Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(() =>
        {
            img.Source = null; img.Opacity = 0; img.IsVisible = false;
        });
    }

    private Color GetPastelInternal(int index, bool darker = false)
    {
        // Replace pastels with our variant coordination colors
        var baseVariant = GetVariantColor(index);
        if (!darker) return baseVariant;
        // produce a slightly darker RGB variant
        double r = System.Math.Max(0, baseVariant.Red * 0.8);
        double g = System.Math.Max(0, baseVariant.Green * 0.8);
        double b = System.Math.Max(0, baseVariant.Blue * 0.8);
        return Color.FromRgb(r, g, b);
    }

    private Color GetVariantColor(int index)
    {
        // Small deterministic tint/variation based on index
        var baseC = ToolSolidColor;
        double r = baseC.Red; double g = baseC.Green; double b = baseC.Blue;
        // Create a small variation factor in range [0.9,1.1]
        int group = (index % 5) - 2; // -2..2
        double factor = 1.0 + (group * 0.04); // -0.08 .. +0.08
        double nr = System.Math.Max(0.0, System.Math.Min(1.0, r * factor));
        double ng = System.Math.Max(0.0, System.Math.Min(1.0, g * factor));
        double nb = System.Math.Max(0.0, System.Math.Min(1.0, b * factor));
        return Color.FromRgb(nr, ng, nb);
    }

    private Point CenterOf(Border icon)
    {
        var b = AbsoluteLayout.GetLayoutBounds(icon);
        return new Point(b.X + b.Width / 2.0, b.Y + b.Height / 2.0);
    }

    private Point ComputeInitialMaxPlacement(double size)
    {
        double leftInset = InsetLeft();
        double topInset = InsetTop();
        double rightInset = InsetRight();
        // respect status bar as bottom inset
        double bottomInset = InsetBottomWithStatus();

        double availableW = screenWidth - leftInset - rightInset;
        double availableH = screenHeight - topInset - bottomInset;
        double centerCX = leftInset + availableW / 2.0;
        double centerCY = topInset + availableH / 2.0;

        double halfSize = size / 2.0;
        Point centerTopLeft = new Point(centerCX - halfSize, centerCY - halfSize);
        Point centerCenter = new Point(centerCX, centerCY);

        double candidateOrbitRadius = (size + orbitIconSize) / 2.0 + orbitExtraDistance;

        var occupied = maximizedIcons.Select(m => (center: CenterOf(m), radius: (m.WidthRequest + orbitIconSize) / 2.0 + orbitExtraDistance)).ToList();

        bool OrbitSafeFor(Point cCenter)
        {
            if (cCenter.X - candidateOrbitRadius < leftInset || cCenter.X + candidateOrbitRadius > screenWidth - rightInset) return false;
            if (cCenter.Y - candidateOrbitRadius < topInset || cCenter.Y + candidateOrbitRadius > screenHeight - bottomInset) return false;

            foreach (var o in occupied)
            {
                double dx = cCenter.X - o.center.X; double dy = cCenter.Y - o.center.Y;
                double distSq = dx * dx + dy * dy;
                double minDist = candidateOrbitRadius + o.radius + 8;
                if (distSq < minDist * minDist) return false;
            }
            return true;
        }

        if (maximizedIcons.Count == 0)
        {
            if (OrbitSafeFor(centerCenter)) return centerTopLeft;
        }
        else
        {
            if (OrbitSafeFor(centerCenter)) return centerTopLeft;
        }

        double startX = leftInset;
        double startY = topInset;
        double maxTopLeftX = screenWidth - rightInset - size;
        double maxTopLeftY = screenHeight - bottomInset - size;
        const double step = 40;

        for (int d = 0; d < 25; d++)
        {
            double x = startX + d * step;
            double y = startY + d * step;
            if (x > maxTopLeftX || y > maxTopLeftY) break;
            var c = new Point(x + halfSize, y + halfSize);
            if (OrbitSafeFor(c)) return new Point(x, y);
        }

        int cols = (int)System.Math.Max(1, System.Math.Floor((maxTopLeftX - startX) / step));
        int rows = (int)System.Math.Max(1, System.Math.Floor((maxTopLeftY - startY) / step));
        for (int r = 0; r <= rows; r++)
        {
            for (int c = 0; c <= cols; c++)
            {
                double x = startX + c * step;
                double y = startY + r * step;
                if (x > maxTopLeftX || y > maxTopLeftY) continue;
                var center = new Point(x + halfSize, y + halfSize);
                if (OrbitSafeFor(center)) return new Point(x, y);
            }
        }

        return centerTopLeft;
    }

    private void CreateOrbitIconsFor(Border maxIcon)
    {
        if (maxIcon == null) return;
        int maxIndex = -1;
        if (!string.IsNullOrEmpty(maxIcon.ClassId)) int.TryParse(maxIcon.ClassId, out maxIndex);

        var minimizedIndices = new List<int>();
        for (int j = 0; j < ToolNames.Length; j++)
        {
            if (j == maxIndex) continue;
            var existingBottom = icons.FirstOrDefault(ic => ic.ClassId == j.ToString());
            if (existingBottom != null && maximizedIcons.Contains(existingBottom)) continue;
            minimizedIndices.Add(j);
        }

        // Limit toolbox #1 orbits to first 9 slots
        if (maxIndex == 0 && minimizedIndices.Count > 9)
        {
            minimizedIndices = minimizedIndices.Take(9).ToList();
        }
        // Limit File toolbox (index 2) to first 8 slots (A..H) - remove I,J,K
        if (maxIndex == 2 && minimizedIndices.Count > 8)
        {
            minimizedIndices = minimizedIndices.Take(8).ToList();
        }

        _isRebuildingOrbit = true;
        RemoveOrbitIcons(maxIcon);

        if (minimizedIndices.Count == 0)
        {
            var emptyGroup = new OrbitGroup(this, maxIcon);
            orbitGroups[maxIcon] = emptyGroup;
            orbitAngleOffset[maxIcon] = orbitAngleOffset.TryGetValue(maxIcon, out var a) ? a : 0;
            _isRebuildingOrbit = false;
            return;
        }

        var group = new OrbitGroup(this, maxIcon);

        if (maxIndex == 0)
        {
            // Toolbox #1: restore original special mapping (A..I) to the catalog numbers used previously
            var specialMap1 = new[] { 67, 71, 75, 76, 77, 78, 79, 83, 89 };
            var keys1 = new List<int>();
            for (int i = 0; i < minimizedIndices.Count; i++)
            {
                if (i < specialMap1.Length)
                    keys1.Add(specialMap1[i]);
                else
                    keys1.Add(minimizedIndices[i]);
            }
            group.CreateNodes(keys1, n => Icons.IconCatalog.GetByNumber(n), true);
        }
        else if (maxIndex == 2)
        {
            // Toolbox #3 (File toolbox): use orbit A..H mapping to icon numbers 21..28
            var fileMap = new[] { 21, 22, 23, 24, 25, 26, 27, 28 };
            var keysFile = new List<int>();
            for (int i = 0; i < minimizedIndices.Count; i++)
            {
                if (i < fileMap.Length)
                    keysFile.Add(fileMap[i]);
                else
                    keysFile.Add(minimizedIndices[i]);
            }
            group.CreateNodes(keysFile, n => Icons.IconCatalog.GetByNumber(n), true);
        }
        else
        {
            // Pass minimized indices and let catalog lookup use id+1 mapping
            group.CreateNodes(minimizedIndices, n => Icons.IconCatalog.Get(n + 1), false);
        }

        orbitGroups[maxIcon] = group;
        orbitAngleOffset[maxIcon] = orbitAngleOffset.TryGetValue(maxIcon, out var existing) ? existing : 0;
        _isRebuildingOrbit = false;
        UpdateOrbitIconsFor(maxIcon);
    }

    private void RemoveOrbitIcons(Border maxIcon)
    {
        // Prefer removing via new OrbitGroup if present
        if (orbitGroups.TryGetValue(maxIcon, out var group))
        {
            foreach (var o in group.Nodes)
            {
                if (subtoolMap.TryGetValue(o, out var sub))
                {
                    if (_subtoolSizeChangedHandlers.TryGetValue(sub, out var h)) { sub.SizeChanged -= h; _subtoolSizeChangedHandlers.Remove(sub); }
                    InvalidateSubtoolBoundaryCache(sub);
                    SafeRemove(sub);
                    subtoolMap.Remove(o); subtoolVisible.Remove(o);
                }
                SafeRemove(o);
                iconCatalogMap.Remove(o); iconStateMap.Remove(o);
            }
            group.RemoveAll();
            orbitGroups.Remove(maxIcon);
            orbitVisible.Remove(maxIcon); orbitAngleOffset.Remove(maxIcon);
            return;
        }

        // Fallback to legacy map
        if (!orbitIconMap.TryGetValue(maxIcon, out var list)) return;
        foreach (var o in list)
        {
            if (subtoolMap.TryGetValue(o, out var sub))
            {
                if (_subtoolSizeChangedHandlers.TryGetValue(sub, out var h)) { sub.SizeChanged -= h; _subtoolSizeChangedHandlers.Remove(sub); }
                InvalidateSubtoolBoundaryCache(sub);
                SafeRemove(sub);
                subtoolMap.Remove(o); subtoolVisible.Remove(o);
            }
            SafeRemove(o);
            iconCatalogMap.Remove(o); iconStateMap.Remove(o);
        }
        orbitIconMap.Remove(maxIcon); orbitVisible.Remove(maxIcon); orbitAngleOffset.Remove(maxIcon);
    }

    private void HideOrbitIcons(Border maxIcon)
    {
        if (!orbitVisible.Contains(maxIcon)) return;
        orbitVisible.Remove(maxIcon);
        if (orbitGroups.TryGetValue(maxIcon, out var group))
        {
            group.Hide();
            foreach (var node in group.Nodes)
            {
                if (subtoolVisible.Contains(node)) HideSubtool(node);
            }
            return;
        }
        if (orbitIconMap.TryGetValue(maxIcon, out var list))
        {
            foreach (var node in list)
            {
                node.Opacity = 0;
                if (subtoolVisible.Contains(node)) HideSubtool(node);
            }
        }
    }

    private void ShowOrbitIcons(Border maxIcon)
    {
        if (orbitVisible.Contains(maxIcon)) return;
        orbitVisible.Add(maxIcon);
        if (orbitGroups.TryGetValue(maxIcon, out var group))
        {
            group.Show();
            foreach (var node in group.Nodes)
            {
                if (iconCatalogMap.TryGetValue(node, out var entry))
                {
                    SetIconState(node, Icons.IconState.Regular);
                    if (node.Stroke == null || !node.Stroke.Equals(ToolSolidColor)) node.Stroke = ToolSolidColor;
                }
                if (subtoolVisible.Contains(node)) ShowSubtool(node);
            }
            UpdateOrbitIconsFor(maxIcon);
            // Ensure orbit nodes/subtools follow the max icon z-order
            ApplyZForMaxIcon(maxIcon);
            return;
        }
        if (orbitIconMap.TryGetValue(maxIcon, out var list))
        {
            foreach (var node in list)
            {
                if (iconCatalogMap.TryGetValue(node, out var entry))
                {
                    SetIconState(node, Icons.IconState.Regular);
                    if (node.Stroke == null || !node.Stroke.Equals(ToolSolidColor)) node.Stroke = ToolSolidColor;
                }

                node.Opacity = 1;
                if (subtoolVisible.Contains(node)) ShowSubtool(node);
            }
        }
        UpdateOrbitIconsFor(maxIcon);
        ApplyZForMaxIcon(maxIcon);
    }

    private void UpdateOrbitIconsFor(Border maxIcon)
    {
        double orbitRadius = OrbitRadius(maxIcon);
        if (orbitGroups.TryGetValue(maxIcon, out var group))
        {
            group.AngleOffset = GetOrbitAngle(maxIcon);
            group.SetSize(orbitIconSize);
            group.UpdatePositions(orbitRadius);
            try { RefreshSubtoolPositions(maxIcon); } catch { }
            return;
        }
        if (!orbitIconMap.TryGetValue(maxIcon, out var orbitNodes)) return;
        var maxB = AbsoluteLayout.GetLayoutBounds(maxIcon);
        double centerX = maxB.X + maxB.Width / 2.0;
        double centerY = maxB.Y + maxB.Height / 2.0;
        for (int i = 0; i < orbitNodes.Count; i++)
        {
            var node = orbitNodes[i];
            double angleRad = (System.Math.PI * 2.0) * i / orbitNodes.Count + GetOrbitAngle(maxIcon);
            double nodeW = node.WidthRequest > 0 ? node.WidthRequest : orbitIconSize;
            double nodeH = node.HeightRequest > 0 ? node.HeightRequest : orbitIconSize;
            double x = centerX + System.Math.Cos(angleRad) * orbitRadius - nodeW / 2.0;
            double y = centerY + System.Math.Sin(angleRad) * orbitRadius - nodeH / 2.0;
            AbsoluteLayout.SetLayoutBounds(node, new Rect(x, y, nodeW, nodeH));
        }
        try { RefreshSubtoolPositions(maxIcon); } catch { }
    }

    private void CreateIcons()
    {
        for (int i = 0; i < ToolNames.Length; i++)
        {
            if (_displayMode == DisplayMode.Basic && !(i < 4 || i == specialHideIndex)) continue;
            var icon = CreateIcon(ToolNames[i], i);
            icon.ClassId = i.ToString();
            if (i == specialHideIndex) specialHideIcon = icon;
            icons.Add(icon); SafeAdd(icon);
        }
        ArrangeRow();
    }

    private void RefreshOrbitLayouts() { foreach (var icon in maximizedIcons.Where(m => orbitVisible.Contains(m))) UpdateOrbitIconsFor(icon); }

    // Remove duplicate partial declarations — implementations are in other partial files
    //    partial void CreatePillSubtool(Border orbitNode, int paletteIndex);
    //    partial void CreateMultiIconSubtool(Border orbitNode, int paletteIndex);
    //    partial void InvalidateSubtoolBoundaryCache(Border sub);
    //    partial void HideSubtool(Border orbitNode);
    //    partial void ShowSubtool(Border orbitNode);
    //    partial void ToggleSubtool(Border orbitNode, int paletteIndex);
    // Implementations for subtools and helpers live in the other partial files (ToolboxManager.Subtools.cs and ToolboxManager.PillSubtool.cs)

    // OrbitRadius is implemented in ToolboxManager.Subtools.cs; do not redefine here.

    // Hide flags for special behavior
    private bool hideMinimizedActive = false;
    private bool hideAllActive = false;
    // Snapshot of orbit visibility when hiding all
    private HashSet<Border>? _snapshotOrbitVisible;

    private void SetMinimizedHidden(bool hidden)
    {
        hideMinimizedActive = hidden;
        if (hideAllActive) return; // all-hide overrides
        foreach (var icon in icons)
        {
            if (icon == specialHideIcon) continue;
            if (maximizedIcons.Contains(icon)) continue;
            icon.Opacity = hidden ? 0 : 1;
            icon.InputTransparent = hidden;
            // Ensure minimized icons use solid fill unless they have a catalog image; do NOT draw outlines
            if (!iconCatalogMap.ContainsKey(icon))
            {
                icon.Background = new SolidColorBrush(ToolSolidColor);
                // do not set icon.Stroke or draw outlines
            }
        }
    }

    private void SetAllHidden(bool hidden)
    {
        hideAllActive = hidden;
        if (hidden)
        {
            _snapshotOrbitVisible = new HashSet<Border>(orbitVisible);
            foreach (var icon in icons)
            {
                if (icon == specialHideIcon) continue;
                icon.Opacity = 0; icon.InputTransparent = true;
            }
            foreach (var max in maximizedIcons.ToList()) HideOrbitIcons(max);
        }
        else
        {
            hideMinimizedActive = false;
            foreach (var icon in icons)
            {
                if (icon == specialHideIcon) continue;
                icon.Opacity = 1; icon.InputTransparent = false;
            }
            if (_snapshotOrbitVisible != null)
            {
                foreach (var max in maximizedIcons)
                {
                    if (_snapshotOrbitVisible.Contains(max)) ShowOrbitIcons(max); else HideOrbitIcons(max);
                }
            }
            _snapshotOrbitVisible = null;
        }
    }

    private void ToggleSpecialSingle()
    {
        if (hideAllActive) return;
        SetMinimizedHidden(!hideMinimizedActive);
    }

    private void ToggleSpecialDouble()
    {
        SetAllHidden(!hideAllActive);
    }

    private static Color ToolSolidColor = Color.FromArgb("#FF94C0C1");

    public void SetOrbitIconSize(double size)
    {
        if (size <= 0) return;
        orbitIconSize = size;
        // Update existing orbit nodes widths/heights
        foreach (var kv in orbitIconMap.ToList())
        {
            foreach (var node in kv.Value)
            {
                node.WidthRequest = orbitIconSize;
                node.HeightRequest = orbitIconSize;
            }
            UpdateOrbitIconsFor(kv.Key);
        }
    }
    public double GetOrbitIconSize() => orbitIconSize;

    public void SetBaseVariantColor(Color c)
    {
        ToolSolidColor = c;
        // Update placeholder backgrounds for non-catalog icons
        foreach (var icon in icons)
        {
            if (!iconCatalogMap.ContainsKey(icon)) icon.Background = new SolidColorBrush(GetVariantColor(int.Parse(icon.ClassId ?? "0")));
        }
        foreach (var kv in orbitIconMap)
        {
            foreach (var node in kv.Value)
            {
                if (!iconCatalogMap.ContainsKey(node)) node.Background = new SolidColorBrush(GetVariantColor(int.Parse(node.ClassId ?? "0")));
            }
        }
    }
    public Color GetBaseVariantColor() => ToolSolidColor;

    private void CreateBottomStatsBar()
    {
        if (mainLayout == null) return;
        if (!showStatusBar) return;
        if (_bottomStatsBar != null) return;

        _bottomStatsBar = new StatusBar();
        // Initialize text/stats so UI is not empty
        _bottomStatsBar.UpdateFileName("File Name: No File opened");
        _bottomStatsBar.UpdateColorStat("Color 0 of 0");
        _bottomStatsBar.UpdateStitchesStat("Stitches 0 of 0");

// Add to layout
        SafeAddTop(_bottomStatsBar);
        if (_bottomStatsBar is VisualElement vs) vs.ZIndex = 0;
        SafeAdd(_bottomStatsBar);
        PositionBottomStatsBar();
        UpdateRulersDrawable();
        UpdateDrawingSurfaceMargin();
    }

    private DrawingSurface? LocateDrawingSurfaceHost()
    {
        if (_drawingSurfaceHost != null && mainLayout.Children.Contains(_drawingSurfaceHost))
            return _drawingSurfaceHost;
        _drawingSurfaceHost = mainLayout.Children.OfType<DrawingSurface>().FirstOrDefault();
        return _drawingSurfaceHost;
    }

    private void UpdateDrawingSurfaceMargin()
    {
        var host = LocateDrawingSurfaceHost();
        if (host == null) return;

        void Apply()
        {
            // If the bottom ruler is enabled, the RulerDrawable.BottomInset already excludes
            // the status bar area, so do NOT add extra margin here to avoid a visible gap.
            // When rulers are disabled, add a margin equal to the status bar height so content
            // doesn't draw under the status bar.
            double targetBottomMargin = 0;
            if (showStatusBar)
            {
                targetBottomMargin = (rulersEnabled && activeRulers.HasFlag(RulerSides.Bottom)) ? 0 : BottomStatsBarHeight;
            }
            if (System.Math.Abs(host.Margin.Bottom - targetBottomMargin) < 0.1) return;
            var current = host.Margin;
            host.Margin = new Thickness(current.Left, current.Top, current.Right, targetBottomMargin);
        }

        if (Microsoft.Maui.ApplicationModel.MainThread.IsMainThread)
            Apply();
        else
            Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(Apply);
    }

    private void PositionBottomStatsBar()
    {
        if (_bottomStatsBar == null) return;
        double w = (mainLayout != null && mainLayout.Width > 0) ? mainLayout.Width : screenWidth;
        double h = (mainLayout != null && mainLayout.Height > 0) ? mainLayout.Height : screenHeight;
        AbsoluteLayout.SetLayoutBounds(_bottomStatsBar, new Rect(0, h - BottomStatsBarHeight, w, BottomStatsBarHeight));
    }

    private void AttachHoverHandlers(Border icon)
    {
#if WINDOWS
        void OnHandlerChanged(object? s, EventArgs e)
        {
            try
            {
                if (icon.Handler?.PlatformView is Microsoft.UI.Xaml.FrameworkElement fe)
                {
                    fe.PointerEntered -= Fe_PointerEntered;
                    fe.PointerExited -= Fe_PointerExited;
                    fe.PointerEntered += Fe_PointerEntered;
                    fe.PointerExited += Fe_PointerExited;
                    icon.HandlerChanged -= OnHandlerChanged;
                }
            }
            catch { }
        }

        void Fe_PointerEntered(object? sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args)
        {
            try
            {
                _preHoverState[icon] = iconStateMap.TryGetValue(icon, out var s2) ? s2 : Icons.IconState.Regular;
                _preHoverBackground[icon] = icon.Background;
                SetIconState(icon, Icons.IconState.Hover);
            }
            catch { }
        }

        void Fe_PointerExited(object? sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args)
        {
            try
            {
                if (_preHoverState.TryGetValue(icon, out var ps)) SetIconState(icon, ps);
                if (_preHoverBackground.TryGetValue(icon, out var bg)) icon.Background = bg;
                _preHoverState.Remove(icon); _preHoverBackground.Remove(icon);
            }
            catch { }
        }

        if (icon.Handler != null && icon.Handler.PlatformView is Microsoft.UI.Xaml.FrameworkElement fe0)
        {
            fe0.PointerEntered += Fe_PointerEntered;
            fe0.PointerExited += Fe_PointerExited;
        }
        else
        {
            icon.HandlerChanged += OnHandlerChanged;
        }
#else
        // No-op on other platforms
#endif
    }

}
