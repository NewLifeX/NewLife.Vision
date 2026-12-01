using NewLife.Vision.Internal;

namespace NewLife.Vision.Face;

/// <summary>无模型人脸比对器</summary>
/// <remarks>
/// 把人脸图缩到固定网格灰度，减均值后求归一化相关系数，取值裁剪到 0~1。
/// 零依赖、毫秒级，适合同光照同姿态的 1:1 快速比对；跨姿态、跨光照请改用 <see cref="ModelFaceMatcher"/>。
/// 相似度是否判定为同一人由调用方按场景标定阈值。
/// </remarks>
public sealed class GridFaceMatcher : IFaceMatcher
{
    #region 属性
    /// <summary>归一化网格边长，默认 32；越大保留细节越多，越小越抗噪</summary>
    public Int32 GridSize { get; set; } = 32;
    #endregion

    #region 比对
    /// <summary>比较两张人脸图的相似度</summary>
    /// <param name="first">第一张人脸图</param>
    /// <param name="second">第二张人脸图</param>
    /// <returns>相似度，取值 0~1，越大越像</returns>
    /// <exception cref="ArgumentNullException">任一图像为空时抛出</exception>
    public Double Compare(VisionImage first, VisionImage second)
    {
        if (first == null) throw new ArgumentNullException(nameof(first));
        if (second == null) throw new ArgumentNullException(nameof(second));

        var a = Normalize(first);
        var b = Normalize(second);
        if (a.Length != b.Length) throw new InvalidOperationException("两张人脸图归一化后的长度不一致");

        var sum = 0.0;
        for (var i = 0; i < a.Length; i++) sum += a[i] * b[i];

        return sum < 0 ? 0 : sum > 1 ? 1 : sum;
    }
    #endregion

    #region 辅助
    private Double[] Normalize(VisionImage image)
    {
        var size = GridSize > 0 ? GridSize : 32;
        var grid = GrayFrame.FromImage(image).ResizeTo(size, size);
        var pixels = grid.Pixels;
        var count = pixels.Length;

        var mean = 0.0;
        for (var i = 0; i < count; i++) mean += pixels[i];
        mean /= count;

        var values = new Double[count];
        var norm = 0.0;
        for (var i = 0; i < count; i++)
        {
            var value = pixels[i] - mean;
            values[i] = value;
            norm += value * value;
        }

        // 纯色图缺少结构信息，归一化后全零，与任何图的相关性都是 0
        norm = Math.Sqrt(norm);
        if (norm <= 1e-6) return values;

        for (var i = 0; i < count; i++) values[i] /= norm;

        return values;
    }
    #endregion
}
