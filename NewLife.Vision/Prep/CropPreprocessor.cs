using NewLife.Imaging.Processing;

namespace NewLife.Vision.Prep;

/// <summary>ROI 裁剪步骤</summary>
/// <remarks>裁剪区域超出图像时自动收缩到图像边界，完全落在图像外则抛异常，避免静默产出空图。</remarks>
public sealed class CropPreprocessor : IImagePreprocessor
{
    /// <summary>步骤名称</summary>
    public String Name => "Crop";

    /// <summary>裁剪起点横坐标</summary>
    public Int32 X { get; set; }

    /// <summary>裁剪起点纵坐标</summary>
    public Int32 Y { get; set; }

    /// <summary>裁剪宽度，小于等于 0 表示延伸到图像右边界</summary>
    public Int32 Width { get; set; }

    /// <summary>裁剪高度，小于等于 0 表示延伸到图像下边界</summary>
    public Int32 Height { get; set; }

    /// <summary>裁剪感兴趣区域</summary>
    /// <param name="image">输入图像</param>
    /// <param name="context">预处理上下文</param>
    /// <returns>裁剪后的图像</returns>
    /// <exception cref="ArgumentOutOfRangeException">裁剪区域与图像没有交集时抛出</exception>
    public VisionImage Process(VisionImage image, PreprocessContext context)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));

        var left = Math.Max(0, X);
        var top = Math.Max(0, Y);
        var right = Width > 0 ? Math.Min(image.Width, X + Width) : image.Width;
        var bottom = Height > 0 ? Math.Min(image.Height, Y + Height) : image.Height;
        if (right <= left || bottom <= top) throw new ArgumentOutOfRangeException(nameof(X), "裁剪区域与图像没有交集");

        return ImageProcessor.Crop(image.ToImageFrame(), left, top, right - left, bottom - top).ToVisionImage();
    }
}
