using NewLife.Vision;
using NewLife.Vision.Barcode;
using NewLife.Vision.Calib;
using NewLife.Vision.Detection;
using NewLife.Vision.Face;
using NewLife.Vision.Match;
using NewLife.Vision.Measure;
using NewLife.Vision.Ocr;

// AOT 冒烟：覆盖核心契约、像素模型与主要内置算法，验证 NativeAOT 编译与运行期兼容性

Console.WriteLine("===== AotSmoke：NewLife.Vision NativeAOT 冒烟 =====");
Console.WriteLine($"Runtime: {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}");

var image = VisionImage.Create(32, 24, VisionPixelFormat.Rgb24);
for (var y = 0; y < image.Height; y++)
{
    var row = image.GetRowSpan(y);
    for (var x = 0; x < row.Length; x++)
    {
        row[x] = (Byte)(x + y);
    }
}

if (image.Stride != 96 || image.Data.Length != 2304) throw new InvalidOperationException("紧凑布局计算错误");

var clone = image.Clone();
if (clone.Data.Length != image.Data.Length) throw new InvalidOperationException("克隆数据长度错误");

var result = new VisionResult
{
    Text = "AOT",
    Regions = [new TextRegion { Text = "AOT", Score = 0.99, X = 0, Y = 0, Width = 32, Height = 8 }],
    Barcodes = [new BarcodeResult { Text = "1234567890", Format = BarcodeFormat.Code128, Width = 32, Height = 8 }],
    Elapsed = TimeSpan.FromMilliseconds(1),
    Provider = "AotSmoke",
};

Console.WriteLine($"Image: {image.Width}x{image.Height} {image.Format} stride={image.Stride} bytes={image.Data.Length}");
Console.WriteLine($"Result: text={result.Text} regions={result.Regions.Count} barcodes={result.Barcodes.Count}");

// 内置识别器同样要能在 NativeAOT 下运行：空白图上跑一遍条码与文字识别
_ = new BarcodePipeline(new ManagedBarcodeReader()).Read(image);
var ocr = await new TemplateOcrRecognizer().RecognizeAsync(image);
Console.WriteLine($"Engines: barcode=OK ocr={ocr.Provider}");

// 几何测量、霍夫与指纹：验证数组池、SIMD 与几何计算在 AOT 下可用
var board = BuildBoard();
var components = new ConnectedComponentsAnalyzer().Analyze(board);
var lines = new HoughLineDetector().Detect(board, new LineDetectionOptions { MinLength = 8, Votes = 8 });
var circles = new HoughCircleDetector().Detect(board, new CircleDetectionOptions { MinRadius = 3, MaxRadius = 12, Votes = 6 });
var hasher = new ImageHasher();
var fingerprint = hasher.Compute(board);
Console.WriteLine($"Geometry: components={components.Count} lines={lines.Count} circles={circles.Count} hash={fingerprint:X16} distance={ImageHasher.Distance(fingerprint, hasher.Compute(board))}");

// 模板匹配与特征配准：SIMD 点积与积分图路径（取含直线与圆环的一块，避免拿到纯色区域）
var template = Crop(board, 10, 2, 16, 12);
var matches = new CrossCorrelationMatcher().Match(board, template);
var registrations = new FeatureRegistrar().Match(board, template);
Console.WriteLine($"Match: ncc={matches.Count} feature={registrations.Count}");

// 相机标定与畸变矫正：线性代数与迭代优化路径
var intrinsics = new CameraCalibrator().Calibrate(BuildCalibrationViews(), 64, 48);
var rectified = new ImageUndistorter().Undistort(board, intrinsics);
Console.WriteLine($"Calib: {intrinsics} error={intrinsics.ReprojectionError:F4} rectified={rectified.Width}x{rectified.Height}");

// 人脸比对（无模型基线）与分割/姿态解码：纯数学换算
var faceScore = new GridFaceMatcher().Compare(board, board);
var segmentation = YoloSegPostprocessor.Decode(
    [
        new Single[] { 6, 6, 8, 8, 0.9f, 1f },
        new Single[4],
    ],
    1,
    new YoloSegOptions { ClassCount = 1, MaskCount = 1, MaskWidth = 2, MaskHeight = 2, InputWidth = 2, InputHeight = 2 });
var poses = YoloPosePostprocessor.Decode(new Single[] { 6, 6, 8, 8, 0.9f, 2, 3, 0.8f }, 1, new YoloPoseOptions { ClassCount = 1, KeypointCount = 1 });
Console.WriteLine($"Face: score={faceScore:F2} seg={segmentation.Count} pose={poses.Count} kp={poses[0].Keypoints.Count}");

// 触碰枚举与扩展方法，确保裁剪分析器覆盖公开面
_ = VisionPixelFormat.Gray8.GetBytesPerPixel();
return 0;

static VisionImage BuildBoard()
{
    var image = VisionImage.Create(64, 48, VisionPixelFormat.Gray8);
    for (var y = 0; y < image.Height; y++) image.GetRowSpan(y).Fill(255);

    // 一个圆环与几条直线，够触发霍夫分支
    for (var i = 0; i < 720; i++)
    {
        var angle = 2 * Math.PI * i / 720;
        var x = (Int32)Math.Round(32 + 12 * Math.Cos(angle));
        var y = (Int32)Math.Round(24 + 12 * Math.Sin(angle));
        if (x >= 0 && x < image.Width && y >= 0 && y < image.Height) image.GetRowSpan(y)[x] = 0;
    }
    for (var x = 4; x < 60; x++) image.GetRowSpan(6)[x] = 0;
    for (var y = 4; y < 44; y++) image.GetRowSpan(y)[4] = 0;

    return image;
}

static VisionImage Crop(VisionImage source, Int32 left, Int32 top, Int32 width, Int32 height)
{
    var pixels = new Byte[width * height];
    for (var y = 0; y < height; y++)
    {
        var row = source.GetRowSpan(top + y);
        for (var x = 0; x < width; x++) pixels[y * width + x] = row[left + x];
    }

    return new VisionImage(pixels, 0, width, height, width, VisionPixelFormat.Gray8);
}

static IList<CalibrationView> BuildCalibrationViews()
{
    var grid = new List<VisionPoint>();
    for (var y = 0; y < 4; y++)
    {
        for (var x = 0; x < 6; x++) grid.Add(new VisionPoint(x * 30, y * 30));
    }

    var views = new List<CalibrationView>();
    foreach (var angle in new[] { 0.0, 0.15, -0.12 })
    {
        var cos = Math.Cos(angle);
        var sin = Math.Sin(angle);
        var points = new List<VisionPoint>();
        foreach (var point in grid)
        {
            // 平面绕 X 轴倾斜后做透视投影，焦距 80、主点 (32, 24)
            var y = point.Y * cos;
            var z = 160 + point.Y * sin;
            points.Add(new VisionPoint(80 * point.X / z + 32, 80 * y / z + 24));
        }

        views.Add(new CalibrationView { ObjectPoints = grid, ImagePoints = points });
    }

    return views;
}
