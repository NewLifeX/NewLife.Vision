namespace NewLife.Vision.Measure;

/// <summary>圆检测选项</summary>
public sealed class CircleDetectionOptions
{
    /// <summary>边缘梯度幅值阈值，默认 120</summary>
    public Double EdgeThreshold { get; set; } = 120;

    /// <summary>最小半径（像素），默认 10</summary>
    public Int32 MinRadius { get; set; } = 10;

    /// <summary>最大半径（像素），默认 100</summary>
    public Int32 MaxRadius { get; set; } = 100;

    /// <summary>半径搜索步长（像素），默认 1；越大越快但半径越粗</summary>
    public Int32 RadiusStep { get; set; } = 1;

    /// <summary>圆心累加器投票阈值，默认 24</summary>
    public Int32 Votes { get; set; } = 24;

    /// <summary>累加器降采样倍数，默认 1；大于 1 时先降采样再投票以省时间</summary>
    public Int32 Downsample { get; set; } = 1;

    /// <summary>是否先做 3x3 高斯平滑，默认 true；栅格化圆环的梯度方向抖动靠它抹平</summary>
    public Boolean Smooth { get; set; } = true;

    /// <summary>两个圆心小于该距离时只保留票数高的，默认 10</summary>
    public Double MinDistance { get; set; } = 10;

    /// <summary>圆周命中率下限，默认 0.5；低于该值的候选视为误检丢弃</summary>
    public Double MinSupport { get; set; } = 0.5;

    /// <summary>最多输出的圆数，按票数从高到低截断；小于等于 0 表示不限制</summary>
    public Int32 MaxCircles { get; set; }
}
