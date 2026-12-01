using NewLife.Imaging.Drawing;
using NewLife.Vision;
using NewLife.Vision.Detection;
using NewLife.Vision.Face;
using NewLife.Vision.Ocr;
using Xunit;

namespace XUnitTest;

/// <summary>模型会话接入测试：用假会话提供张量，验证预处理、解码、坐标反算与文档逐页管线</summary>
public class ModelSessionTests
{
    private sealed class FakeSession : IModelSession
    {
        private readonly Single[] _output;
        private readonly Int32 _classCount;

        public FakeSession(Int32 width, Int32 height, Single[] output, Int32 classCount = 1)
        {
            InputWidth = width;
            InputHeight = height;
            _output = output;
            _classCount = classCount;
        }

        public Int32 InputWidth { get; }
        public Int32 InputHeight { get; }
        public Int32 ClassCount => _classCount;
        public Single[] LastInput { get; private set; }

        public IList<Single[]> Run(Single[] input)
        {
            LastInput = input;
            Assert.Equal(3 * InputWidth * InputHeight, input.Length);
            return [_output];
        }
    }

    private static VisionImage Blank(Int32 width, Int32 height)
    {
        var image = VisionImage.Create(width, height, VisionPixelFormat.Rgb24);
        for (var y = 0; y < height; y++) image.GetRowSpan(y).Fill(200);
        return image;
    }

    [Fact(DisplayName = "YOLO 检测器把张量解码成原图坐标")]
    public void DetectsThroughSession()
    {
        // 输入 64x64，图像 128x64：等比缩放后 scale=0.5，上下无填充、左右无填充
        const Int32 size = 64;
        const Int32 anchors = 1;
        // 转置布局 [4+1 通道, 锚点]：中心 (32,32)、宽高 (20,10)、类别 0 分数 0.8
        var output = new Single[5 * anchors];
        output[0] = 32;
        output[1] = 32;
        output[2] = 20;
        output[3] = 10;
        output[4] = 0.8f;

        var session = new FakeSession(size, size, output);
        var detector = new YoloObjectDetector(session) { DecodeOptions = new YoloOptions { ClassCount = 1, Transposed = true, MinScore = 0.2 } };

        var results = detector.Detect(Blank(128, 64));

        var hit = Assert.Single(results);
        Assert.Equal(0.8, hit.Score, 3);
        // scale=0.5、上下各填充 16：中心 (64,32)、宽高 (40,20) → 左上 (44,22)
        Assert.Equal(44, hit.X);
        Assert.Equal(22, hit.Y);
        Assert.Equal(40, hit.Width);
        Assert.Equal(20, hit.Height);
        Assert.NotNull(session.LastInput);
    }

    [Fact(DisplayName = "人脸检测器解码框与五个关键点")]
    public void DetectsFacesThroughSession()
    {
        const Int32 size = 32;
        var output = new Single[15];
        output[0] = 8;
        output[1] = 4;
        output[2] = 24;
        output[3] = 20;
        output[4] = 0.9f;
        for (var i = 0; i < 5; i++)
        {
            output[5 + i * 2] = 10 + i;
            output[6 + i * 2] = 12 + i;
        }

        var session = new FakeSession(size, size, output);
        var detector = new ModelFaceDetector(session);

        var faces = detector.Detect(Blank(64, 64));

        var face = Assert.Single(faces);
        Assert.Equal(0.9, face.Score, 3);
        Assert.Equal(16, face.X);
        Assert.Equal(8, face.Y);
        Assert.Equal(32, face.Width);
        Assert.Equal(32, face.Height);
        Assert.Equal(5, face.Landmarks.Count);
        Assert.Equal(20, face.Landmarks[0].X, 1);
        Assert.Equal(24, face.Landmarks[0].Y, 1);
    }

    [Fact(DisplayName = "分数低于阈值的人脸被丢弃")]
    public void FiltersLowScoreFaces()
    {
        const Int32 size = 32;
        var output = new Single[15];
        output[0] = 8;
        output[1] = 4;
        output[2] = 24;
        output[3] = 20;
        output[4] = 0.2f;

        var faces = new ModelFaceDetector(new FakeSession(size, size, output)) { MinScore = 0.5 }.Detect(Blank(32, 32));

        Assert.Empty(faces);
    }

    [Fact(DisplayName = "会话没有输出时给出明确异常")]
    public void RejectsEmptyOutput()
    {
        var empty = new EmptySession();
        Assert.Throws<InvalidOperationException>(() => new YoloObjectDetector(empty).Detect(Blank(32, 32)));
        Assert.Throws<InvalidOperationException>(() => new ModelFaceDetector(empty).Detect(Blank(32, 32)));
        Assert.Throws<ArgumentNullException>(() => new YoloObjectDetector(null));
        Assert.Throws<ArgumentNullException>(() => new ModelFaceDetector(null));
    }

    private sealed class EmptySession : IModelSession
    {
        public Int32 InputWidth => 32;
        public Int32 InputHeight => 32;
        public IList<Single[]> Run(Single[] input) => [];
    }

    [Fact(DisplayName = "ONNX 元数据解析出输入尺寸与图名")]
    public void ParsesOnnxMetadata()
    {
        var data = BuildModel("yolo", "images", [1, 3, 64, 48]);

        var info = OnnxModelInfo.Parse(data);

        Assert.Equal("yolo", info.GraphName);
        Assert.Equal("images", info.InputName);
        Assert.Equal([1, 3, 64, 48], info.InputShape);
        Assert.Equal(64, info.InputHeight);
        Assert.Equal(48, info.InputWidth);
        Assert.False(info.IsDynamic);
    }

    [Fact(DisplayName = "动态输入尺寸被标记为动态")]
    public void DetectsDynamicShape()
    {
        var info = OnnxModelInfo.Parse(BuildModel("yolo", "images", [1, 3, 0, 0]));

        Assert.True(info.IsDynamic);
        Assert.Equal(0, info.InputWidth);
    }

    [Fact(DisplayName = "模型缺失或损坏时降级为不可用而不抛异常")]
    public void DegradesWhenModelMissing()
    {
        var missing = OnnxYoloDetector.Create(Path.Combine(Path.GetTempPath(), $"no-such-{Guid.NewGuid():N}.onnx"), _ => null);
        Assert.False(missing.IsAvailable);
        Assert.False(String.IsNullOrEmpty(missing.LoadError));
        Assert.Empty(missing.Detect(Blank(32, 32)));

        var path = Path.Combine(Path.GetTempPath(), $"bad-{Guid.NewGuid():N}.onnx");
        File.WriteAllBytes(path, [1, 2, 3, 4]);
        try
        {
            var broken = OnnxYoloDetector.Create(path, _ => null);
            Assert.False(broken.IsAvailable);
            Assert.Empty(broken.Detect(Blank(32, 32)));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact(DisplayName = "模型可用时走会话工厂完成一次检测")]
    public void DetectsWithModelFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"model-{Guid.NewGuid():N}.onnx");
        File.WriteAllBytes(path, BuildModel("yolo", "images", [1, 3, 64, 64]));
        try
        {
            var output = new Single[5];
            output[0] = 32;
            output[1] = 32;
            output[2] = 20;
            output[3] = 10;
            output[4] = 0.7f;

            var detector = OnnxYoloDetector.Create(path, info => new FakeSession(info.InputWidth, info.InputHeight, output), new YoloOptions { ClassCount = 1 });
            Assert.True(detector.IsAvailable, detector.LoadError);

            var results = detector.Detect(Blank(64, 64));

            var hit = Assert.Single(results);
            Assert.Equal(0.7, hit.Score, 3);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>手写一个只含图名与输入 shape 的 ONNX ModelProto</summary>
    private static Byte[] BuildModel(String graphName, String inputName, Int32[] shape)
    {
        var graph = new List<Byte>();
        void Tag(Int32 field, Int32 wire) => graph.Add((Byte)((field << 3) | wire));
        void Varint(Int32 value)
        {
            var v = (UInt64)value;
            while (v >= 0x80)
            {
                graph.Add((Byte)(v | 0x80));
                v >>= 7;
            }
            graph.Add((Byte)v);
        }
        void Bytes(Int32 field, IEnumerable<Byte> payload)
        {
            Tag(field, 2);
            var list = payload.ToArray();
            Varint(list.Length);
            graph.AddRange(list);
        }

        // GraphProto.name = 2
        Bytes(2, System.Text.Encoding.UTF8.GetBytes(graphName));

        // GraphProto.input = 11 → ValueInfoProto
        var input = new List<Byte>();
        void InputTag(Int32 field, Int32 wire) => input.Add((Byte)((field << 3) | wire));
        void InputVarint(Int32 value)
        {
            var v = (UInt64)value;
            while (v >= 0x80)
            {
                input.Add((Byte)(v | 0x80));
                v >>= 7;
            }
            input.Add((Byte)v);
        }
        void InputBytes(Int32 field, IEnumerable<Byte> payload)
        {
            InputTag(field, 2);
            var list = payload.ToArray();
            InputVarint(list.Length);
            input.AddRange(list);
        }

        // ValueInfoProto.name = 1
        InputBytes(1, System.Text.Encoding.UTF8.GetBytes(inputName));

        // ValueInfoProto.type = 2 → TypeProto.tensor_type = 1 → Tensor.shape = 2 → 各 Dimension
        var shapeBytes = new List<Byte>();
        for (var i = 0; i < shape.Length; i++)
        {
            var dimension = new List<Byte> { 0x08 }; // Dimension.dim_value = 1，varint
            var v = (UInt64)shape[i];
            while (v >= 0x80)
            {
                dimension.Add((Byte)(v | 0x80));
                v >>= 7;
            }
            dimension.Add((Byte)v);

            shapeBytes.Add(0x0A); // TensorShapeProto.dim = 1
            shapeBytes.Add((Byte)dimension.Count);
            shapeBytes.AddRange(dimension);
        }

        var tensor = new List<Byte> { 0x12, (Byte)shapeBytes.Count }; // Tensor.shape = 2
        tensor.AddRange(shapeBytes);

        var type = new List<Byte> { 0x0A, (Byte)tensor.Count }; // TypeProto.tensor_type = 1
        type.AddRange(tensor);

        InputBytes(2, type);

        Bytes(11, input);

        // ModelProto.graph = 7
        var model = new List<Byte> { 0x3A, (Byte)graph.Count };
        model.AddRange(graph);
        return model.ToArray();
    }

    [Fact(DisplayName = "文档管线逐页识别并汇总文本")]
    public async Task RecognizesDocumentPages()
    {
        var recognizer = new TemplateOcrRecognizer();
        var source = new FakeDocument(new[] { "A2-2026", "AB12", "CD34" });
        var pipeline = new DocumentOcrPipeline(recognizer);

        var pages = await pipeline.RecognizeAsync(source);

        Assert.Equal(3, pages.Count);
        Assert.Equal("A2-2026", pages[0].Text);
        Assert.Equal("AB12", pages[1].Text);
        Assert.Equal(0, pages[0].Page);

        var text = DocumentOcrPipeline.MergeText(pages);
        Assert.Contains("A2-2026", text);
        Assert.Contains("CD34", text);
        Assert.Contains("\n\n", text);
    }

    [Fact(DisplayName = "文档渲染失败页保留空文本不中断整篇")]
    public async Task SkipsBrokenPages()
    {
        var source = new FakeDocument(new[] { "A2-2026", null, "CD34" });

        var pages = await new DocumentOcrPipeline(new TemplateOcrRecognizer()).RecognizeAsync(source);

        Assert.Equal(3, pages.Count);
        Assert.Equal("", pages[1].Text);
        Assert.Equal("CD34", pages[2].Text);
        Assert.Equal("A2-2026\n\nCD34", DocumentOcrPipeline.MergeText(pages));
    }

    private sealed class FakeDocument : IDocumentPageSource
    {
        private readonly String[] _texts;

        public FakeDocument(String[] texts) => _texts = texts;

        public Int32 PageCount => _texts.Length;

        public VisionImage RenderPage(Int32 index) => _texts[index] == null ? null : RenderText(_texts[index]);
    }

    private static VisionImage RenderText(String text, Int32 scale = 4, Int32 spacing = 4)
    {
        var charWidth = BitmapFont.CharWidth * scale;
        var charHeight = BitmapFont.CharHeight * scale;
        var image = VisionImage.Create(text.Length * (charWidth + spacing) + spacing * 2, charHeight + spacing * 2, VisionPixelFormat.Gray8);
        for (var y = 0; y < image.Height; y++) image.GetRowSpan(y).Fill(255);

        var glyphs = BitmapFont.GlyphSource;
        for (var i = 0; i < text.Length; i++)
        {
            if (!glyphs.TryGetGlyph(text[i], out var glyph)) continue;

            var originX = spacing + i * (charWidth + spacing);
            for (var gy = 0; gy < glyph.Height; gy++)
            {
                for (var gx = 0; gx < glyph.Width; gx++)
                {
                    if (glyph.GetCoverage(gx, gy) < 128) continue;
                    for (var sy = 0; sy < scale; sy++)
                    {
                        var row = image.GetRowSpan(spacing + gy * scale + sy);
                        for (var sx = 0; sx < scale; sx++) row[originX + gx * scale + sx] = 0;
                    }
                }
            }
        }

        return image;
    }
}
