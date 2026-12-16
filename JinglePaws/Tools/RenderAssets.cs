using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace AssetBuilder;

/// <summary>Rebuilds Assets/drum-kit.png and app.ico from the editable vector artwork.</summary>
public static class RenderAssets
{
    public static void Run(string[] args)
    {
        if (args.Length < 2) throw new ArgumentException("Usage: source.svg output.png [icon.ico]");
        var svg = File.ReadAllText(args[0]);
        var root = System.Xml.Linq.XDocument.Parse(svg).Root!;
        // Render onto an explicit canvas so the viewBox, not the drawing bounds, defines the frame.
        var viewBox = root.Attribute("viewBox")?.Value?.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries).Select(double.Parse).ToArray() ?? new[] { 0d, 0d, 760d, 670d };
        var viewWidth = viewBox[2];
        var viewHeight = viewBox[3];
        const int scale = 2;
        var pixelWidth = (int)Math.Round(viewWidth * scale);
        var pixelHeight = (int)Math.Round(viewHeight * scale);
        svg = svg.Replace("xmlns:xlink=\"http://www.w3.org/1999/xlink\"", "").Replace("xlink:href", "href");
        using var doc = new Svg.Skia.SKSvg();
        doc.FromSvg(svg);
        using var surface = SkiaSharp.SKSurface.Create(new SkiaSharp.SKImageInfo(pixelWidth, pixelHeight, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Premul));
        surface.Canvas.Clear(SkiaSharp.SKColors.Transparent);
        surface.Canvas.Scale((float)scale);
        surface.Canvas.Translate((float)(-viewBox[0]), (float)(-viewBox[1]));
        surface.Canvas.DrawPicture(doc.Picture!);
        using (var stream = File.Create(args[1])) surface.Snapshot().Encode(SkiaSharp.SKEncodedImageFormat.Png, 100).SaveTo(stream);
        if (args.Length > 2)
        {
            var sizes = new[] { 16, 24, 32, 48, 64, 128, 256 };
            var bitmaps = new Bitmap[sizes.Length];
            using var src = new Bitmap(args[1]);
            for (var i = 0; i < sizes.Length; i++)
            {
                bitmaps[i] = new Bitmap(sizes[i], sizes[i], PixelFormat.Format32bppArgb);
                using var g = Graphics.FromImage(bitmaps[i]); g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                // Crop the bass drum with its wreath: the recognisable holiday emblem.
                var crop = new Rectangle(pixelWidth / 2 - 150, pixelHeight / 2 - 190, 300, 300);
                g.DrawImage(src, new Rectangle(0, 0, sizes[i], sizes[i]), crop, GraphicsUnit.Pixel);
            }
            using var fs = File.Create(args[2]); var writer = new BinaryWriter(fs);
            writer.Write((short)0); writer.Write((short)1); writer.Write((short)bitmaps.Length);
            var cursor = 6 + 16 * bitmaps.Length;
            for (var i = 0; i < bitmaps.Length; i++)
            {
                using var data = new MemoryStream(); bitmaps[i].Save(data, ImageFormat.Png);
                writer.Write((byte)(sizes[i] == 256 ? 0 : sizes[i])); writer.Write((byte)(sizes[i] == 256 ? 0 : sizes[i])); writer.Write((byte)0); writer.Write((byte)0);
                writer.Write((short)1); writer.Write((short)32); writer.Write((int)data.Length); writer.Write((int)cursor);
                cursor += (int)data.Length;
            }
            for (var i = 0; i < bitmaps.Length; i++) bitmaps[i].Save(fs, ImageFormat.Png);
        }
        Console.WriteLine("Rendered " + args[1]);
    }
}
