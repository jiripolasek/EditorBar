// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.PlatformUI;

namespace JPSoftworks.EditorBar.Controls;

internal static class LabelSymbols
{
    internal static readonly IReadOnlyList<ShapeOption> Shapes =
    [
        new("Circle", "\u25CF", "M7,0 A7,7 0 1 1 7,14 A7,7 0 1 1 7,0 Z"),
        new("Square", "\u25A0", "M0,0 H14 V14 H0 Z"),
        new("Diamond", "\u25C6", "M7,0 L14,7 7,14 0,7 Z"),
        new("Triangle", "\u25B2", "M7,0 L14,13 H0 Z"),
        new("Hexagon", "\u2B22", "M3.5,0 H10.5 L14,6 10.5,12 H3.5 L0,6 Z"),
        new("Star", "\u2605", "M7,0 L9,4.6 14,5.1 10.2,8.5 11.4,13.4 7,10.8 2.6,13.4 3.8,8.5 0,5.1 5,4.6 Z"),
        new("Heart", "\u2665", "M7,13 C5,11 0,7.5 0,4 A3.8,3.8 0 0 1 7,2 A3.8,3.8 0 0 1 14,4 C14,7.5 9,11 7,13 Z"),
        new("Plus", "\u271A", "M5,0 H9 V5 H14 V9 H9 V14 H5 V9 H0 V5 H5 Z"),
    ];

    internal static ShapeOption? FindShape(string? icon) =>
        string.IsNullOrEmpty(icon) ? null : Shapes.FirstOrDefault(shape => shape.Text == icon);

    internal static FrameworkElement? Create(string? icon, Color accent, string? elementId = null)
    {
        if (FindShape(icon) is { } shape)
        {
            var path = new Path
            {
                Width = 14,
                Height = 14,
                Stretch = Stretch.Uniform,
                Data = shape.Geometry,
                StrokeThickness = 0.6,
                StrokeLineJoin = PenLineJoin.Round,
            };
            AutomationProperties.SetName(path, shape.Name);
            path.SetResourceReference(Shape.StrokeProperty, EnvironmentColors.CommandBarTextActiveBrushKey);
            if (accent.A > 0 && !SystemParameters.HighContrast)
            {
                path.Fill = new SolidColorBrush(accent);
            }
            else
            {
                path.SetResourceReference(Shape.FillProperty, EnvironmentColors.CommandBarTextActiveBrushKey);
            }

            return path;
        }

        if (!string.IsNullOrEmpty(icon))
        {
            return new TextBlock
            {
                Text = icon,
                FontFamily = new FontFamily("Segoe UI Emoji"),
                FontSize = 14,
                MaxWidth = 48,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
        }

        return icon == null && elementId != null
            ? new CrispImage { Moniker = ContextLabel.GetDefaultIcon(elementId) } : null;
    }

    internal sealed class ShapeOption(string name, string text, string path)
    {
        internal string Name { get; } = name;

        internal string Text { get; } = text;

        internal Geometry Geometry { get; } = Geometry.Parse(path);
    }
}
