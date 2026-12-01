using NewLife.Imaging.Processing;

namespace NewLife.Vision.Prep;

/// <summary>缩放步骤</summary>
/// <remarks>按最长边等比缩放，只缩不放；等比缩小能把超大图拉回识别器合适的输入尺寸，也顺带降低后续耗时。</remarks>
public sealed class ResizePreprocessor : IImagePreprocessor
{
    /// <summary>步骤名称</summary>
    public String Name => "Resize";

    /// <summary>最长边上限（像素），小于等于 0 表示不缩放</summary>
    public Int32 MaxSide { get; set; }

    /// <summary>是否只缩不放，默认 true</summary>
    public Boolean OnlyShrink { get; set; } = true;

    /// <summary>重采样方式，默认双线性</summary>
    public ImageResizeMode Mode { get; set; } = ImageResizeMode.Bilinear;

    /// <summary>按最长边等比缩放</summary>
    /// <param name="image">输入图像</param>
    /// <param name="context">预处理上下文</param>
    /// <returns>缩放后的图像；未触发缩放时返回输入图像</returns>
    public VisionImage Process(VisionImage image, PreprocessContext context)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));
        if (MaxSide <= 0) return image;

        var side = Math.Max(image.Width, image.Height);
        if (OnlyShrink && side <= MaxSide) return image;

        var scale = (Double)MaxSide / side;
        var width = Math.Max(1, (Int32)Math.Round(image.Width * scale));
        var height = Math.Max(1, (Int32)Math.Round(image.Height * scale));
        if (width == image.Width && height == image.Height) return image;

        if (context != null) context.Scale *= (Double)width / image.Width;

        return ImageProcessor.Resize(image.ToImageFrame(), width, height, Mode).ToVisionImage();
    }
}
