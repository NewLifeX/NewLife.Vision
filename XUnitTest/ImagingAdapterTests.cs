using NewLife.Imaging;
using NewLife.Vision;
using Xunit;

namespace XUnitTest;

/// <summary>ImageFrame 与 VisionImage 互转测试</summary>
public class ImagingAdapterTests
{
    [Fact(DisplayName = "图像帧转视觉图像保持尺寸与像素格式")]
    public void ImageFrameToVisionImage()
    {
        var frame = ImageFrame.Create(2, 2, PixelFormat.Rgb24);
        var row = frame.GetRowSpan(0);
        row[0] = 1;
        row[1] = 2;
        row[2] = 3;

        var image = frame.ToVisionImage();

        Assert.Equal(2, image.Width);
        Assert.Equal(2, image.Height);
        Assert.Equal(VisionPixelFormat.Rgb24, image.Format);
        Assert.Equal(frame.Stride, image.Stride);
        Assert.Equal(1, image.GetRowSpan(0)[0]);
        Assert.Equal(2, image.GetRowSpan(0)[1]);
        Assert.Equal(3, image.GetRowSpan(0)[2]);
    }

    [Fact(DisplayName = "视觉图像转图像帧保持像素与格式")]
    public void VisionImageToImageFrame()
    {
        var image = VisionImage.Create(2, 1, VisionPixelFormat.Bgra32);
        var row = image.GetRowSpan(0);
        row[0] = 10;
        row[1] = 20;
        row[2] = 30;
        row[3] = 40;

        var frame = image.ToImageFrame();

        Assert.Equal(2, frame.Width);
        Assert.Equal(1, frame.Height);
        Assert.Equal(PixelFormat.Bgra32, frame.Format);
        var pixels = frame.GetRowSpan(0);
        Assert.Equal(10, pixels[0]);
        Assert.Equal(20, pixels[1]);
        Assert.Equal(30, pixels[2]);
        Assert.Equal(40, pixels[3]);
    }

    [Fact(DisplayName = "非零偏移的视觉图像转换后像素正确")]
    public void OffsetImageToImageFrame()
    {
        var data = new Byte[16];
        data[4] = 7;
        data[5] = 8;
        data[6] = 9;
        var image = new VisionImage(data, 4, 1, 1, 3, VisionPixelFormat.Rgb24);

        var frame = image.ToImageFrame();

        Assert.Equal(PixelFormat.Rgb24, frame.Format);
        Assert.Equal(7, frame.GetRowSpan(0)[0]);
        Assert.Equal(8, frame.GetRowSpan(0)[1]);
        Assert.Equal(9, frame.GetRowSpan(0)[2]);
    }

    [Fact(DisplayName = "灰度格式双向映射")]
    public void GrayFormatMapping()
    {
        Assert.Equal(VisionPixelFormat.Gray8, PixelFormat.Gray8.ToVisionPixelFormat());
        Assert.Equal(PixelFormat.Gray8, VisionPixelFormat.Gray8.ToPixelFormat());
    }

    [Fact(DisplayName = "数组切片的图像帧转视觉图像保持偏移与像素")]
    public void SlicedImageFrameToVisionImage()
    {
        var data = new Byte[24];
        data[4] = 11;
        data[5] = 12;
        data[6] = 13;
        var frame = new ImageFrame(1, 1, PixelFormat.Rgb24, 3, new Memory<Byte>(data, 4, 3));

        var image = frame.ToVisionImage();

        Assert.Equal(4, image.Offset);
        Assert.Equal(11, image.GetRowSpan(0)[0]);
        Assert.Equal(12, image.GetRowSpan(0)[1]);
        Assert.Equal(13, image.GetRowSpan(0)[2]);
    }
}
