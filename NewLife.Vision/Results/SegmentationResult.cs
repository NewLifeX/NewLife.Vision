namespace NewLife.Vision;

/// <summary>带掩码的检测结果</summary>
/// <remarks>掩码与包围盒等宽等高，按行优先存放，255 表示属于目标、0 表示背景。</remarks>
public sealed class SegmentationResult : DetectionResult
{
    /// <summary>包围盒内的二值掩码，行优先，长度等于 <see cref="DetectionResult.Width"/> × <see cref="DetectionResult.Height"/></summary>
    public Byte[] Mask { get; set; }

    /// <summary>掩码中的前景像素数</summary>
    public Int32 MaskArea
    {
        get
        {
            if (Mask == null) return 0;

            var count = 0;
            foreach (var value in Mask)
            {
                if (value != 0) count++;
            }

            return count;
        }
    }
}
