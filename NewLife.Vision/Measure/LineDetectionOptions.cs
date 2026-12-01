namespace NewLife.Vision.Measure;

/// <summary>直线检测选项</summary>
public sealed class LineDetectionOptions
{
    /// <summary>边缘梯度幅值阈值，默认 120</summary>
    public Double EdgeThreshold { get; set; } = 120;

    /// <summary>累加器投票阈值，命中该值的候选才输出，默认 30</summary>
    public Int32 Votes { get; set; } = 30;

    /// <summary>角度分辨率（度），默认 1；越大越快但角度越粗</summary>
    public Double ThetaStep { get; set; } = 1;

    /// <summary>输出线段的最短长度（像素），默认 20</summary>
    public Double MinLength { get; set; } = 20;

    /// <summary>归入同一条线段的最大间隙（像素），默认 3</summary>
    public Double MaxGap { get; set; } = 3;

    /// <summary>最多输出的线段数，按投票数从高到低截断；小于等于 0 表示不限制</summary>
    public Int32 MaxLines { get; set; }
}
