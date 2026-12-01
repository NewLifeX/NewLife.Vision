using NewLife.Vision.Internal;

namespace NewLife.Vision.Quality;

/// <summary>图像质量评估</summary>
/// <remarks>
/// 在送识别之前先判断这张图值不值得识别：模糊、偏暗、对比度不足、过曝都会让识别率骤降，
/// 早早给出"需重拍"比事后解释识别失败更划算。
/// 清晰度用拉普拉斯响应的方差衡量；各项阈值都是经验值，必须按现场相机与光照调参。
/// </remarks>
public sealed class ImageQualityAssessor
{
    /// <summary>最低清晰度（拉普拉斯方差），默认 100</summary>
    public Double MinSharpness { get; set; } = 100;

    /// <summary>允许的最低平均灰度，默认 30</summary>
    public Double MinBrightness { get; set; } = 30;

    /// <summary>允许的最高平均灰度，默认 250；白底标签天然偏亮，阈值不宜压得太低</summary>
    public Double MaxBrightness { get; set; } = 250;

    /// <summary>最低对比度（灰度标准差），默认 20</summary>
    public Double MinContrast { get; set; } = 20;

    /// <summary>允许的最大过曝比例，默认 1 表示不判定；白底单据大面积是白，需要时按现场设置</summary>
    public Double MaxOverexposedRatio { get; set; } = 1;

    /// <summary>允许的最大欠曝比例，默认 1 表示不判定；按现场设置</summary>
    public Double MaxUnderexposedRatio { get; set; } = 1;

    /// <summary>测量图像的质量指标</summary>
    /// <param name="image">输入图像</param>
    /// <returns>质量指标</returns>
    /// <exception cref="ArgumentNullException">图像为空时抛出</exception>
    public ImageQuality Measure(VisionImage image)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));

        var gray = GrayFrame.FromImage(image);
        var width = gray.Width;
        var height = gray.Height;
        var pixels = gray.Pixels;

        var sum = 0.0;
        var over = 0;
        var under = 0;
        foreach (var item in pixels)
        {
            sum += item;
            if (item >= 250) over++;
            else if (item <= 5) under++;
        }

        var count = pixels.Length;
        var brightness = count > 0 ? sum / count : 0;
        var variance = 0.0;
        foreach (var item in pixels)
        {
            var diff = item - brightness;
            variance += diff * diff;
        }
        var contrast = count > 0 ? Math.Sqrt(variance / count) : 0;

        return new ImageQuality
        {
            Sharpness = LaplacianVariance(gray),
            Brightness = brightness,
            Contrast = contrast,
            OverexposedRatio = count > 0 ? (Double)over / count : 0,
            UnderexposedRatio = count > 0 ? (Double)under / count : 0,
            Width = width,
            Height = height,
        };
    }

    /// <summary>评估图像并给出是否可识别的结论</summary>
    /// <param name="image">输入图像</param>
    /// <returns>判定结论，包含命中的问题与原始指标</returns>
    /// <exception cref="ArgumentNullException">图像为空时抛出</exception>
    public QualityVerdict Assess(VisionImage image)
    {
        var quality = Measure(image);
        var issues = QualityIssues.None;

        if (quality.Sharpness < MinSharpness) issues |= QualityIssues.Blurry;
        if (quality.Brightness < MinBrightness) issues |= QualityIssues.TooDark;
        if (quality.Brightness > MaxBrightness) issues |= QualityIssues.TooBright;
        if (quality.Contrast < MinContrast) issues |= QualityIssues.LowContrast;
        if (quality.OverexposedRatio > MaxOverexposedRatio) issues |= QualityIssues.Overexposed;
        if (quality.UnderexposedRatio > MaxUnderexposedRatio) issues |= QualityIssues.Underexposed;

        return new QualityVerdict
        {
            IsAcceptable = issues == QualityIssues.None,
            Issues = issues,
            Quality = quality,
        };
    }

    /// <summary>计算拉普拉斯响应的方差；边界像素不参与，避免边缘伪影干扰</summary>
    private static Double LaplacianVariance(GrayFrame gray)
    {
        var width = gray.Width;
        var height = gray.Height;
        if (width < 3 || height < 3) return 0;

        var sum = 0.0;
        var sum2 = 0.0;
        var count = 0;
        var pixels = gray.Pixels;
        for (var y = 1; y < height - 1; y++)
        {
            var offset = y * width;
            for (var x = 1; x < width - 1; x++)
            {
                var center = pixels[offset + x];
                var value = pixels[offset + x - 1] + pixels[offset + x + 1] + pixels[offset - width + x] + pixels[offset + width + x] - 4 * center;
                sum += value;
                sum2 += (Double)value * value;
                count++;
            }
        }
        if (count == 0) return 0;

        var mean = sum / count;
        return sum2 / count - mean * mean;
    }
}
