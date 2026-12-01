namespace NewLife.Vision;

/// <summary>视觉图像像素格式</summary>
/// <remarks>只覆盖视觉理解常用的紧凑像素布局；文件编解码与调色板格式由图像基础库负责。</remarks>
public enum VisionPixelFormat
{
    /// <summary>8 位灰度，每像素 1 字节</summary>
    Gray8,

    /// <summary>24 位 RGB，每像素 3 字节，通道顺序 R-G-B</summary>
    Rgb24,

    /// <summary>24 位 BGR，每像素 3 字节，通道顺序 B-G-R</summary>
    Bgr24,

    /// <summary>32 位 RGBA，每像素 4 字节，通道顺序 R-G-B-A</summary>
    Rgba32,

    /// <summary>32 位 BGRA，每像素 4 字节，通道顺序 B-G-R-A</summary>
    Bgra32,
}
