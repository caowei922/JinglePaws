using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using JinglePaws;

namespace AssetBuilder;

/// <summary>
/// Renders the promotional hero image from the real application artwork, so the picture on
/// the landing page always matches what the pet looks like.
/// Usage: assetbuilder hero output.png [width] [height]
/// </summary>
public static class RenderHero
{
    public static void Run(string[] args)
    {
        if (args.Length < 1) throw new ArgumentException("Usage: output.png [width] [height]");
        var width = args.Length > 1 ? int.Parse(args[1]) : 1400;
        var height = args.Length > 2 ? int.Parse(args[2]) : 900;

        var scene = new Canvas { Width = width, Height = height, Background = Brushes.Transparent };

        // Warm festive backdrop with a soft vignette.
        var backdrop = new RadialGradientBrush
        {
            GradientStops = new GradientStopCollection
            {
                new GradientStop(Color.FromRgb(255, 251, 240), 0),
                new GradientStop(Color.FromRgb(248, 238, 217), .55),
                new GradientStop(Color.FromRgb(231, 214, 187), 1)
            },
            Center = new Point(.42, .34), GradientOrigin = new Point(.42, .34), RadiusX = .8, RadiusY = .8
        };
        scene.Children.Add(new Rectangle { Width = width, Height = height, Fill = backdrop });

        // Snowflakes drifting in the background.
        var rng = new Random(20251224);
        for (var i = 0; i < 54; i++)
        {
            var size = 3 + rng.NextDouble() * 7;
            var flake = new Ellipse
            {
                Width = size, Height = size,
                Fill = Brushes.White, Opacity = .3 + rng.NextDouble() * .5
            };
            Canvas.SetLeft(flake, rng.NextDouble() * width);
            Canvas.SetTop(flake, rng.NextDouble() * height * .8);
            scene.Children.Add(flake);
        }

        // The pet itself, rendered from the application's own drawing code.
        var art = new KittenArt { Width = 760, Height = 670 };
        art.Impacts[0] = .55;
        art.Impacts[2] = .3;
        var pet = new Canvas { Width = 760, Height = 670, Children = { art } };
        var petScale = 0.96;
        var petHost = new Canvas
        {
            Width = 760 * petScale, Height = 670 * petScale,
            RenderTransform = new ScaleTransform(petScale, petScale)
        };
        petHost.Children.Add(pet);
        Canvas.SetLeft(petHost, (width - 760 * petScale) / 2 + 8);
        Canvas.SetTop(petHost, height - 670 * petScale - 10);
        scene.Children.Add(petHost);

        // Measure, arrange and rasterise.
        scene.Measure(new Size(width, height));
        scene.Arrange(new Rect(0, 0, width, height));
        scene.UpdateLayout();

        var raster = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        raster.Render(scene);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(raster));
        var full = System.IO.Path.GetFullPath(args[0]);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        using var stream = File.Create(full);
        encoder.Save(stream);
        Console.WriteLine($"Rendered {full} ({width}x{height})");
    }
}
