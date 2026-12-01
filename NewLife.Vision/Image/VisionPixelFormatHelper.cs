namespace NewLife.Vision;

/// <summary>视觉像素格式辅助方法</summary>
public static class VisionPixelFormatHelper
{
    /// <summary>获取指定像素格式的每像素字节数</summary>
    /// <param name="format">像素格式</param>
    /// <returns>每像素字节数</returns>
    /// <exception cref="ArgumentOutOfRangeException">格式不在枚举范围内时抛出</exception>
    public static Int32 GetBytesPerPixel(this VisionPixelFormat format) => format switch
    {
        VisionPixelFormat.Gray8 => 1,
        VisionPixelFormat.Rgb24 => 3,
        VisionPixelFormat.Bgr24 => 3,
        VisionPixelFormat.Rgba32 => 4,
        VisionPixelFormat.Bgra32 => 4,
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "不支持的像素格式"),
    };
}
