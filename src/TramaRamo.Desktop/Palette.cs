using Avalonia.Media;

namespace TramaRamo.Desktop;

// The TramaRamo brand palette, as in the WPF app. Forest is the accent; cream and sand are panels.
internal static class Palette
{
    public static readonly IBrush Forest = new SolidColorBrush(Color.Parse("#2F3B33"));
    public static readonly IBrush Cream = new SolidColorBrush(Color.Parse("#F2EFE6"));
    public static readonly IBrush Sand = new SolidColorBrush(Color.Parse("#D9C9A8"));
    public static readonly IBrush Sage = new SolidColorBrush(Color.Parse("#A3B5A0"));
    public static readonly IBrush Moss = new SolidColorBrush(Color.Parse("#5E7A62"));
}
