using NewLife.Vision;
using NewLife.Vision.Measure;
using Xunit;

namespace XUnitTest;

/// <summary>连通域与形状测量测试：矩形、圆、斜置方块的面积、包围盒、长宽比与圆度</summary>
public class MeasureTests
{
    private static VisionImage CreateCanvas(Int32 width, Int32 height, Byte background = 255)
    {
        var image = VisionImage.Create(width, height, VisionPixelFormat.Gray8);
        for (var y = 0; y < height; y++) image.GetRowSpan(y).Fill(background);
        return image;
    }

    private static void FillRect(VisionImage image, Int32 left, Int32 top, Int32 width, Int32 height, Byte value = 0)
    {
        for (var y = top; y < top + height; y++)
        {
            var row = image.GetRowSpan(y);
            for (var x = left; x < left + width; x++) row[x] = value;
        }
    }

    private static void FillCircle(VisionImage image, Double centerX, Double centerY, Double radius, Byte value = 0)
    {
        for (var y = 0; y < image.Height; y++)
        {
            var row = image.GetRowSpan(y);
            for (var x = 0; x < image.Width; x++)
            {
                var dx = x - centerX;
                var dy = y - centerY;
                if (dx * dx + dy * dy <= radius * radius) row[x] = value;
            }
        }
    }

    [Fact(DisplayName = "统计两个矩形的面积、包围盒与质心")]
    public void FindsComponents()
    {
        var image = CreateCanvas(60, 40);
        FillRect(image, 5, 5, 20, 10);
        FillRect(image, 35, 20, 10, 10);

        var components = new ConnectedComponentsAnalyzer().Analyze(image);

        Assert.Equal(2, components.Count);
        Assert.Equal(200, components[0].Area);
        Assert.Equal(5, components[0].X);
        Assert.Equal(5, components[0].Y);
        Assert.Equal(20, components[0].Width);
        Assert.Equal(10, components[0].Height);
        Assert.Equal(14.5, components[0].CenterX, 3);
        Assert.Equal(9.5, components[0].CenterY, 3);
        Assert.Equal(100, components[1].Area);
    }

    [Fact(DisplayName = "只统计四连通，对角相接算两个域")]
    public void UsesFourConnectivity()
    {
        var image = CreateCanvas(10, 10);
        image.GetRowSpan(3)[3] = 0;
        image.GetRowSpan(4)[4] = 0;

        var components = new ConnectedComponentsAnalyzer().Analyze(image);

        Assert.Equal(2, components.Count);
    }

    [Fact(DisplayName = "最小面积过滤与数量截断生效")]
    public void FiltersByAreaAndCount()
    {
        var image = CreateCanvas(60, 20);
        FillRect(image, 2, 2, 5, 5);
        FillRect(image, 20, 2, 10, 10);
        FillRect(image, 40, 2, 15, 15);

        var analyzer = new ConnectedComponentsAnalyzer { MinArea = 50 };
        var filtered = analyzer.Analyze(image);
        Assert.Equal(2, filtered.Count);

        analyzer = new ConnectedComponentsAnalyzer { MaxCount = 1 };
        var limited = analyzer.Analyze(image);
        Assert.Single(limited);
        Assert.Equal(225, limited[0].Area);
    }

    [Fact(DisplayName = "实心矩形的最小外接矩形与包围盒一致且长宽比正确")]
    public void MeasuresRectangle()
    {
        var image = CreateCanvas(80, 40);
        FillRect(image, 10, 10, 40, 10);

        var component = new ConnectedComponentsAnalyzer().Analyze(image)[0];
        var shape = component.Shape;

        Assert.NotNull(shape);
        Assert.Equal(40, shape.RectWidth, 1);
        Assert.Equal(10, shape.RectHeight, 1);
        Assert.InRange(shape.AspectRatio, 3.9, 4.1);
        Assert.True(shape.FillRatio > 0.98, $"填充率 {shape.FillRatio:F2}");
        Assert.InRange(shape.RectAngle, -1, 1);
        Assert.Equal(shape.Area, 400);
    }

    [Fact(DisplayName = "实心圆的圆度接近 1，长条矩形圆度明显更低")]
    public void MeasuresCircularity()
    {
        var circleImage = CreateCanvas(60, 60);
        FillCircle(circleImage, 30, 30, 15);
        var circle = new ConnectedComponentsAnalyzer().Analyze(circleImage)[0].Shape;

        var barImage = CreateCanvas(80, 30);
        FillRect(barImage, 5, 10, 70, 8);
        var bar = new ConnectedComponentsAnalyzer().Analyze(barImage)[0].Shape;

        Assert.InRange(circle.Circularity, 0.85, 1.1);
        Assert.True(bar.Circularity < 0.5, $"长条圆度 {bar.Circularity:F2}");
        Assert.InRange(circle.CircleRadius, 15, 18);
    }

    [Fact(DisplayName = "斜置方块的最小外接矩形与包围盒不同")]
    public void MeasuresRotatedSquare()
    {
        var image = CreateCanvas(80, 80);
        for (var y = 0; y < 80; y++)
        {
            var row = image.GetRowSpan(y);
            for (var x = 0; x < 80; x++)
            {
                if (Math.Abs(x - 40) + Math.Abs(y - 40) <= 20) row[x] = 0;
            }
        }

        var shape = new ConnectedComponentsAnalyzer().Analyze(image)[0].Shape;

        // 菱形：包围盒 41x41，最小外接矩形边长约 28.3，旋转约 45°
        Assert.InRange(shape.Width, 40, 42);
        Assert.InRange(shape.RectWidth, 28, 30);
        Assert.InRange(shape.RectHeight, 28, 30);
        Assert.InRange(Math.Abs(shape.RectAngle), 44, 46);
    }

    [Fact(DisplayName = "多边形逼近把矩形压成四个顶点")]
    public void ApproximatesPolygon()
    {
        var image = CreateCanvas(80, 40);
        FillRect(image, 10, 10, 40, 10);

        var shape = new ConnectedComponentsAnalyzer { PolygonTolerance = 2 }.Analyze(image)[0].Shape;

        Assert.NotNull(shape.Polygon);
        Assert.Equal(4, shape.Polygon.Count);
        Assert.Contains(shape.Polygon, p => Math.Abs(p.X - 10) < 2 && Math.Abs(p.Y - 10) < 2);
        Assert.Contains(shape.Polygon, p => Math.Abs(p.X - 49) < 2 && Math.Abs(p.Y - 19) < 2);
    }

    [Fact(DisplayName = "形状条件按长宽比与面积筛出目标")]
    public void FiltersByCriteria()
    {
        var image = CreateCanvas(100, 40);
        FillRect(image, 5, 5, 40, 10);
        FillRect(image, 60, 5, 10, 10);

        var components = new ConnectedComponentsAnalyzer().Analyze(image);
        var criteria = new ShapeCriteria { MinAspectRatio = 2, MinArea = 100 };
        var matched = criteria.Filter(components);

        Assert.Single(matched);
        Assert.Equal(400, matched[0].Shape.Area);
        Assert.False(criteria.Match(components[1].Shape));
    }

    [Fact(DisplayName = "暗前景与亮前景可切换")]
    public void SupportsBrightForeground()
    {
        var image = CreateCanvas(40, 20, 0);
        FillRect(image, 10, 5, 10, 10, 255);

        // 暗前景：黑底成为一整块
        var dark = new ConnectedComponentsAnalyzer().Analyze(image);
        Assert.Single(dark);
        Assert.Equal(700, dark[0].Area);

        // 亮前景：只取白色方块
        var bright = new ConnectedComponentsAnalyzer { DarkForeground = false, Threshold = 200 }.Analyze(image);
        Assert.Single(bright);
        Assert.Equal(100, bright[0].Area);
        Assert.Equal(10, bright[0].X);
        Assert.Equal(5, bright[0].Y);
    }

    [Fact(DisplayName = "空图像与空参数抛出异常")]
    public void RejectsInvalidInput()
    {
        Assert.Throws<ArgumentNullException>(() => new ConnectedComponentsAnalyzer().Analyze(null));
        Assert.Throws<ArgumentNullException>(() => new ShapeCriteria().Match(null));
        Assert.Throws<ArgumentNullException>(() => new ShapeCriteria().Filter(null));
    }
}
