using NewLife.Imaging.Processing;

namespace NewLife.Vision.Prep;

/// <summary>二值化步骤</summary>
/// <remarks>阈值为 0 时用 Otsu 法自动估算，实际使用的阈值写回上下文。</remarks>
public sealed class BinarizePreprocessor : IImagePreprocessor
{
    /// <summary>步骤名称</summary>
    public String Name => "Binarize";

    /// <summary>固定阈值，0 表示按 Otsu 自动估算</summary>
    /// <remarks>阈值语义与 Imaging 一致：小于阈值的像素为黑，大于等于阈值的为白。</remarks>
    public Byte Threshold { get; set; }

    /// <summary>把图像二值化</summary>
    /// <param name="image">输入图像</param>
    /// <param name="context">预处理上下文</param>
    /// <returns>黑白图像</returns>
    public VisionImage Process(VisionImage image, PreprocessContext context)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));

        var frame = image.ToImageFrame();
        var threshold = Threshold > 0 ? Threshold : OtsuCutoff(frame);
        if (context != null) context.Threshold = threshold;

        return ImageProcessor.Binarize(frame, threshold).ToVisionImage();
    }

    /// <summary>取 Otsu 阈值作为二分点：Imaging 返回暗类最大值，二值化按小于阈值判黑，因此加一</summary>
    private static Byte OtsuCutoff(NewLife.Imaging.ImageFrame frame)
    {
        var threshold = ImageProcessor.OtsuThreshold(frame);
        return threshold < 255 ? (Byte)(threshold + 1) : (Byte)255;
    }
}
