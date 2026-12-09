using NewLife.Imaging;
using NewLife.Imaging.Codecs;
using NewLife.Imaging.Drawing;
using NewLife.Imaging.Processing;
using NewLife.Vision;
using NewLife.Vision.Barcode;
using NewLife.Vision.Calib;
using NewLife.Vision.Detection;
using NewLife.Vision.Detection.Onnx;
using NewLife.Vision.Face;
using NewLife.Vision.Match;
using NewLife.Vision.Measure;
using NewLife.Vision.Ocr;
using NewLife.Vision.Prep;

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

// Imaging 编解码：PNG 编码后再解码，覆盖 ImageCodecs 与像素格式映射
var png = ImageCodecs.Encode(board.ToImageFrame(), "png");
var decoded = ImageCodecs.Decode(png).ToVisionImage();
Console.WriteLine($"Codec: png={png.Length} bytes decoded={decoded.Width}x{decoded.Height} {decoded.Format}");

// 预处理管线：灰度/二值/缩放，并直接覆盖旋转/裁剪/自动色阶/倾斜与透视矫正
var big = VisionImage.Create(64, 48, VisionPixelFormat.Rgb24);
for (var y = 0; y < big.Height; y++) big.GetRowSpan(y).Fill(200);
var preprocessed = new PreprocessPipeline().Add(new GrayscalePreprocessor()).Add(new BinarizePreprocessor()).Add(new ResizePreprocessor { MaxSide = 32 }).Process(big);
Console.WriteLine($"Prep: gray+binarize+resize={preprocessed.Image.Width}x{preprocessed.Image.Height}");
var gray = ImageProcessor.ToGrayscale(big.ToImageFrame());
_ = ImageProcessor.Binarize(gray, ImageProcessor.OtsuThreshold(gray));
_ = ImageProcessor.AutoLevel(gray, 0);
_ = ImageProcessor.Crop(gray, 0, 0, 8, 8);
_ = ImageProcessor.Rotate(gray, 15, ImageColor.White);
var deskewed = new DeskewPreprocessor().Process(big, new PreprocessContext());
var warped = new PerspectivePreprocessor
{
    Corners = [new VisionPoint(0, 0), new VisionPoint(63, 0), new VisionPoint(63, 47), new VisionPoint(0, 47)],
}.Process(big, new PreprocessContext());
Console.WriteLine($"Prep: deskew={deskewed.Width}x{deskewed.Height} warp={warped.Width}x{warped.Height}");

// 模板匹配与配准复用 Imaging 缩放/旋转：确认这些入口在 AOT 下可执行
_ = new CrossCorrelationMatcher().Match(board, Crop(board, 10, 2, 16, 12), new MatchOptions { Scales = [0.75, 1.0], Angles = [0.0, 10.0] });
_ = new FeatureRegistrar().Match(board, Crop(board, 10, 2, 16, 12), new MatchOptions { Scales = [0.75, 1.0] });

// 内置点阵字体：模板识别默认字形来源，确认字形表可随 AOT 打包
_ = BitmapFont.GlyphSource.TryGetGlyph('A', out var glyphA);
Console.WriteLine($"Glyph: A={glyphA.Width}x{glyphA.Height}");

// 云端识别器：请求体构造与响应解析（JSON 运行时解析，必须在 AOT 下验证）
var payload = ChatVisionRecognizer.CreatePayload("vision-model", "read the text", "data:image/png;base64,AAAA");
var chatText = ChatVisionRecognizer.ParseResponse("""{"choices":[{"message":{"content":"hello"}}]}""");
if (chatText != "hello") throw new InvalidOperationException($"云端响应解析错误：{chatText}");
if (!payload.Contains("vision-model")) throw new InvalidOperationException("请求体缺少模型名");
var dataUrl = ChatVisionRecognizer.CreateDataUrl(image);
Console.WriteLine($"Chat: payload={payload.Length} text={chatText} dataUrl={dataUrl.Length}");

// ONNX 推理：程序构造 Conv+Relu 小模型，覆盖 protobuf 解析与算子执行
var onnx = OnnxSession.Parse(BuildOnnx());
var onnxOutput = onnx.Run([1, 2, 3, 4, 5, 6, 7, 8, 9]);
Console.WriteLine($"Onnx: {onnx.GraphName} input={onnx.InputWidth}x{onnx.InputHeight}x{onnx.InputChannels} output={String.Join(",", onnxOutput[0])}");
if (onnxOutput[0].Length != 4 || onnxOutput[0][0] != 12) throw new InvalidOperationException("ONNX 卷积输出不符合预期");

// 触碰枚举与扩展方法，确保裁剪分析器覆盖公开面
_ = VisionPixelFormat.Gray8.GetBytesPerPixel();
return 0;

static Byte[] BuildOnnx()
{
    // 极简 ONNX：[1,1,3,3] 输入经过 2x2 全 1 卷积（valid）后接 Relu，输出 [1,1,2,2]
    var conv = new List<Byte>();
    AddField(conv, 1, "input");
    AddField(conv, 1, "W");
    AddField(conv, 2, "conv");
    AddField(conv, 4, "Conv");

    var attr = new List<Byte>();
    AddField(attr, 1, "kernel_shape");
    var packed = new List<Byte>();
    // ints 是 repeated varint，按 proto3 默认的 packed 写法连续排列，不带元素 tag
    foreach (var dim in new[] { 2, 2 }) WriteVarint(packed, (UInt64)dim);
    attr.Add(0x42);
    WriteVarint(attr, (UInt64)packed.Count);
    attr.AddRange(packed);
    conv.Add(0x2A);
    WriteVarint(conv, (UInt64)attr.Count);
    conv.AddRange(attr);

    var relu = new List<Byte>();
    AddField(relu, 1, "conv");
    AddField(relu, 2, "out");
    AddField(relu, 4, "Relu");

    var weight = new List<Byte>();
    foreach (var dim in new[] { 1, 1, 2, 2 })
    {
        weight.Add(0x08);
        WriteVarint(weight, (UInt64)dim);
    }
    weight.Add(0x10);
    WriteVarint(weight, 1);
    var raw = new Byte[16];
    for (var i = 0; i < 4; i++) BitConverter.GetBytes(1f).CopyTo(raw, i * 4);
    weight.Add(0x4A);
    WriteVarint(weight, (UInt64)raw.Length);
    weight.AddRange(raw);
    AddField(weight, 8, "W");

    var graph = new List<Byte>();
    graph.Add(0x0A);
    WriteVarint(graph, (UInt64)conv.Count);
    graph.AddRange(conv);
    graph.Add(0x0A);
    WriteVarint(graph, (UInt64)relu.Count);
    graph.AddRange(relu);
    AddField(graph, 2, "smoke");
    graph.Add(0x2A);
    WriteVarint(graph, (UInt64)weight.Count);
    graph.AddRange(weight);
    AddValueInfo(graph, 11, "input", [1, 1, 3, 3]);
    AddValueInfo(graph, 12, "out", [0]);

    var model = new List<Byte>();
    model.Add(0x3A);
    WriteVarint(model, (UInt64)graph.Count);
    model.AddRange(graph);
    return model.ToArray();
}

static void AddField(List<Byte> target, Int32 field, String value)
{
    target.Add((Byte)((field << 3) | 2));
    var bytes = System.Text.Encoding.UTF8.GetBytes(value);
    WriteVarint(target, (UInt64)bytes.Length);
    target.AddRange(bytes);
}

static void AddValueInfo(List<Byte> graph, Int32 field, String name, Int32[] shape)
{
    var info = new List<Byte>();
    AddField(info, 1, name);

    var dims = new List<Byte>();
    for (var i = 0; i < shape.Length; i++)
    {
        // 输出形状按 [0] 写入时视作未知维，省略 dim_value 只保留空维度
        var dimension = new List<Byte>();
        if (i == 0 || shape[i] > 0 || shape.Length == 1)
        {
            dimension.Add(0x08);
            WriteVarint(dimension, (UInt64)shape[i]);
        }
        dims.Add(0x0A);
        WriteVarint(dims, (UInt64)dimension.Count);
        dims.AddRange(dimension);
    }
    var tensor = new List<Byte> { 0x12 };
    WriteVarint(tensor, (UInt64)dims.Count);
    tensor.AddRange(dims);
    var type = new List<Byte> { 0x0A };
    WriteVarint(type, (UInt64)tensor.Count);
    type.AddRange(tensor);
    info.Add(0x12);
    WriteVarint(info, (UInt64)type.Count);
    info.AddRange(type);

    graph.Add((Byte)((field << 3) | 2));
    WriteVarint(graph, (UInt64)info.Count);
    graph.AddRange(info);
}

static void WriteVarint(List<Byte> target, UInt64 value)
{
    while (value >= 0x80)
    {
        target.Add((Byte)(value | 0x80));
        value >>= 7;
    }
    target.Add((Byte)value);
}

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
