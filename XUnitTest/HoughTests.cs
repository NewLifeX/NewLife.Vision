using NewLife.Vision;
using NewLife.Vision.Measure;
using Xunit;

namespace XUnitTest;

/// <summary>霍夫直线与圆检测测试：合成图形上验证几何量</summary>
public class HoughTests
{
    private static VisionImage Blank(Int32 width, Int32 height)
    {
        var image = VisionImage.Create(width, height, VisionPixelFormat.Gray8);
        for (var y = 0; y < height; y++) image.GetRowSpan(y).Fill(255);
        return image;
    }

    private static void Dot(VisionImage image, Int32 x, Int32 y)
    {
        if (x < 0 || x >= image.Width || y < 0 || y >= image.Height) return;
        image.GetRowSpan(y)[x] = 0;
    }

    private static void Line(VisionImage image, Int32 x1, Int32 y1, Int32 x2, Int32 y2)
    {
        var dx = Math.Abs(x2 - x1);
        var dy = Math.Abs(y2 - y1);
        var sx = x1 < x2 ? 1 : -1;
        var sy = y1 < y2 ? 1 : -1;
        var error = dx - dy;
        while (true)
        {
            Dot(image, x1, y1);
            if (x1 == x2 && y1 == y2) break;

            var e2 = error * 2;
            if (e2 > -dy) { error -= dy; x1 += sx; }
            if (e2 < dx) { error += dx; y1 += sy; }
        }
    }

    private static void Ring(VisionImage image, Double cx, Double cy, Double radius)
    {
        var steps = Math.Max(64, (Int32)(2 * Math.PI * radius * 2));
        for (var i = 0; i < steps; i++)
        {
            var angle = 2 * Math.PI * i / steps;
            var x = (Int32)Math.Round(cx + radius * Math.Cos(angle));
            var y = (Int32)Math.Round(cy + radius * Math.Sin(angle));
            Dot(image, x, y);
            Dot(image, x + 1, y);
        }
    }

    [Fact(DisplayName = "霍夫直线检出横竖两条线段及其长度角度")]
    public void DetectsLines()
    {
        var image = Blank(200, 200);
        Line(image, 20, 50, 180, 50);
        Line(image, 120, 30, 120, 150);

        var segments = new HoughLineDetector().Detect(image, new LineDetectionOptions { MinLength = 40, Votes = 40 });

        Assert.True(segments.Count >= 2, $"至少应检出两条线段，实际 {segments.Count}");
        var horizontal = segments.FirstOrDefault(e => e.Angle < 5 || e.Angle > 175);
        var vertical = segments.FirstOrDefault(e => e.Angle > 85 && e.Angle < 95);

        Assert.NotNull(horizontal);
        Assert.NotNull(vertical);
        Assert.InRange(horizontal.Length, 150, 170);
        Assert.InRange(vertical.Length, 110, 130);
        Assert.InRange(horizontal.Y1, 48, 52);
        Assert.InRange(vertical.X1, 118, 122);
    }

    [Fact(DisplayName = "空白图检不出直线")]
    public void DetectsNoLineOnBlank()
    {
        var segments = new HoughLineDetector().Detect(Blank(120, 120));

        Assert.Empty(segments);
    }

    [Fact(DisplayName = "直线检测拒绝空图像")]
    public void LineRejectsNull()
    {
        Assert.Throws<ArgumentNullException>(() => new HoughLineDetector().Detect(null));
    }

    [Fact(DisplayName = "霍夫圆检出圆心与半径")]
    public void DetectsCircle()
    {
        var image = Blank(200, 200);
        Ring(image, 100, 100, 40);

        var circles = new HoughCircleDetector().Detect(image, new CircleDetectionOptions { MinRadius = 20, MaxRadius = 60, Votes = 40 });

        var hit = Assert.Single(circles);
        Assert.InRange(hit.CenterX, 98, 102);
        Assert.InRange(hit.CenterY, 98, 102);
        Assert.InRange(hit.Radius, 38, 42);
        Assert.True(hit.Support > 0.8, $"圆周命中率应较高，实际 {hit.Support:F2}");
    }

    [Fact(DisplayName = "同图两个圆都能检出")]
    public void DetectsTwoCircles()
    {
        var image = Blank(240, 160);
        Ring(image, 70, 80, 35);
        Ring(image, 175, 80, 30);

        var circles = new HoughCircleDetector().Detect(image, new CircleDetectionOptions { MinRadius = 20, MaxRadius = 50, Votes = 40 });

        Assert.Equal(2, circles.Count);
        Assert.Contains(circles, e => Math.Abs(e.CenterX - 70) <= 3 && Math.Abs(e.Radius - 35) <= 3);
        Assert.Contains(circles, e => Math.Abs(e.CenterX - 175) <= 3 && Math.Abs(e.Radius - 30) <= 3);
    }

    [Fact(DisplayName = "空白图检不出圆")]
    public void DetectsNoCircleOnBlank()
    {
        var circles = new HoughCircleDetector().Detect(Blank(120, 120), new CircleDetectionOptions { MinRadius = 5, MaxRadius = 30, Votes = 10 });

        Assert.Empty(circles);
    }
}
