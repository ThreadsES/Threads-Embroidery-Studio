using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Controls.Shapes;
using ThreadsES;

namespace ThreadsES.Controls;

public sealed class DeveloperOptionsPopup : ContentView
{
    private readonly ToolboxManager _toolbox;

    private enum DevTab { Toolbox, Rulers }
    private DevTab _currentTab = DevTab.Toolbox;

    private readonly Slider _orbitOffsetSlider;
    private readonly Label _orbitOffsetValue;
    private readonly Switch _rulersSwitch;
    private readonly CheckBox _topCb;
    private readonly CheckBox _leftCb;
    private readonly CheckBox _bottomCb;
    private readonly CheckBox _rightCb;
    private readonly Slider _thicknessSlider;
    private readonly Label _thicknessValue;
    private readonly Slider _divisionsSlider;
    private readonly Label _divisionsValue;
    private readonly Slider _maxSizeSlider; // Single shared slider
    private readonly Label _maxSizeValue; // Single shared label
    private readonly Button _closeBtn;
    private readonly Grid _tabHeader;
    private readonly ContentView _tabContentHost;
    private readonly Border _frame;
    private readonly VerticalStackLayout _toolboxLayout;
    private readonly VerticalStackLayout _rulersLayout;
    private readonly Button _saveBtn; // Single save button
    private readonly Picker _displayTypePicker;
    private Grid _sidesGrid; // reference to sides grid for visibility toggle

    private double _offsetX;
    private double _offsetY;

    public DeveloperOptionsPopup(ToolboxManager toolbox)
    {
        _toolbox = toolbox;

        // Modern white UI styling
        var labelColor = Color.FromArgb("#333");
        var accentColor = Color.FromArgb("#0078D4");
        var bgColor = Colors.White;
        var borderColor = Color.FromArgb("#E0E0E0");

        // Toolbox controls with value labels
        _orbitOffsetSlider = new Slider { Minimum = 0, Maximum = 200, Value = _toolbox.GetOrbitOffset(), WidthRequest = 180 };
        _orbitOffsetValue = new Label { Text = $"{_toolbox.GetOrbitOffset():F0}", TextColor = accentColor, FontSize = 12, FontAttributes = FontAttributes.Bold, WidthRequest = 50, HorizontalTextAlignment = TextAlignment.End };
        _orbitOffsetSlider.ValueChanged += (_, e) => { _toolbox.SetOrbitOffset(e.NewValue); _orbitOffsetValue.Text = $"{e.NewValue:F0}"; };

        // Orbit icon size control (per-request)
        var orbitIconSizeSlider = new Slider { Minimum = 24, Maximum = 96, Value = _toolbox.GetOrbitIconSize(), WidthRequest = 180 };
        var orbitIconSizeValue = new Label { Text = $"{_toolbox.GetOrbitIconSize():F0}", TextColor = accentColor, FontSize = 12, FontAttributes = FontAttributes.Bold, WidthRequest = 50, HorizontalTextAlignment = TextAlignment.End };
        orbitIconSizeSlider.ValueChanged += (_, e) => { _toolbox.SetOrbitIconSize(e.NewValue); orbitIconSizeValue.Text = $"{e.NewValue:F0}"; };

        // Base variant color picker (cycles presets)
        var baseColorBtn = new Button { Text = "Base Color", BackgroundColor = _toolbox.GetBaseVariantColor(), TextColor = Colors.White, CornerRadius = 6, Padding = new Thickness(10, 6), WidthRequest = 120 };
        baseColorBtn.Clicked += (_, __) =>
        {
            var presets = new[] { Color.FromArgb("#FF94C0C1"), Color.FromArgb("#A5D8FF"), Color.FromArgb("#C9F4AA"), Color.FromArgb("#FFD6A5") };
            var current = _toolbox.GetBaseVariantColor();
            int idx = System.Array.FindIndex(presets, c => c.Equals(current));
            idx = (idx + 1) % presets.Length;
            var next = presets[idx];
            _toolbox.SetBaseVariantColor(next);
            baseColorBtn.BackgroundColor = next;
        };

        // Shared max size slider (used in both tabs)
        _maxSizeSlider = new Slider { Minimum = 80, Maximum = 250, Value = _toolbox.GetMaximizedIconSize(), WidthRequest = 180 };
        _maxSizeValue = new Label { Text = $"{_toolbox.GetMaximizedIconSize():F0}", TextColor = accentColor, FontSize = 12, FontAttributes = FontAttributes.Bold, WidthRequest = 50, HorizontalTextAlignment = TextAlignment.End };
        _maxSizeSlider.ValueChanged += (_, e) => { _toolbox.SetMaximizedIconSize(e.NewValue); _maxSizeValue.Text = $"{e.NewValue:F0}"; };

        // Rulers controls
        _rulersSwitch = new Switch { IsToggled = _toolbox.AreRulersEnabled(), OnColor = accentColor };
        _rulersSwitch.Toggled += (_, e) => 
        { 
            _toolbox.SetRulersEnabled(e.Value);
            // Sync checkboxes from toolbox state (handles default sides)
            SyncCheckboxesFromToolbox();
            UpdateSideCheckboxesEnabled();
        };
        
        var currentSides = _toolbox.GetRulerSides();
        _leftCb = new CheckBox { IsChecked = currentSides.HasFlag(RulerSides.Left), Color = accentColor };
        _topCb = new CheckBox { IsChecked = currentSides.HasFlag(RulerSides.Top), Color = accentColor };
        _bottomCb = new CheckBox { IsChecked = currentSides.HasFlag(RulerSides.Bottom), Color = accentColor };
        _rightCb = new CheckBox { IsChecked = currentSides.HasFlag(RulerSides.Right), Color = accentColor };
        _topCb.CheckedChanged += OnTopCheckedChanged;
        _leftCb.CheckedChanged += OnLeftCheckedChanged;
        _bottomCb.CheckedChanged += OnBottomCheckedChanged;
        _rightCb.CheckedChanged += OnRightCheckedChanged;

        _thicknessSlider = new Slider { Minimum = 12, Maximum = 100, Value = _toolbox.GetRulerThickness(), WidthRequest = 180 };
        _thicknessValue = new Label { Text = $"{_toolbox.GetRulerThickness():F0}", TextColor = accentColor, FontSize = 12, FontAttributes = FontAttributes.Bold, WidthRequest = 50, HorizontalTextAlignment = TextAlignment.End };
        _thicknessSlider.ValueChanged += (_, e) => { _toolbox.SetRulerThickness(e.NewValue); _thicknessValue.Text = $"{e.NewValue:F0}"; };
        
        _divisionsSlider = new Slider { Minimum = 1, Maximum = 20, Value = _toolbox.GetRulerDivisions(), WidthRequest = 180 };
        _divisionsValue = new Label { Text = $"{_toolbox.GetRulerDivisions()}", TextColor = accentColor, FontSize = 12, FontAttributes = FontAttributes.Bold, WidthRequest = 50, HorizontalTextAlignment = TextAlignment.End };
        _divisionsSlider.ValueChanged += (_, e) => { _toolbox.SetRulerDivisions((int)e.NewValue); _divisionsValue.Text = $"{(int)e.NewValue}"; };

        // Show status bar checkbox
        var showStatusCb = new CheckBox { IsChecked = _toolbox.GetShowStatusBar(), Color = accentColor };
        showStatusCb.CheckedChanged += (s, e) => { _toolbox.SetShowStatusBar(e.Value); };

        // Modern close button
        _closeBtn = new Button 
        { 
            Text = "X", 
            BackgroundColor = Colors.Transparent, 
            TextColor = Color.FromArgb("#999"), 
            FontSize = 16,
            WidthRequest = 36, 
            HeightRequest = 36,
            CornerRadius = 18,
            Padding = 0,
            Margin = new Thickness(0, -4, -4, 0)
        };
        _closeBtn.Clicked += (_, _) => IsVisible = false;

        // Single save button
        _saveBtn = new Button 
        { 
            Text = "Save Settings", 
            BackgroundColor = accentColor, 
            TextColor = Colors.White, 
            Padding = new Thickness(20, 10), 
            CornerRadius = 8, 
            FontSize = 13,
            HorizontalOptions = LayoutOptions.Fill,
            Margin = new Thickness(0, 8, 0, 0)
        };
        _saveBtn.Clicked += (_, _) => 
        {
            _toolbox.SavePersistedSettings();
            var originalColor = _saveBtn.BackgroundColor;
            var originalText = _saveBtn.Text;
            _saveBtn.BackgroundColor = Color.FromArgb("#22AA22");
            _saveBtn.Text = "Saved!";
            Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(async () =>
            {
                await System.Threading.Tasks.Task.Delay(1500);
                _saveBtn.BackgroundColor = originalColor;
                _saveBtn.Text = originalText;
            });
        };

        // Display type picker (Basic / Full)
        _displayTypePicker = new Picker { Title = "Display Type", WidthRequest = 180 };
        _displayTypePicker.Items.Add("Basic");
        _displayTypePicker.Items.Add("Full");
        // initialize selection from toolbox
        var currentMode = _toolbox.GetDisplayMode();
        _displayTypePicker.SelectedIndex = currentMode == DisplayMode.Full ? 1 : 0;
        _displayTypePicker.SelectedIndexChanged += (_, _) =>
        {
            var idx = _displayTypePicker.SelectedIndex;
            var mode = idx == 1 ? DisplayMode.Full : DisplayMode.Basic;
            _toolbox.SetDisplayMode(mode);
        };

        // Modern tab buttons placed in a 2-column Grid to avoid obsolete FillAndExpand
        var tabsGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitionCollection
            {
                new ColumnDefinition{ Width = GridLength.Star },
                new ColumnDefinition{ Width = GridLength.Star }
            },
            ColumnSpacing = 8
        };
        var toolboxTabBtn = new Button { Text = "Toolbox", BackgroundColor = accentColor, TextColor = Colors.White, Padding = new Thickness(14, 8), CornerRadius = 8, FontSize = 12, HorizontalOptions = LayoutOptions.Fill };
        var rulersTabBtn = new Button { Text = "Rulers", BackgroundColor = Color.FromArgb("#E8E8E8"), TextColor = labelColor, Padding = new Thickness(14, 8), CornerRadius = 8, FontSize = 12, HorizontalOptions = LayoutOptions.Fill };
        toolboxTabBtn.Clicked += (_, _) => SwitchTab(DevTab.Toolbox, toolboxTabBtn, rulersTabBtn);
        rulersTabBtn.Clicked += (_, _) => SwitchTab(DevTab.Rulers, toolboxTabBtn, rulersTabBtn);
        tabsGrid.Children.Add(toolboxTabBtn); Grid.SetColumn(toolboxTabBtn,0);
        tabsGrid.Children.Add(rulersTabBtn); Grid.SetColumn(rulersTabBtn,1);

        // Header with title above a colored header band
        _tabHeader = new Grid
        {
            RowDefinitions = new RowDefinitionCollection
            {
                new RowDefinition{ Height = GridLength.Auto }, // title row
                new RowDefinition{ Height = GridLength.Auto }   // colored header band
            },
            ColumnDefinitions = new ColumnDefinitionCollection
            {
                new ColumnDefinition{ Width = GridLength.Star },
                new ColumnDefinition{ Width = GridLength.Auto }
            }
        };
        var titleLabel = new Label
        {
            Text = "Developer Options",
            TextColor = Color.FromArgb("#333"),
            FontSize = 18,
            FontAttributes = FontAttributes.Bold,
            HorizontalOptions = LayoutOptions.Start,
            VerticalOptions = LayoutOptions.Center,
            Margin = new Thickness(0, 0, 0, 6)
        };
        Grid.SetRow(titleLabel, 0); Grid.SetColumn(titleLabel, 0); Grid.SetColumnSpan(titleLabel, 2);
        _tabHeader.Children.Add(titleLabel);

        // Colored header band (accent tint) that hosts close button and tabs
        var headerBand = new Grid
        {
            BackgroundColor = Color.FromArgb("#F3F9FF"), // light accent-tinted background
            Padding = new Thickness(10, 8),
            ColumnDefinitions = new ColumnDefinitionCollection
            {
                new ColumnDefinition{ Width = GridLength.Star },
                new ColumnDefinition{ Width = GridLength.Auto }
            },
            RowDefinitions = new RowDefinitionCollection
            {
                new RowDefinition{ Height = GridLength.Auto },
                new RowDefinition{ Height = GridLength.Auto }
            }
        };

        // place close button in header band top-right
        Grid.SetRow(_closeBtn, 0); Grid.SetColumn(_closeBtn, 1);
        headerBand.Children.Add(_closeBtn);
        // place tabs below, spanning columns
        Grid.SetRow(tabsGrid, 1); Grid.SetColumn(tabsGrid, 0); Grid.SetColumnSpan(tabsGrid, 2);
        headerBand.Children.Add(tabsGrid);

        Grid.SetRow(headerBand, 1); Grid.SetColumn(headerBand, 0); Grid.SetColumnSpan(headerBand, 2);
        _tabHeader.Children.Add(headerBand);

        // Toolbox tab content - create slider row container ONCE for Toolbox tab
        var toolboxMaxSizeRow = CreateSliderRow("Max Size", _maxSizeSlider, _maxSizeValue, "px");
        
        _toolboxLayout = new VerticalStackLayout
        {
            Spacing = 20,
            Children =
            {
                CreateSection("Display Type", new HorizontalStackLayout { Spacing = 10, Children = { new Label { Text = "Mode:", TextColor = labelColor, FontSize = 13, VerticalOptions = LayoutOptions.Center }, _displayTypePicker } }),
                CreateSection("Orbit Settings", 
                    CreateSliderRow("Orbit Offset", _orbitOffsetSlider, _orbitOffsetValue, "px")),
                CreateSection("Icon Size", toolboxMaxSizeRow),
                CreateSection("Orbit Icon Size", 
                    CreateSliderRow("Size", orbitIconSizeSlider, orbitIconSizeValue, "px")),
                CreateSection("Base Variant Color", baseColorBtn)
            }
        };

        // Sides checkboxes in a clean grid
        _sidesGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitionCollection
            {
                new ColumnDefinition{ Width = GridLength.Star },
                new ColumnDefinition{ Width = GridLength.Star }
            },
            RowDefinitions = new RowDefinitionCollection
            {
                new RowDefinition{ Height = GridLength.Auto },
                new RowDefinition{ Height = GridLength.Auto }
            },
            RowSpacing = 10,
            ColumnSpacing = 16
        };
        _sidesGrid.Children.Add(CreateCheckRow("Left", _leftCb, labelColor).WithGridPosition(0, 0));
        _sidesGrid.Children.Add(CreateCheckRow("Top", _topCb, labelColor).WithGridPosition(0, 1));
        _sidesGrid.Children.Add(CreateCheckRow("Bottom", _bottomCb, labelColor).WithGridPosition(1, 0));
        _sidesGrid.Children.Add(CreateCheckRow("Right", _rightCb, labelColor).WithGridPosition(1, 1));

        // Rulers tab content
        _rulersLayout = new VerticalStackLayout
        {
            Spacing = 20,
            Children =
            {
                CreateSection("Ruler Enable",
                    new HorizontalStackLayout 
                    { 
                        Spacing = 12, 
                        Children = { new Label { Text = "Enabled", TextColor = labelColor, FontSize = 13, VerticalOptions = LayoutOptions.Center }, _rulersSwitch } 
                    }),
                CreateSection("Active Sides", _sidesGrid),
                CreateSection("Ruler Dimensions",
                    CreateSliderRow("Thickness", _thicknessSlider, _thicknessValue, "px"),
                    CreateSliderRow("Divisions", _divisionsSlider, _divisionsValue, "")),
                CreateSection("Status Bar",
                    CreateCheckRow("Show Status Bar", showStatusCb, labelColor))
            }
        };
        _rulersLayout.IsVisible = false;

        _tabContentHost = new ContentView();
        var tabContainer = new Grid();
        tabContainer.Children.Add(_toolboxLayout);
        tabContainer.Children.Add(_rulersLayout);
        _tabContentHost.Content = tabContainer;

        // Scrollable content area with save button at bottom
        var mainContent = new VerticalStackLayout
        {
            Spacing = 16,
            Children = { _tabHeader, _tabContentHost, _saveBtn }
        };

        var scroll = new ScrollView 
        { 
            Content = mainContent, 
            Orientation = ScrollOrientation.Vertical
        };

        // Modern white frame with shadow, ensure scrollbar doesn't cover content
        _frame = new Border
        {
            Stroke = borderColor,
            StrokeThickness = 1,
            BackgroundColor = bgColor,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            Padding = new Thickness(18, 18, 6, 18), // reduce right padding to prevent scrollbar overlap
            Shadow = new Shadow 
            { 
                Brush = new SolidColorBrush(Color.FromArgb("#40000000")), 
                Radius = 20,
                Offset = new Point(0, 6),
                Opacity = 0.3f
            },
            WidthRequest = 390, // slightly wider to give scrollbar room
            MaximumHeightRequest = 550,
            Content = scroll,
            ZIndex = 1000 // ensure dev popup sits above orbits/subtools
        };

        Content = _frame;
        IsVisible = false;

        // Drag to reposition - use proper offset tracking
        var pan = new PanGestureRecognizer();
        pan.PanUpdated += (_, e) =>
        {
            switch (e.StatusType)
            {
                case GestureStatus.Started:
                    // Store current position
                    _offsetX = AbsoluteLayout.GetLayoutBounds(this).X;
                    _offsetY = AbsoluteLayout.GetLayoutBounds(this).Y;
                    break;
                case GestureStatus.Running:
                    // Update position based on drag
                    double newX = _offsetX + e.TotalX;
                    double newY = _offsetY + e.TotalY;
                    AbsoluteLayout.SetLayoutBounds(this, new Rect(newX, newY, AbsoluteLayout.AutoSize, AbsoluteLayout.AutoSize));
                    break;
                case GestureStatus.Completed:
                case GestureStatus.Canceled:
                    // Final position is already set
                    break;
            }
        };
        _frame.GestureRecognizers.Add(pan);
        UpdateSideCheckboxesEnabled();
    }

    // Helper to create a section with title
    private VerticalStackLayout CreateSection(string title, params View[] content)
    {
        var section = new VerticalStackLayout { Spacing = 10 };
        section.Children.Add(new Label 
        { 
            Text = title, 
            TextColor = Color.FromArgb("#666"), 
            FontSize = 11, 
            FontAttributes = FontAttributes.Bold,
            TextTransform = TextTransform.Uppercase,
            Margin = new Thickness(0, 0, 0, 2)
        });
        
        var contentStack = new VerticalStackLayout { Spacing = 10 };
        foreach (var view in content)
            contentStack.Children.Add(view);
        section.Children.Add(contentStack);
        
        // Only add divider if not the last section
        section.Children.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#EEEEEE"), Margin = new Thickness(-8, 8, -8, 0) });
        return section;
    }

    // Helper to create slider row with label, slider, value and unit
    private HorizontalStackLayout CreateSliderRow(string label, Slider slider, Label valueLabel, string unit)
    {
        var labelWithUnit = new Label 
        { 
            Text = $"{valueLabel.Text} {unit}".Trim(), 
            TextColor = valueLabel.TextColor, 
            FontSize = valueLabel.FontSize, 
            FontAttributes = valueLabel.FontAttributes, 
            WidthRequest = 60, 
            HorizontalTextAlignment = TextAlignment.End 
        };
        
        // Update the label with unit when value changes
        slider.ValueChanged += (_, e) => 
        { 
            labelWithUnit.Text = $"{valueLabel.Text} {unit}".Trim(); 
        };
        
        return new HorizontalStackLayout
        {
            Spacing = 10,
            Children =
            {
                new Label { Text = label, TextColor = Color.FromArgb("#333"), FontSize = 13, WidthRequest = 85, VerticalOptions = LayoutOptions.Center },
                slider,
                labelWithUnit
            }
        };
    }

    // Helper to create checkbox row
    private HorizontalStackLayout CreateCheckRow(string label, CheckBox checkBox, Color labelColor)
    {
        return new HorizontalStackLayout
        {
            Spacing = 8,
            Children =
            {
                checkBox,
                new Label { Text = label, TextColor = labelColor, FontSize = 12, VerticalOptions = LayoutOptions.Center }
            }
        };
    }

    private void SwitchTab(DevTab tab, Button toolboxBtn, Button rulersBtn)
    {
        _currentTab = tab;
        var accentColor = Color.FromArgb("#0078D4");
        var inactiveColor = Color.FromArgb("#E8E8E8");
        var labelColor = Color.FromArgb("#333");
        
        toolboxBtn.BackgroundColor = tab == DevTab.Toolbox ? accentColor : inactiveColor;
        toolboxBtn.TextColor = tab == DevTab.Toolbox ? Colors.White : labelColor;
        rulersBtn.BackgroundColor = tab == DevTab.Rulers ? accentColor : inactiveColor;
        rulersBtn.TextColor = tab == DevTab.Rulers ? Colors.White : labelColor;
        
        _toolboxLayout.IsVisible = tab == DevTab.Toolbox;
        _rulersLayout.IsVisible = tab == DevTab.Rulers;
    }

    private void ApplyRulerSides()
    {
        // If rulers are disabled, preserve stored sides (checkboxes should be disabled but keep their state)
        if (!_toolbox.AreRulersEnabled()) { return; }
        RulerSides sides = RulerSides.None;
        if (_leftCb.IsChecked) sides |= RulerSides.Left;
        if (_topCb.IsChecked) sides |= RulerSides.Top;
        if (_bottomCb.IsChecked) sides |= RulerSides.Bottom;
        if (_rightCb.IsChecked) sides |= RulerSides.Right;
        if (sides == RulerSides.None) sides = RulerSides.Top | RulerSides.Left;
        _toolbox.SetRulerSides(sides);
    }

    private void UpdateSideCheckboxesEnabled()
    {
        bool enabled = _toolbox.AreRulersEnabled();
        _topCb.IsEnabled = enabled; _leftCb.IsEnabled = enabled; _bottomCb.IsEnabled = enabled; _rightCb.IsEnabled = enabled;
        // Hide the entire sides section when rulers are disabled
        if (_sidesGrid != null)
            _sidesGrid.IsVisible = enabled;
        // Also visually dim the rows and prevent interaction when rulers disabled
        foreach (var child in _rulersLayout.Children)
        {
            if (child is VerticalStackLayout vsl)
            {
                foreach (var row in vsl.Children)
                {
                    if (row is HorizontalStackLayout h)
                    {
                        h.Opacity = enabled ? 1.0 : 0.5;
                        h.InputTransparent = !enabled;
                    }
                }
            }
        }
    }

    private void SyncCheckboxesFromToolbox()
    {
        // Read current sides from toolbox and update checkbox states without triggering CheckedChanged recursively
        var sides = _toolbox.GetRulerSides();
        _topCb.CheckedChanged -= OnTopCheckedChanged;
        _leftCb.CheckedChanged -= OnLeftCheckedChanged;
        _bottomCb.CheckedChanged -= OnBottomCheckedChanged;
        _rightCb.CheckedChanged -= OnRightCheckedChanged;

        _topCb.IsChecked = sides.HasFlag(RulerSides.Top);
        _leftCb.IsChecked = sides.HasFlag(RulerSides.Left);
        _bottomCb.IsChecked = sides.HasFlag(RulerSides.Bottom);
        _rightCb.IsChecked = sides.HasFlag(RulerSides.Right);

        _topCb.CheckedChanged += OnTopCheckedChanged;
        _leftCb.CheckedChanged += OnLeftCheckedChanged;
        _bottomCb.CheckedChanged += OnBottomCheckedChanged;
        _rightCb.CheckedChanged += OnRightCheckedChanged;
    }

    private void OnTopCheckedChanged(object? s, CheckedChangedEventArgs e) => ApplyRulerSides();
    private void OnLeftCheckedChanged(object? s, CheckedChangedEventArgs e) => ApplyRulerSides();
    private void OnBottomCheckedChanged(object? s, CheckedChangedEventArgs e) => ApplyRulerSides();
    private void OnRightCheckedChanged(object? s, CheckedChangedEventArgs e) => ApplyRulerSides();
}

static class GridExtensions
{
    public static T WithGridPosition<T>(this T view, int row, int col) where T : View { Grid.SetRow(view, row); Grid.SetColumn(view, col); return view; }
}
