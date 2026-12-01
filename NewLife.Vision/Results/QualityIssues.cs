namespace NewLife.Vision;

/// <summary>图像质量问题标记</summary>
[Flags]
public enum QualityIssues
{
    /// <summary>无问题</summary>
    None = 0,

    /// <summary>模糊，清晰度低于阈值</summary>
    Blurry = 1,

    /// <summary>偏暗，平均灰度过低</summary>
    TooDark = 2,

    /// <summary>偏亮，平均灰度过高</summary>
    TooBright = 4,

    /// <summary>对比度不足，灰度标准差过低</summary>
    LowContrast = 8,

    /// <summary>过曝像素过多</summary>
    Overexposed = 16,

    /// <summary>欠曝像素过多</summary>
    Underexposed = 32,
}
