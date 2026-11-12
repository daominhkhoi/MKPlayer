using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace MKPlayer;

/// <summary>
/// Tooltip system. <c>local:Help.Text="Tên|Giải thích|Phím tắt"</c> builds a themed tooltip with feature name,
/// short explanation and optional shortcut, and mirrors it to automation (screen readers / keyboard focus help).
/// </summary>
public static class Help
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(Help), new PropertyMetadata(null, Changed));

    public static string? GetText(DependencyObject d) => (string?)d.GetValue(TextProperty);
    public static void SetText(DependencyObject d, string? value) => d.SetValue(TextProperty, value);

    public static (string Title, string? Body, string? Shortcut) Split(string text)
    {
        var parts = text.Split('|');
        string? Part(int i) => parts.Length > i && parts[i].Trim().Length > 0 ? parts[i].Trim() : null;
        return (parts[0].Trim(), Part(1), Part(2));
    }

    public static object Build(string text)
    {
        var (title, body, shortcut) = Split(text);
        var panel = new StackPanel { MaxWidth = 300 };
        panel.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.None });
        if (body is not null)
            panel.Children.Add(new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.None, Margin = new Thickness(0, 3, 0, 0), Opacity = .85 });
        if (shortcut is not null)
        {
            var key = new Border { CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, BorderThickness = new Thickness(1) };
            key.SetResourceReference(Border.BorderBrushProperty, "StrokeBrush");
            key.Child = new TextBlock { Text = shortcut, FontFamily = new System.Windows.Media.FontFamily("Consolas"), FontSize = 11 };
            panel.Children.Add(key);
        }
        return panel;
    }

    private static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element || e.NewValue is not string text || text.Length == 0) return;
        var (title, body, shortcut) = Split(text);
        element.ToolTip = Build(text);
        ToolTipService.SetShowOnDisabled(element, true);
        // Visible text stays the accessible name; the tooltip title only names icon-only controls.
        if (string.IsNullOrEmpty(AutomationProperties.GetName(element)) && element is not ContentControl { Content: string { Length: > 1 } })
            AutomationProperties.SetName(element, title);
        AutomationProperties.SetHelpText(element, string.Join(" ", new[] { body, shortcut is null ? null : "Phím tắt " + shortcut }.OfType<string>()));
    }
}
