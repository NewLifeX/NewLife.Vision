namespace NewLife.Vision;

/// <summary>特征点配准结果</summary>
public sealed class RegistrationResult
{
    /// <summary>是否配准成功，内点数不足时为 false</summary>
    public Boolean Success { get; set; }

    /// <summary>匹配上的特征点对数</summary>
    public Int32 Matches { get; set; }

    /// <summary>RANSAC 认可的内点数</summary>
    public Int32 Inliers { get; set; }

    /// <summary>内点占总匹配的比例</summary>
    public Double InlierRatio { get; set; }

    /// <summary>把模板坐标映射到目标图的单应矩阵，长度 8；失败时为空</summary>
    public Double[] Homography { get; set; }

    /// <summary>把模板四角映射到目标图得到的四边形</summary>
    public VisionPoint[] Quad { get; set; }

    /// <summary>命中的模板尺度</summary>
    public Double Scale { get; set; } = 1;

    /// <summary>估计的旋转角（度），由单应矩阵的旋转分量近似得到</summary>
    public Double Angle { get; set; }
}
