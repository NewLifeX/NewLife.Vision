namespace NewLife.Vision;

/// <summary>图像预处理结果</summary>
public sealed class PreprocessResult
{
    /// <summary>预处理后的图像</summary>
    public VisionImage Image { get; set; }

    /// <summary>累计旋转角度（度），正值表示逆时针</summary>
    public Double Angle { get; set; }

    /// <summary>二值化阈值，小于等于 0 表示未二值化</summary>
    public Int32 Threshold { get; set; }

    /// <summary>累计缩放比例，1 表示未缩放</summary>
    public Double Scale { get; set; } = 1;

    /// <summary>实际执行的步骤名称</summary>
    public IList<String> Steps { get; set; } = [];

    /// <summary>预处理耗时</summary>
    public TimeSpan Elapsed { get; set; }
}
