namespace NewLife.Vision;

/// <summary>图像质量判定结论</summary>
public sealed class QualityVerdict
{
    /// <summary>是否可以直接送识别</summary>
    public Boolean IsAcceptable { get; set; }

    /// <summary>命中的质量问题，可多个</summary>
    public QualityIssues Issues { get; set; }

    /// <summary>本次评估得到的指标</summary>
    public ImageQuality Quality { get; set; }
}
