using NewLife.Vision;
using NewLife.Vision.Detection;
using NewLife.Vision.Face;
using Xunit;

namespace XUnitTest;

/// <summary>检测与人脸管线测试：用假引擎验证过滤、非极大值抑制、去重与截断</summary>
public class DetectionPipelineTests
{
    private sealed class FakeDetector : IObjectDetector
    {
        private readonly List<DetectionResult> _items;

        public FakeDetector(params DetectionResult[] items) => _items = [.. items];

        public IList<DetectionResult> Detect(VisionImage image, DetectionOptions options = null) => _items;
    }

    private sealed class FakeFaceDetector : IFaceDetector
    {
        private readonly List<FaceResult> _items;

        public FakeFaceDetector(params FaceResult[] items) => _items = [.. items];

        public IList<FaceResult> Detect(VisionImage image, FaceOptions options = null) => _items;
    }

    private static VisionImage Blank() => VisionImage.Create(64, 64, VisionPixelFormat.Gray8);

    private static DetectionResult Box(Int32 x, Int32 y, Int32 width, Int32 height, Double score, Int32 classId = 0) => new()
    {
        X = x,
        Y = y,
        Width = width,
        Height = height,
        Score = score,
        ClassId = classId,
        Label = $"c{classId}",
    };

    [Fact(DisplayName = "重叠目标被非极大值抑制，保留分数最高者")]
    public void SuppressesOverlappingBoxes()
    {
        var detector = new FakeDetector(
            Box(10, 10, 20, 20, 0.6),
            Box(12, 12, 20, 20, 0.9),
            Box(50, 50, 15, 15, 0.8));

        var results = new DetectionPipeline(detector).Detect(Blank());

        Assert.Equal(2, results.Count);
        Assert.Equal(0.9, results[0].Score, 3);
        Assert.Equal(12, results[0].X);
        Assert.Equal(50, results[1].X);
    }

    [Fact(DisplayName = "不同类别的重叠目标互不抑制")]
    public void KeepsDifferentClasses()
    {
        var detector = new FakeDetector(
            Box(10, 10, 20, 20, 0.9, 0),
            Box(10, 10, 20, 20, 0.8, 1));

        var results = new DetectionPipeline(detector).Detect(Blank());

        Assert.Equal(2, results.Count);
    }

    [Fact(DisplayName = "按分数与类别过滤并按数量截断")]
    public void FiltersAndTruncates()
    {
        var detector = new FakeDetector(
            Box(0, 0, 10, 10, 0.3, 0),
            Box(20, 0, 10, 10, 0.8, 0),
            Box(40, 0, 10, 10, 0.7, 1),
            Box(50, 30, 10, 10, 0.95, 0));

        var pipeline = new DetectionPipeline(detector);
        var results = pipeline.Detect(Blank(), new DetectionOptions { MinScore = 0.5, MaxResults = 2 });
        Assert.Equal(2, results.Count);
        Assert.Equal(0.95, results[0].Score, 3);

        var onlyFirst = pipeline.Detect(Blank(), new DetectionOptions { ClassIds = [0] });
        Assert.Equal(3, onlyFirst.Count);
        Assert.All(onlyFirst, item => Assert.Equal(0, item.ClassId));
    }

    [Fact(DisplayName = "关闭抑制时保留全部候选")]
    public void KeepsAllWhenSuppressionDisabled()
    {
        var detector = new FakeDetector(
            Box(10, 10, 20, 20, 0.6),
            Box(12, 12, 20, 20, 0.9));

        var results = new DetectionPipeline(detector).Detect(Blank(), new DetectionOptions { NmsThreshold = 0 });

        Assert.Equal(2, results.Count);
    }

    [Fact(DisplayName = "交并比计算正确")]
    public void ComputesIntersectionOverUnion()
    {
        var a = Box(0, 0, 10, 10, 1);
        var b = Box(5, 0, 10, 10, 1);
        var c = Box(20, 20, 5, 5, 1);

        Assert.Equal(1.0 / 3, DetectionPipeline.IntersectionOverUnion(a, b), 3);
        Assert.Equal(0, DetectionPipeline.IntersectionOverUnion(a, c), 3);
        Assert.Equal(1, DetectionPipeline.IntersectionOverUnion(a, a), 3);
    }

    [Fact(DisplayName = "人脸管线按分数、活体与重叠去重过滤")]
    public void FiltersFaces()
    {
        var detector = new FakeFaceDetector(
            new FaceResult { X = 5, Y = 5, Width = 20, Height = 20, Score = 0.4, IsLive = true },
            new FaceResult { X = 10, Y = 10, Width = 20, Height = 20, Score = 0.9, IsLive = false },
            new FaceResult { X = 12, Y = 12, Width = 20, Height = 20, Score = 0.85, IsLive = true },
            new FaceResult { X = 40, Y = 30, Width = 20, Height = 20, Score = 0.7, IsLive = true });

        var pipeline = new FacePipeline(detector);
        // 0.4 被分数过滤；0.9 与 0.85 位置重叠，去重后只留分数更高的 0.9
        var all = pipeline.Detect(Blank(), new FaceOptions { MinScore = 0.5 });
        Assert.Equal(2, all.Count);
        Assert.Equal(0.9, all[0].Score, 3);
        Assert.Equal(0.7, all[1].Score, 3);

        var live = pipeline.Detect(Blank(), new FaceOptions { MinScore = 0.5, RequireLiveness = true });
        Assert.Equal(2, live.Count);
        Assert.All(live, item => Assert.True(item.IsLive));
        Assert.Equal(0.85, live[0].Score, 3);
    }

    [Fact(DisplayName = "YOLOv8 转置输出被解码为原图坐标")]
    public void DecodesYoloV8Output()
    {
        // 2 个锚点、3 类、转置布局 [通道, 锚点]；letterbox 缩放 0.5、左 10 上 5
        const Int32 anchors = 2;
        var options = new YoloOptions
        {
            ClassCount = 3,
            Transposed = true,
            MinScore = 0.2,
            LetterboxScale = 0.5,
            PadX = 10,
            PadY = 5,
            Labels = ["cat", "dog", "car"],
        };
        var output = new Single[YoloPostprocessor.ExpectedLength(anchors, options)];
        void Set(Int32 channel, Int32 anchor, Single value) => output[channel * anchors + anchor] = value;

        // 锚点 0：中心 (110, 55)、宽高 (40, 20)，类别 1 分数 0.9
        Set(0, 0, 110);
        Set(1, 0, 55);
        Set(2, 0, 40);
        Set(3, 0, 20);
        Set(5, 0, 0.9f);

        // 锚点 1：分数太低应被丢弃
        Set(0, 1, 30);
        Set(1, 1, 30);
        Set(2, 1, 10);
        Set(3, 1, 10);
        Set(4, 1, 0.1f);

        var results = YoloPostprocessor.Decode(output, anchors, options);

        var hit = Assert.Single(results);
        Assert.Equal(1, hit.ClassId);
        Assert.Equal("dog", hit.Label);
        Assert.Equal(0.9, hit.Score, 3);
        // 中心换算回原图：(110-10)/0.5=200、(55-5)/0.5=100；宽高 40/20 换算后 80/40，左上角 (160, 80)
        Assert.Equal(160, hit.X);
        Assert.Equal(80, hit.Y);
        Assert.Equal(80, hit.Width);
        Assert.Equal(40, hit.Height);
    }

    [Fact(DisplayName = "YOLOv5 输出带目标置信度并按乘积过滤")]
    public void DecodesYoloV5Output()
    {
        const Int32 anchors = 1;
        var options = new YoloOptions { ClassCount = 2, HasObjectness = true, Transposed = false, MinScore = 0.5 };
        var output = new Single[YoloPostprocessor.ExpectedLength(anchors, options)];

        // [cx, cy, w, h, obj, c0, c1]
        output[0] = 100;
        output[1] = 50;
        output[2] = 20;
        output[3] = 10;
        output[4] = 0.8f;
        output[5] = 0.4f;
        output[6] = 0.9f;

        var results = YoloPostprocessor.Decode(output, anchors, options);

        var hit = Assert.Single(results);
        Assert.Equal(1, hit.ClassId);
        Assert.Equal(0.72, hit.Score, 3);
        Assert.Equal(90, hit.X);
        Assert.Equal(45, hit.Y);
    }

    [Fact(DisplayName = "张量长度不足时给出参数错误")]
    public void RejectsShortOutput()
    {
        var options = new YoloOptions { ClassCount = 4 };

        Assert.Throws<ArgumentException>(() => YoloPostprocessor.Decode(new Single[10], 2, options));
        Assert.Throws<ArgumentNullException>(() => YoloPostprocessor.Decode(null, 2, options));
        Assert.Throws<ArgumentNullException>(() => YoloPostprocessor.Decode(new Single[40], 2, null));
    }

    [Fact(DisplayName = "检测器返回空集合时抛出明确异常")]
    public void RejectsNullResults()
    {
        var pipeline = new DetectionPipeline(new FakeDetector());
        var image = Blank();

        Assert.Throws<ArgumentNullException>(() => pipeline.Detect(null));
        Assert.Throws<ArgumentNullException>(() => new DetectionPipeline(null));
        Assert.Throws<ArgumentNullException>(() => new FacePipeline(null));
        Assert.Throws<ArgumentNullException>(() => DetectionPipeline.IntersectionOverUnion(null, Box(0, 0, 1, 1, 1)));
        Assert.NotNull(image);
    }
}
