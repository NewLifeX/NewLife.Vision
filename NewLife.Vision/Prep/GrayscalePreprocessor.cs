using NewLife.Imaging.Processing;

namespace NewLife.Vision.Prep;

/// <summary>灰度化步骤</summary>
/// <remarks>已是灰度图时原样返回，不做拷贝。彩色转灰度按 Imaging 的亮度公式执行。</remarks>
public sealed class GrayscalePreprocessor : IImagePreprocessor
{
    /// <summary>步骤名称</summary>
    public String Name => "Grayscale";

    /// <summary>把图像转为灰度</summary>
    /// <param name="image">输入图像</param>
    /// <param name="context">预处理上下文</param>
    /// <returns>灰度图像</returns>
    public VisionImage Process(VisionImage image, PreprocessContext context)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));
        if (image.Format == VisionPixelFormat.Gray8) return image;

        return ImageProcessor.ToGrayscale(image.ToImageFrame()).ToVisionImage();
    }
}
