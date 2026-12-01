using System.Runtime.InteropServices;
using NewLife.Imaging;

namespace NewLife.Vision;

/// <summary>ImageFrame 与 VisionImage 的互转扩展</summary>
/// <remarks>
/// 两个类型都只描述像素布局，互转不复制像素（<see cref="ImageFrame.Data"/> 由数组承载时共享同一缓冲区）；
/// 缓冲区不是数组、或视觉图像存在非零偏移时按行复制为紧凑布局。
/// </remarks>
public static class ImageFrameExtensions
{
    /// <summary>把图像帧转换为视觉图像视图</summary>
    /// <param name="frame">图像帧</param>
    /// <returns>共享同一像素缓冲区的视觉图像</returns>
    /// <exception cref="ArgumentNullException">帧为空时抛出</exception>
    public static VisionImage ToVisionImage(this ImageFrame frame)
    {
        if (frame == null) throw new ArgumentNullException(nameof(frame));

        var format = frame.Format.ToVisionPixelFormat();
        if (MemoryMarshal.TryGetArray<Byte>(frame.Data, out var segment) && segment.Array != null)
            return new VisionImage(segment.Array, segment.Offset, frame.Width, frame.Height, frame.Stride, format);

        return new VisionImage(frame.Data.ToArray(), 0, frame.Width, frame.Height, frame.Stride, format);
    }

    /// <summary>把视觉图像转换为图像帧</summary>
    /// <param name="image">视觉图像</param>
    /// <returns>偏移为 0 且行跨度一致时共享缓冲区，否则复制为紧凑布局</returns>
    /// <exception cref="ArgumentNullException">图像为空时抛出</exception>
    public static ImageFrame ToImageFrame(this VisionImage image)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));

        var format = image.Format.ToPixelFormat();
        if (image.Offset == 0) return new ImageFrame(image.Width, image.Height, format, image.Stride, image.Data);

        var stride = image.Width * image.BytesPerPixel;
        var data = new Byte[stride * image.Height];
        for (var y = 0; y < image.Height; y++)
        {
            image.GetRowSpan(y).CopyTo(data.AsSpan(y * stride));
        }

        return new ImageFrame(image.Width, image.Height, format, stride, data);
    }

    /// <summary>把图像像素格式转换为视觉像素格式</summary>
    /// <param name="format">图像像素格式</param>
    /// <returns>对应的视觉像素格式</returns>
    /// <exception cref="ArgumentOutOfRangeException">不支持的格式时抛出</exception>
    public static VisionPixelFormat ToVisionPixelFormat(this PixelFormat format) => format switch
    {
        PixelFormat.Gray8 => VisionPixelFormat.Gray8,
        PixelFormat.Rgb24 => VisionPixelFormat.Rgb24,
        PixelFormat.Bgr24 => VisionPixelFormat.Bgr24,
        PixelFormat.Rgba32 => VisionPixelFormat.Rgba32,
        PixelFormat.Bgra32 => VisionPixelFormat.Bgra32,
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "不支持的图像像素格式"),
    };

    /// <summary>把视觉像素格式转换为图像像素格式</summary>
    /// <param name="format">视觉像素格式</param>
    /// <returns>对应的图像像素格式</returns>
    /// <exception cref="ArgumentOutOfRangeException">不支持的格式时抛出</exception>
    public static PixelFormat ToPixelFormat(this VisionPixelFormat format) => format switch
    {
        VisionPixelFormat.Gray8 => PixelFormat.Gray8,
        VisionPixelFormat.Rgb24 => PixelFormat.Rgb24,
        VisionPixelFormat.Bgr24 => PixelFormat.Bgr24,
        VisionPixelFormat.Rgba32 => PixelFormat.Rgba32,
        VisionPixelFormat.Bgra32 => PixelFormat.Bgra32,
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "不支持的视觉像素格式"),
    };
}
