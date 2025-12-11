using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace ThreadsES.Controls
{
    // Simple bottom status bar control for file stats
    public class StatusBar : Border
    {
        public const double BarHeight = 28.0;

        private readonly Label _colorLabel;
        private readonly Label _stitchesLabel;
        private readonly Label _fileLabel;

        public StatusBar()
        {
            HeightRequest = BarHeight;
            Background = Colors.LightGray;
            Stroke = Colors.DarkGray;
            StrokeThickness = 1;
            Padding = new Thickness(8, 0);
            HorizontalOptions = LayoutOptions.Fill;

            _colorLabel = new Label { Text = "Color 0 of 0", FontSize = 12, TextColor = Colors.Black, VerticalTextAlignment = TextAlignment.Center, HorizontalTextAlignment = TextAlignment.Center };
            _stitchesLabel = new Label { Text = "Stitches 0 of 0", FontSize = 12, TextColor = Colors.Black, VerticalTextAlignment = TextAlignment.Center, HorizontalTextAlignment = TextAlignment.Center };
            _fileLabel = new Label { Text = "File Name: No File opened", FontSize = 12, TextColor = Colors.Black, VerticalTextAlignment = TextAlignment.Center, HorizontalTextAlignment = TextAlignment.Center };

            var leftGroup = new HorizontalStackLayout { Spacing = 12, VerticalOptions = LayoutOptions.Center, Children = { _fileLabel } };
            var rightGroup = new HorizontalStackLayout { Spacing = 12, VerticalOptions = LayoutOptions.Center, Children = { _colorLabel, _stitchesLabel } };

            var grid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitionCollection
                {
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = GridLength.Star },
                    new ColumnDefinition { Width = GridLength.Auto }
                },
                VerticalOptions = LayoutOptions.Center,
                Background = Colors.LightGray
            };

            grid.Children.Add(leftGroup);
            Grid.SetColumn(leftGroup, 0);
            grid.Children.Add(rightGroup);
            Grid.SetColumn(rightGroup, 2);

            Content = grid;
            ZIndex = 1000;
        }

        public void UpdateColorStat(string text)
        {
            _colorLabel.Text = text;
        }
        public void UpdateStitchesStat(string text)
        {
            _stitchesLabel.Text = text;
        }
        public void UpdateFileName(string text)
        {
            _fileLabel.Text = text;
        }
    }
}
