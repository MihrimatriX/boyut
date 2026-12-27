using Boyut.App.Services;
using Boyut.Core.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Boyut.App.Controls;

public sealed record TrendPoint(string Id, DateTime ScannedAtUtc, long TotalBytes, string Label, string Tooltip);

/// <summary>
/// Compact chronological bar chart of saved scans for one root. Highlights the selected "before" and "after"
/// scans; clicking any bar selects it for quick comparison on the Changes page.
/// </summary>
public sealed partial class TrendChart : Grid
{
    private readonly Canvas canvas = new() { Height = 56 };
    private readonly TextBlock leftLabel = new() { FontSize = 11 };
    private readonly TextBlock rightLabel = new() { FontSize = 11, HorizontalAlignment = HorizontalAlignment.Right };

    public TrendChart()
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowSpacing = 4;

        Grid.SetRow(canvas, 0);
        Children.Add(canvas);

        var footer = new Grid();
        footer.Children.Add(leftLabel);
        footer.Children.Add(rightLabel);
        Grid.SetRow(footer, 1);
        Children.Add(footer);

        SizeChanged += (_, _) => Render();
        ActualThemeChanged += (_, _) => Render();
    }

    public static readonly DependencyProperty ItemsProperty = DependencyProperty.Register(
        nameof(Items), typeof(object), typeof(TrendChart), new PropertyMetadata(null, (d, _) => ((TrendChart)d).Render()));

    public IReadOnlyList<TrendPoint>? Items
    {
        get => GetValue(ItemsProperty) as IReadOnlyList<TrendPoint>;
        set => SetValue(ItemsProperty, value);
    }

    public static readonly DependencyProperty BeforeIdProperty = DependencyProperty.Register(
        nameof(BeforeId), typeof(string), typeof(TrendChart), new PropertyMetadata(null, (d, _) => ((TrendChart)d).Render()));

    public string? BeforeId
    {
        get => GetValue(BeforeIdProperty) as string;
        set => SetValue(BeforeIdProperty, value);
    }

    public static readonly DependencyProperty AfterIdProperty = DependencyProperty.Register(
        nameof(AfterId), typeof(string), typeof(TrendChart), new PropertyMetadata(null, (d, _) => ((TrendChart)d).Render()));

    public string? AfterId
    {
        get => GetValue(AfterIdProperty) as string;
        set => SetValue(AfterIdProperty, value);
    }

    public event EventHandler<TrendPoint>? PointClicked;

    private void Render()
    {
        canvas.Children.Clear();
        var items = Items;
        double width = ActualWidth;
        double height = canvas.Height;
        bool dark = ActualTheme == ElementTheme.Dark;
        var labelBrush = new SolidColorBrush(dark ? Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0xA0, 0x00, 0x00, 0x00));
        leftLabel.Foreground = labelBrush;
        rightLabel.Foreground = labelBrush;

        if (items is null || items.Count == 0 || width < 16)
        {
            leftLabel.Text = "";
            rightLabel.Text = "";
            return;
        }

        // Baseline: scale bars so small changes across huge drives remain clearly visible while never collapsing to 0.
        long max = items.Max(p => p.TotalBytes);
        long min = items.Min(p => p.TotalBytes);
        long floor = max == min ? 0 : Math.Max(0, min - (max - min) / 3);
        double span = Math.Max(1, max - floor);

        double gap = items.Count > 24 ? 2 : 4;
        double slotWidth = Math.Min(36, Math.Max(6, (width - gap * (items.Count - 1)) / items.Count));
        double totalWidth = slotWidth * items.Count + gap * (items.Count - 1);
        double startX = Math.Max(0, width - totalWidth); // right-align recent history when few scans exist

        var neutral = new SolidColorBrush(dark ? Color.FromArgb(0x55, 0x9E, 0xB8, 0xD4) : Color.FromArgb(0x60, 0x5B, 0x86, 0xB5));
        var beforeBrush = new SolidColorBrush(Ui.Hex("#D98E45"));
        var afterBrush = new SolidColorBrush(Ui.Hex("#3B82F6"));

        for (int i = 0; i < items.Count; i++)
        {
            var point = items[i];
            double ratio = Math.Clamp((point.TotalBytes - floor) / span, 0.12, 1.0);
            double barHeight = Math.Max(6, ratio * (height - 4));
            bool isBefore = string.Equals(point.Id, BeforeId, StringComparison.OrdinalIgnoreCase);
            bool isAfter = string.Equals(point.Id, AfterId, StringComparison.OrdinalIgnoreCase);

            var bar = new Border
            {
                Width = slotWidth,
                Height = barHeight,
                CornerRadius = new CornerRadius(3, 3, 1, 1),
                Background = isAfter ? afterBrush : isBefore ? beforeBrush : neutral,
            };

            string tag = isAfter ? L.T(" (Sonraki)") : isBefore ? L.T(" (Önceki)") : "";
            ToolTipService.SetToolTip(bar, point.Tooltip + tag + L.T("\nKarşılaştırmak için tıklayın"));
            AutomationProperties.SetName(bar, point.Tooltip);
            bar.PointerEntered += (_, _) => bar.Opacity = 0.8;
            bar.PointerExited += (_, _) => bar.Opacity = 1;
            bar.Tapped += (_, e) => { e.Handled = true; PointClicked?.Invoke(this, point); };

            Canvas.SetLeft(bar, startX + i * (slotWidth + gap));
            Canvas.SetTop(bar, height - barHeight);
            canvas.Children.Add(bar);
        }

        leftLabel.Text = $"{items[0].Label} ({Ui.Size(items[0].TotalBytes)})";
        rightLabel.Text = $"{items[^1].Label} ({Ui.Size(items[^1].TotalBytes)})";
    }
}
