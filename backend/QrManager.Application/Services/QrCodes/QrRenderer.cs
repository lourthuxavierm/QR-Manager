using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using QrManager.Application.Common.Exceptions;

namespace QrManager.Application.Services.QrCodes;

/// <summary>
/// Draws a QR matrix as SVG or PNG. Both use the same shape list, in module units, so they look the same.
/// The quiet zone is always 4 modules, as the QR standard requires. The web app draws the same SVG in qrRenderer.ts: change both together.
/// </summary>
public static class QrRenderer
{
    private const int Quiet = 4;
    /// <summary>Side of the logo area as a share of the symbol: about 5% of its area, well inside level H correction.</summary>
    private const double LogoShare = 0.22;

    private readonly record struct Shape(double X, double Y, double Size, double Radius, string Color);

    public static string ToSvg(bool[,] matrix, QrDesignSpec design)
    {
        var n = matrix.GetLength(0);
        var size = n + 2 * Quiet;
        var frame = design.FrameText is null ? 0 : 6;
        var svg = new StringBuilder();
        svg.Append(CultureInfo.InvariantCulture, $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {size} {size + frame}\" width=\"{size * 10}\" height=\"{(size + frame) * 10}\" shape-rendering=\"geometricPrecision\">");
        svg.Append(CultureInfo.InvariantCulture, $"<rect width=\"{size}\" height=\"{size + frame}\" fill=\"{design.BackgroundColor}\"/>");
        // Neighbours of one colour share a path: separate rectangles leave hairline gaps when scaled. A colour change
        // starts a new path, so the eye's background ring stays between its outer and inner parts.
        string? open = null;
        foreach (var s in Shapes(matrix, design))
        {
            if (s.Color != open)
            {
                if (open is not null) svg.Append("\"/>");
                svg.Append($"<path fill=\"{s.Color}\" d=\"");
                open = s.Color;
            }
            AppendPath(svg, s);
        }
        svg.Append("\"/>");
        if (design.Logo is not null)
        {
            var (start, side) = LogoArea(n);
            svg.Append(CultureInfo.InvariantCulture, $"<image x=\"{start + Quiet + 0.5}\" y=\"{start + Quiet + 0.5}\" width=\"{side - 1}\" height=\"{side - 1}\" preserveAspectRatio=\"xMidYMid meet\" href=\"{design.Logo}\"/>");
        }
        if (design.FrameText is not null)
        {
            svg.Append(CultureInfo.InvariantCulture, $"<rect x=\"2\" y=\"{size - 1}\" width=\"{size - 4}\" height=\"5\" rx=\"1.2\" fill=\"{design.ForegroundColor}\"/>");
            svg.Append(CultureInfo.InvariantCulture, $"<text x=\"{size / 2d}\" y=\"{size + 2.55}\" text-anchor=\"middle\" font-family=\"Arial, Helvetica, sans-serif\" font-weight=\"700\" font-size=\"{Math.Min(3, (size - 6) / (design.FrameText.Length * 0.62))}\" fill=\"{design.BackgroundColor}\">{System.Security.SecurityElement.Escape(design.FrameText)}</text>");
        }
        return svg.Append("</svg>").ToString();
    }

    /// <summary>PNG without a logo or frame text; the web app draws those from the SVG.</summary>
    public static byte[] ToPng(bool[,] matrix, QrDesignSpec design, int targetPixels)
    {
        if (design.Logo is not null || design.FrameText is not null) throw new AppException("A design with a logo or frame text downloads as SVG here. Use the web app for PNG.");
        var modules = matrix.GetLength(0) + 2 * Quiet;
        var scale = Math.Clamp(targetPixels, 128, 4096) / modules;
        scale = Math.Max(scale, 2);
        var side = modules * scale;
        var pixels = new byte[side * side * 3];
        var background = Rgb(design.BackgroundColor);
        for (var i = 0; i < pixels.Length; i += 3) background.CopyTo(pixels, i);

        foreach (var shape in Shapes(matrix, design))
        {
            var color = Rgb(shape.Color);
            var (x0, y0) = ((int)Math.Floor(shape.X * scale), (int)Math.Floor(shape.Y * scale));
            var extent = (int)Math.Ceiling(shape.Size * scale) + 1;
            for (var y = y0; y < Math.Min(y0 + extent, side); y++)
                for (var x = x0; x < Math.Min(x0 + extent, side); x++)
                {
                    var cover = Coverage(shape, x, y, scale);
                    if (cover <= 0) continue;
                    var at = (y * side + x) * 3;
                    for (var c = 0; c < 3; c++) pixels[at + c] = (byte)Math.Round(pixels[at + c] + (color[c] - pixels[at + c]) * cover);
                }
        }
        return EncodePng(pixels, side);
    }

    private static List<Shape> Shapes(bool[,] m, QrDesignSpec design)
    {
        var n = m.GetLength(0);
        var shapes = new List<Shape>();
        var (logoStart, logoSide) = design.Logo is null ? (0, 0) : LogoArea(n);
        for (var row = 0; row < n; row++)
            for (var col = 0; col < n; col++)
            {
                if (!m[row, col] || IsEye(row, col, n)) continue;
                if (row >= logoStart && row < logoStart + logoSide && col >= logoStart && col < logoStart + logoSide) continue;
                shapes.Add(design.ModulePattern switch
                {
                    // Not full circles: smaller or rounder dots leave gaps that some scanners can't read (docs/10-testing/qr-scan-tests.md).
                    "dots" => new Shape(col + Quiet + 0.01, row + Quiet + 0.01, 0.98, 0.41, design.ForegroundColor),
                    "rounded" => new Shape(col + Quiet, row + Quiet, 1, 0.3, design.ForegroundColor),
                    _ => new Shape(col + Quiet, row + Quiet, 1, 0, design.ForegroundColor),
                });
            }

        var eye = design.EyeColor ?? design.ForegroundColor;
        var round = design.EyePattern switch { "circle" => 0.5, "rounded" => 0.28, _ => 0d };
        foreach (var (x, y) in new[] { (0, 0), (n - 7, 0), (0, n - 7) })
        {
            shapes.Add(new Shape(x + Quiet, y + Quiet, 7, 7 * round, eye));
            shapes.Add(new Shape(x + Quiet + 1, y + Quiet + 1, 5, 5 * round, design.BackgroundColor));
            shapes.Add(new Shape(x + Quiet + 2, y + Quiet + 2, 3, 3 * round, eye));
        }
        return shapes;
    }

    private static bool IsEye(int row, int col, int n) => (row < 7 && (col < 7 || col >= n - 7)) || (row >= n - 7 && col < 7);

    private static (int Start, int Side) LogoArea(int n)
    {
        var side = (int)Math.Round(n * LogoShare);
        if (side % 2 == 0) side--;
        return ((n - side) / 2, side);
    }

    private static void AppendPath(StringBuilder svg, Shape s)
    {
        var inv = CultureInfo.InvariantCulture;
        if (s.Radius <= 0)
        {
            svg.Append(inv, $"M{s.X:0.##} {s.Y:0.##}h{s.Size:0.##}v{s.Size:0.##}h-{s.Size:0.##}z");
            return;
        }
        var (r, line) = (s.Radius, Math.Max(s.Size - 2 * s.Radius, 0));
        svg.Append(inv, $"M{s.X + r:0.###} {s.Y:0.###}h{line:0.###}a{r:0.###} {r:0.###} 0 0 1 {r:0.###} {r:0.###}v{line:0.###}a{r:0.###} {r:0.###} 0 0 1 -{r:0.###} {r:0.###}h-{line:0.###}a{r:0.###} {r:0.###} 0 0 1 -{r:0.###} -{r:0.###}v-{line:0.###}a{r:0.###} {r:0.###} 0 0 1 {r:0.###} -{r:0.###}z");
    }

    /// <summary>Share of a pixel covered by a rounded square, from its distance to the edge.</summary>
    private static double Coverage(Shape s, int px, int py, int scale)
    {
        var half = s.Size * scale / 2;
        var dx = Math.Abs(px + 0.5 - (s.X * scale + half)) - (half - s.Radius * scale);
        var dy = Math.Abs(py + 0.5 - (s.Y * scale + half)) - (half - s.Radius * scale);
        var outside = Math.Sqrt(Math.Pow(Math.Max(dx, 0), 2) + Math.Pow(Math.Max(dy, 0), 2)) + Math.Min(Math.Max(dx, dy), 0) - s.Radius * scale;
        return Math.Clamp(0.5 - outside, 0, 1);
    }

    private static byte[] Rgb(string hex) => Convert.FromHexString(hex.AsSpan(1));

    private static byte[] EncodePng(byte[] rgb, int side)
    {
        using var output = new MemoryStream();
        output.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, side);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), side);
        header[8] = 8; // bits per channel
        header[9] = 2; // RGB
        Chunk(output, "IHDR", header);
        using (var data = new MemoryStream())
        {
            using (var zlib = new ZLibStream(data, CompressionLevel.Optimal, leaveOpen: true))
                for (var y = 0; y < side; y++)
                {
                    zlib.WriteByte(0);
                    zlib.Write(rgb, y * side * 3, side * 3);
                }
            Chunk(output, "IDAT", data.ToArray());
        }
        Chunk(output, "IEND", []);
        return output.ToArray();
    }

    private static void Chunk(Stream output, string type, byte[] data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        output.Write(number);
        var body = new byte[4 + data.Length];
        Encoding.ASCII.GetBytes(type, body);
        data.CopyTo(body, 4);
        output.Write(body);
        BinaryPrimitives.WriteUInt32BigEndian(number, Crc32(body));
        output.Write(number);
    }

    private static uint Crc32(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        }
        return ~crc;
    }
}
