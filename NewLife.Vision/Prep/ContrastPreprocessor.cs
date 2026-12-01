using NewLife.Imaging.Processing;

namespace NewLife.Vision.Prep;

/// <summary>对比度拉伸步骤</summary>
/// <remarks>按直方图两端裁掉少量像素后线性拉伸，能显著改善偏暗、发灰的现场图像；裁切比例 0 表示按极值拉伸。</remarks>
public sealed class ContrastPreprocessor : IImagePreprocessor
{
    /// <summary>步骤名称</summary>
    public String Name => "Contrast";

    /// <summary>两端各裁掉的像素比例，取值 [0, 0.5)，默认 0.01 表示各裁 1%</summary>
    public Double ClipRatio { get; set; } = 0.01;

    /// <summary>拉伸图像对比度</summary>
    /// <param name="image">输入图像</param>
    /// <param name="context">预处理上下文</param>
    /// <returns>对比度调整后的图像</returns>
    public VisionImage Process(VisionImage image, PreprocessContext context)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));

        var clip = Math.Max(0, Math.Min(0.49, ClipRatio));
        return ImageProcessor.AutoLevel(image.ToImageFrame(), clip).ToVisionImage();
    }
}
