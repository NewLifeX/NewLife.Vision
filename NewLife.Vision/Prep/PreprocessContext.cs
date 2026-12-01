namespace NewLife.Vision.Prep;

/// <summary>预处理上下文，在步骤之间传递几何与阈值信息</summary>
public sealed class PreprocessContext
{
    /// <summary>累计旋转角度（度），正值表示逆时针</summary>
    public Double Angle { get; set; }

    /// <summary>最近一次二值化阈值，小于等于 0 表示尚未二值化</summary>
    public Int32 Threshold { get; set; }

    /// <summary>累计缩放比例，1 表示未缩放</summary>
    public Double Scale { get; set; } = 1;
}
