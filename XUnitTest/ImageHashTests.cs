using NewLife.Vision;
using NewLife.Vision.Match;
using Xunit;

namespace XUnitTest;

/// <summary>图像指纹测试：同图一致、亮度与缩放稳定、结构区分</summary>
public class ImageHashTests
{
    private static VisionImage Fill(Int32 width, Int32 height, Byte value)
    {
        var image = VisionImage.Create(width, height, VisionPixelFormat.Gray8);
        for (var y = 0; y < height; y++) image.GetRowSpan(y).Fill(value);
        return image;
    }

    private static VisionImage HalfSplit(Int32 width, Int32 height, Boolean inverted)
    {
        var image = Fill(width, height, 255);
        for (var y = 0; y < height; y++)
        {
            var row = image.GetRowSpan(y);
            for (var x = 0; x < width; x++)
            {
                if (x < width / 2) row[x] = inverted ? (Byte)255 : (Byte)0;
            }
        }
        return image;
    }

    private static VisionImage Circle(Int32 width, Int32 height)
    {
        var image = Fill(width, height, 255);
        var cx = width / 2.0;
        var cy = height / 2.0;
        var radius = Math.Min(width, height) / 3.0;
        for (var y = 0; y < height; y++)
        {
            var row = image.GetRowSpan(y);
            for (var x = 0; x < width; x++)
            {
                var dx = x - cx;
                var dy = y - cy;
                if (dx * dx + dy * dy <= radius * radius) row[x] = 0;
            }
        }
        return image;
    }

    [Fact(DisplayName = "同一张图三种指纹都完全一致")]
    public void SameImageMatches()
    {
        var image = Circle(96, 96);

        foreach (var algorithm in Enum.GetValues<ImageHashAlgorithm>())
        {
            var hasher = new ImageHasher { Algorithm = algorithm };
            var first = hasher.Compute(image);
            var second = hasher.Compute(image);

            Assert.Equal(0, ImageHasher.Distance(first, second));
            Assert.Equal(1d, ImageHasher.Similarity(first, second), 6);
        }
    }

    [Fact(DisplayName = "整体提亮后指纹基本不变")]
    public void BrightnessIsStable()
    {
        var dark = Circle(96, 96);
        var bright = Circle(96, 96);
        for (var y = 0; y < bright.Height; y++)
        {
            var row = bright.GetRowSpan(y);
            for (var x = 0; x < row.Length; x++) row[x] = (Byte)Math.Min(255, row[x] + 30);
        }

        foreach (var algorithm in Enum.GetValues<ImageHashAlgorithm>())
        {
            var hasher = new ImageHasher { Algorithm = algorithm };
            var distance = ImageHasher.Distance(hasher.Compute(dark), hasher.Compute(bright));

            Assert.True(distance <= 4, $"{algorithm} 提亮后距离过大：{distance}");
        }
    }

    [Fact(DisplayName = "放大两倍后指纹仍然接近")]
    public void ScaleIsStable()
    {
        var small = Circle(64, 64);
        var large = Circle(128, 128);

        foreach (var algorithm in Enum.GetValues<ImageHashAlgorithm>())
        {
            var hasher = new ImageHasher { Algorithm = algorithm };
            var distance = ImageHasher.Distance(hasher.Compute(small), hasher.Compute(large));

            Assert.True(distance <= 6, $"{algorithm} 放大后距离过大：{distance}");
        }
    }

    [Fact(DisplayName = "结构不同的图指纹差异明显")]
    public void DifferentStructuresDiffer()
    {
        var hasher = new ImageHasher();
        var distance = ImageHasher.Distance(hasher.Compute(HalfSplit(64, 64, false)), hasher.Compute(Circle(64, 64)));

        Assert.True(distance >= 10, $"结构不同应产生较大距离，实际 {distance}");
        Assert.True(ImageHasher.Similarity(hasher.Compute(HalfSplit(64, 64, false)), hasher.Compute(HalfSplit(64, 64, true))) < 0.9, "左右反转应明显不同");
    }

    [Fact(DisplayName = "指纹要求图像非空")]
    public void RejectsNull()
    {
        Assert.Throws<ArgumentNullException>(() => new ImageHasher().Compute(null));
    }
}
