using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NewLife.Imaging.Codecs;
using NewLife.Imaging.Drawing;
using NewLife.Vision;
using NewLife.Vision.Barcode;
using NewLife.Vision.Calib;
using NewLife.Vision.Match;
using NewLife.Vision.Measure;
using NewLife.Vision.Ocr;
using NewLife.Vision.Prep;

/// <summary>核心链路性能基线：自带的轻量计时器，不依赖外部基准框架</summary>
/// <remarks>
/// 用 Stopwatch 计时：先热身若干次，再按各场景的迭代次数取平均、最小值与内存分配。
/// 之所以不引入基准框架，是因为本库程序集版本带通配符，外部框架的克隆编译会因确定性构建失败。
/// </remarks>
public sealed class VisionBenchmarks
{
    private VisionImage _qr = null!;
    private VisionImage _code128 = null!;
    private VisionImage _text = null!;
    private VisionImage _shapes = null!;
    private VisionImage _lines = null!;
    private VisionImage _ring = null!;
    private VisionImage _scene = null!;
    private VisionImage _template = null!;
    private IList<CalibrationView> _views = null!;

    private readonly ManagedBarcodeReader _barcodeReader = new();
    private readonly OcrPipeline _ocr = new(new TemplateOcrRecognizer());
    private readonly CrossCorrelationMatcher _matcher = new();

    /// <summary>准备全部测试图</summary>
    public void Setup()
    {
        _qr = Load("sample-qr.png");
        _code128 = Load("sample-code128.png");
        _text = RenderText("A2-2026");
        _shapes = BuildShapes();
        _lines = BuildLines();
        _ring = BuildRing();
        _scene = BuildScene();
        _template = Crop(_scene, 40, 40, 60, 40);
        _views = BuildCalibrationViews();
    }

    /// <summary>跑完全部场景并输出结果</summary>
    /// <param name="scale">迭代次数倍数，1 为默认</param>
    public void RunAll(Double scale)
    {
        var results = new List<(String Name, Double Mean, Double Min, Double Alloc)>
        {
            Measure("二维码解码 400x400", 40, () => _barcodeReader.Read(_qr).Count, scale),
            Measure("一维码解码 400x400", 40, () => _barcodeReader.Read(_code128).Count, scale),
            Measure("模板文字识别 7 字符", 200, () => _ocr.RecognizeAsync(_text).GetAwaiter().GetResult().Regions.Count, scale),
            Measure("倾斜角估计 640x480", 100, () => new DeskewPreprocessor().Estimate(_scene), scale),
            Measure("2x2 网格透视矫正 640x480", 60, () => new PerspectivePreprocessor { Corners = [new VisionPoint(20, 20), new VisionPoint(600, 30), new VisionPoint(590, 450), new VisionPoint(30, 440)] }.Process(_scene, new PreprocessContext()), scale),
            Measure("连通域与形状 640x480", 30, () => new ConnectedComponentsAnalyzer().Analyze(_shapes).Count, scale),
            Measure("霍夫直线 320x240", 20, () => new HoughLineDetector().Detect(_lines, new LineDetectionOptions { MinLength = 40, Votes = 40 }).Count, scale),
            Measure("霍夫圆 200x200", 20, () => new HoughCircleDetector().Detect(_ring, new CircleDetectionOptions { MinRadius = 20, MaxRadius = 60, Votes = 40 }).Count, scale),
            Measure("归一化互相关 640x480 模板 60x40", 20, () => { var items = _matcher.Match(_scene, _template); return items.Count == 0 ? 0 : items[0].Score; }, scale),
            Measure("特征点配准 640x480", 10, () => new FeatureRegistrar().Match(_scene, _template).Count, scale),
            Measure("感知哈希 400x400", 300, () => new ImageHasher().Compute(_qr), scale),
            Measure("标定 5 视图 x 24 点", 5, () => new CameraCalibrator().Calibrate(_views, 640, 480).ReprojectionError, scale),
        };

        Console.WriteLine();
        Console.WriteLine("| 场景 | 平均 (ms) | 最快 (ms) | 分配 (KB) |");
        Console.WriteLine("|------|----------:|----------:|----------:|");
        foreach (var item in results)
        {
            Console.WriteLine($"| {item.Name} | {item.Mean:F3} | {item.Min:F3} | {item.Alloc:F1} |");
        }
    }

    private static (String Name, Double Mean, Double Min, Double Alloc) Measure(String name, Int32 iterations, Func<Object> action, Double scale)
    {
        var count = Math.Max(1, (Int32)Math.Round(iterations * scale));

        // 热身：不计入结果，等 JIT 与缓存稳定
        for (var i = 0; i < Math.Min(5, count); i++) action();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        var before = GC.GetAllocatedBytesForCurrentThread();
        var times = new Double[count];
        var watch = new Stopwatch();
        for (var i = 0; i < count; i++)
        {
            watch.Restart();
            var result = action();
            watch.Stop();
            times[i] = watch.Elapsed.TotalMilliseconds;
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        return (name, times.Average(), times.Min(), allocated / 1024.0 / count);
    }

    private static VisionImage Load(String name)
    {
        var assembly = typeof(VisionBenchmarks).Assembly;
        var resource = Array.Find(assembly.GetManifestResourceNames(), e => e.EndsWith(name, StringComparison.Ordinal));
        if (resource == null) throw new InvalidOperationException($"找不到内嵌夹具 {name}");

        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);

        return ImageCodecs.Decode(buffer.ToArray()).ToVisionImage();
    }

    private static VisionImage Canvas(Int32 width, Int32 height)
    {
        var pixels = new Byte[width * height];
        for (var i = 0; i < pixels.Length; i++) pixels[i] = 255;

        return new VisionImage(pixels, 0, width, height, width, VisionPixelFormat.Gray8);
    }

    private static void Darken(VisionImage image, Int32 x, Int32 y)
    {
        if (x < 0 || x >= image.Width || y < 0 || y >= image.Height) return;
        image.GetRowSpan(y)[x] = 0;
    }

    /// <summary>用内置点阵字体渲染一行文字</summary>
    private static VisionImage RenderText(String text, Int32 scale = 4, Int32 spacing = 3)
    {
        var charWidth = BitmapFont.CharWidth * scale;
        var charHeight = BitmapFont.CharHeight * scale;
        var width = text.Length * (charWidth + spacing) + spacing * 2;
        var height = charHeight + spacing * 2;
        var image = Canvas(width, height);

        var glyphs = BitmapFont.GlyphSource;
        for (var i = 0; i < text.Length; i++)
        {
            if (!glyphs.TryGetGlyph(text[i], out var glyph)) continue;

            var originX = spacing + i * (charWidth + spacing);
            for (var y = 0; y < glyph.Height; y++)
            {
                for (var x = 0; x < glyph.Width; x++)
                {
                    if (glyph.GetCoverage(x, y) < 128) continue;

                    for (var sy = 0; sy < scale; sy++)
                    {
                        var row = image.GetRowSpan(spacing + y * scale + sy);
                        for (var sx = 0; sx < scale; sx++) row[originX + x * scale + sx] = 0;
                    }
                }
            }
        }

        return image;
    }

    /// <summary>40 个矩形块，模拟工业件计数场景</summary>
    private static VisionImage BuildShapes()
    {
        var image = Canvas(640, 480);
        var index = 0;
        for (var y = 20; y < 440; y += 70)
        {
            for (var x = 20; x < 600; x += 100)
            {
                var width = 40 + index % 3 * 10;
                var height = 30 + index % 4 * 8;
                for (var iy = 0; iy < height; iy++)
                {
                    for (var ix = 0; ix < width; ix++) Darken(image, x + ix, y + iy);
                }
                index++;
            }
        }

        return image;
    }

    /// <summary>横竖各若干条线，模拟边缘量测</summary>
    private static VisionImage BuildLines()
    {
        var image = Canvas(320, 240);
        for (var i = 0; i < 6; i++)
        {
            var y = 30 + i * 30;
            for (var x = 20; x < 300; x++) Darken(image, x, y);

            var vx = 30 + i * 45;
            for (var yy = 20; yy < 220; yy++) Darken(image, vx, yy);
        }

        return image;
    }

    private static VisionImage BuildRing()
    {
        var image = Canvas(200, 200);
        const Int32 steps = 4000;
        for (var i = 0; i < steps; i++)
        {
            var angle = 2 * Math.PI * i / steps;
            Darken(image, (Int32)Math.Round(100 + 40 * Math.Cos(angle)), (Int32)Math.Round(100 + 40 * Math.Sin(angle)));
        }

        return image;
    }

    /// <summary>棋盘加噪声，模拟真实工位画面</summary>
    private static VisionImage BuildScene()
    {
        var image = Canvas(640, 480);
        for (var y = 0; y < 480; y++)
        {
            var row = image.GetRowSpan(y);
            for (var x = 0; x < 640; x++)
            {
                var value = (x / 32 + y / 32) % 2 == 0 ? 40 : 210;
                row[x] = (Byte)(value + (x * 7 + y * 13) % 20);
            }
        }

        return image;
    }

    private static VisionImage Crop(VisionImage source, Int32 left, Int32 top, Int32 width, Int32 height)
    {
        var pixels = new Byte[width * height];
        for (var y = 0; y < height; y++)
        {
            var row = source.GetRowSpan(top + y);
            for (var x = 0; x < width; x++) pixels[y * width + x] = row[left + x];
        }

        return new VisionImage(pixels, 0, width, height, width, VisionPixelFormat.Gray8);
    }

    /// <summary>合成 5 个姿态的平面标靶投影</summary>
    private static IList<CalibrationView> BuildCalibrationViews()
    {
        var truth = new CameraIntrinsics { Fx = 900, Fy = 880, Cx = 328, Cy = 244, K1 = -0.12, K2 = 0.06 };
        var grid = new List<VisionPoint>();
        for (var y = 0; y < 4; y++)
        {
            for (var x = 0; x < 6; x++) grid.Add(new VisionPoint(x * 30, y * 30));
        }

        (Double Ax, Double Ay, Double Tx, Double Ty)[] poses =
        [
            (0.00, 0.00, 0, 0),
            (-0.20, 0.15, -40, -20),
            (0.18, -0.22, 30, 25),
            (-0.05, 0.25, -20, 30),
            (0.22, 0.05, 20, -30),
        ];

        var views = new List<CalibrationView>();
        foreach (var pose in poses)
        {
            var cx = Math.Cos(pose.Ax);
            var sx = Math.Sin(pose.Ax);
            var cy = Math.Cos(pose.Ay);
            var sy = Math.Sin(pose.Ay);
            Double[][] r = [[cy, 0, sy], [sx * sy, cx, -sx * cy], [-cx * sy, sx, cx * cy]];
            Double[] t = [pose.Tx, pose.Ty, 420];

            var points = new List<VisionPoint>();
            foreach (var point in grid)
            {
                var xc = r[0][0] * point.X + r[0][1] * point.Y + t[0];
                var yc = r[1][0] * point.X + r[1][1] * point.Y + t[1];
                var zc = r[2][0] * point.X + r[2][1] * point.Y + t[2];

                var (xd, yd) = truth.Distort(xc / zc, yc / zc);
                var (u, v) = truth.ToPixel(xd, yd);
                points.Add(new VisionPoint(u, v));
            }

            views.Add(new CalibrationView { ObjectPoints = grid, ImagePoints = points });
        }

        return views;
    }
}
