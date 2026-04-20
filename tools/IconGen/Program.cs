using System.Drawing;
using System.Drawing.Drawing2D;

// Generate app icon: dark circle with green 25% arc gauge + center dot
// Matches the tray icon style from TrayIconManager.CreateGaugeIcon

var outputPath = args.Length > 0 ? args[0] : "app.ico";
var sizes = new[] { 16, 20, 24, 32, 48, 64, 256 };
var percent = 25;
var green = Color.FromArgb(76, 195, 138); // #4CC38A — same as tray

var images = new List<(Bitmap bmp, int size)>();

foreach (var size in sizes)
{
    var bmp = new Bitmap(size, size);
    using var g = Graphics.FromImage(bmp);
    g.SmoothingMode = SmoothingMode.AntiAlias;
    g.InterpolationMode = InterpolationMode.HighQualityBicubic;

    float pad = size >= 32 ? 2f : 1f;
    float arcPad = size >= 32 ? 3f : 2f;

    // Background circle — gradient at all usable sizes so the Windows app
    // list (32x32) reads the same as the installer icon (256x256).
    if (size >= 24)
    {
        using var bgPath = new GraphicsPath();
        bgPath.AddEllipse(pad, pad, size - pad * 2, size - pad * 2);
        using var bgGradient = new PathGradientBrush(bgPath)
        {
            CenterColor = Color.FromArgb(65, 65, 72),
            SurroundColors = new[] { Color.FromArgb(32, 32, 38) },
            CenterPoint = new PointF(size * 0.4f, size * 0.35f)
        };
        g.FillEllipse(bgGradient, pad, pad, size - pad * 2, size - pad * 2);

        // Subtle rim so the dark bg reads as a disc even on dark taskbars
        using var borderPen = new Pen(Color.FromArgb(55, 255, 255, 255),
            size >= 64 ? 1.0f : 0.75f);
        g.DrawEllipse(borderPen, pad + 0.5f, pad + 0.5f, size - pad * 2 - 1, size - pad * 2 - 1);
    }
    else
    {
        using var bgBrush = new SolidBrush(Color.FromArgb(45, 45, 50));
        g.FillEllipse(bgBrush, pad, pad, size - pad * 2, size - pad * 2);
    }

    // Usage arc (25% = 90 degrees, starting from top)
    float sweep = percent * 3.6f;
    float penWidth = size switch
    {
        >= 256 => 18f,
        >= 64 => 6f,
        >= 48 => 4.5f,
        >= 32 => 3.5f,
        >= 24 => 3f,
        _ => 2.5f,
    };

    // Glow behind the arc at all sizes ≥ 24
    if (size >= 24)
    {
        using var glowPen = new Pen(Color.FromArgb(45, green), penWidth + (size >= 48 ? 4f : 2f))
            { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(glowPen, arcPad, arcPad, size - arcPad * 2, size - arcPad * 2, -90, sweep);
    }

    using var arcPen = new Pen(green, penWidth) { StartCap = LineCap.Round, EndCap = LineCap.Round };
    g.DrawArc(arcPen, arcPad, arcPad, size - arcPad * 2, size - arcPad * 2, -90, sweep);

    // Center dot
    float dotSize = size switch
    {
        >= 256 => 56f,
        >= 64 => 16f,
        >= 48 => 11f,
        >= 32 => 9f,
        >= 24 => 7f,
        _ => 6f,
    };
    float dotX = (size - dotSize) / 2f;

    if (size >= 24)
    {
        // Gradient dot for every usable size
        using var dotPath = new GraphicsPath();
        dotPath.AddEllipse(dotX, dotX, dotSize, dotSize);
        using var dotGradient = new PathGradientBrush(dotPath)
        {
            CenterColor = Color.FromArgb(140, 240, 185),
            SurroundColors = new[] { green },
            CenterPoint = new PointF(size * 0.45f, size * 0.42f)
        };
        g.FillEllipse(dotGradient, dotX, dotX, dotSize, dotSize);
    }
    else
    {
        using var dotBrush = new SolidBrush(green);
        g.FillEllipse(dotBrush, dotX, dotX, dotSize, dotSize);
    }

    images.Add((bmp, size));
}

// Write ICO file (multi-size)
WriteIco(outputPath, images);

foreach (var (bmp, _) in images)
    bmp.Dispose();

Console.WriteLine($"Icon written to: {Path.GetFullPath(outputPath)}");
Console.WriteLine($"Sizes: {string.Join(", ", sizes.Select(s => $"{s}x{s}"))}");

static void WriteIco(string path, List<(Bitmap bmp, int size)> images)
{
    using var fs = new FileStream(path, FileMode.Create);
    using var writer = new BinaryWriter(fs);

    // ICO header
    writer.Write((short)0);      // reserved
    writer.Write((short)1);      // type: icon
    writer.Write((short)images.Count);

    // Collect PNG data for each image
    var pngData = new List<byte[]>();
    foreach (var (bmp, _) in images)
    {
        using var ms = new MemoryStream();
        bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
        pngData.Add(ms.ToArray());
    }

    // Directory entries (16 bytes each)
    int dataOffset = 6 + images.Count * 16; // header + directory
    for (int i = 0; i < images.Count; i++)
    {
        var size = images[i].size;
        writer.Write((byte)(size >= 256 ? 0 : size)); // width (0 = 256)
        writer.Write((byte)(size >= 256 ? 0 : size)); // height
        writer.Write((byte)0);    // color palette
        writer.Write((byte)0);    // reserved
        writer.Write((short)1);   // color planes
        writer.Write((short)32);  // bits per pixel
        writer.Write(pngData[i].Length); // data size
        writer.Write(dataOffset);        // data offset
        dataOffset += pngData[i].Length;
    }

    // Image data
    foreach (var data in pngData)
        writer.Write(data);
}
