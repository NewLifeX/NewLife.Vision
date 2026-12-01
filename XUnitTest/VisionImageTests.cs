using NewLife.Vision;
using Xunit;

namespace XUnitTest;

[DisplayName("视觉图像基础")]
public class VisionImageTests
{
    [Fact]
    [DisplayName("创建图像时按像素格式计算紧密行跨度")]
    public void CreateUsesPackedStride()
    {
        var image = VisionImage.Create(4, 3, VisionPixelFormat.Rgb24);

        Assert.Equal(4, image.Width);
        Assert.Equal(3, image.Height);
        Assert.Equal(3, image.BytesPerPixel);
        Assert.Equal(12, image.Stride);
        Assert.Equal(36, image.Data.Length);
        Assert.Equal(0, image.Offset);
        Assert.Equal(VisionPixelFormat.Rgb24, image.Format);
    }

    [Fact]
    [DisplayName("行跨度包含行尾填充时行视图只暴露有效像素")]
    public void RowSpanSkipsPadding()
    {
        var data = new Byte[16 * 2];
        var image = new VisionImage(data, 0, 4, 2, 16, VisionPixelFormat.Rgb24);

        image.GetRowSpan(1)[5] = 0x7F;

        Assert.Equal(16 + 5, Array.IndexOf(data, (Byte)0x7F));
        Assert.Equal(32, image.GetPixelSpan().Length);
        Assert.Equal(12, image.GetRowSpan(0).Length);
    }

    [Fact]
    [DisplayName("行跨度小于每行像素字节数时拒绝创建")]
    public void RejectsTooSmallStride()
    {
        var data = new Byte[64];

        Assert.Throws<ArgumentOutOfRangeException>(() => new VisionImage(data, 0, 4, 2, 8, VisionPixelFormat.Rgb24));
    }

    [Fact]
    [DisplayName("缓冲区长度不足时拒绝创建")]
    public void RejectsShortBuffer()
    {
        var data = new Byte[20];

        Assert.Throws<ArgumentException>(() => new VisionImage(data, 0, 4, 2, 12, VisionPixelFormat.Rgb24));
    }

    [Fact]
    [DisplayName("偏移非法时拒绝创建")]
    public void RejectsBadOffset()
    {
        var data = new Byte[64];

        Assert.Throws<ArgumentOutOfRangeException>(() => new VisionImage(data, 65, 4, 2, 12, VisionPixelFormat.Rgb24));
    }

    [Fact]
    [DisplayName("克隆去除行尾填充并复制像素")]
    public void CloneRemovesPadding()
    {
        var data = new Byte[16 * 2];
        var image = new VisionImage(data, 0, 4, 2, 16, VisionPixelFormat.Rgb24);
        image.GetRowSpan(0)[0] = 1;
        image.GetRowSpan(0)[11] = 2;
        image.GetRowSpan(1)[0] = 3;
        image.GetRowSpan(1)[11] = 4;

        var clone = image.Clone();

        Assert.Equal(12, clone.Stride);
        Assert.Equal(24, clone.Data.Length);
        Assert.Equal(1, clone.Data[0]);
        Assert.Equal(2, clone.Data[11]);
        Assert.Equal(3, clone.Data[12]);
        Assert.Equal(4, clone.Data[23]);
        Assert.NotSame(image.Data, clone.Data);
    }
}
