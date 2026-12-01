namespace NewLife.Vision;

/// <summary>直线段检测结果</summary>
/// <remarks>坐标以像素为单位，角度取 0~180 度，与 x 轴正方向夹角。</remarks>
public sealed class LineSegment
{
    /// <summary>起点横坐标</summary>
    public Double X1 { get; set; }

    /// <summary>起点纵坐标</summary>
    public Double Y1 { get; set; }

    /// <summary>终点横坐标</summary>
    public Double X2 { get; set; }

    /// <summary>终点纵坐标</summary>
    public Double Y2 { get; set; }

    /// <summary>线段长度（像素）</summary>
    public Double Length { get; set; }

    /// <summary>线段方向角（度），0~180</summary>
    public Double Angle { get; set; }

    /// <summary>霍夫累加器的投票数（近似支持像素数）</summary>
    public Int32 Votes { get; set; }

    /// <summary>返回可读的线段文本</summary>
    /// <returns>形如 (1.0, 2.0)-(3.0, 4.0) L=2.8 的文本</returns>
    public override String ToString() => $"({X1:F1}, {Y1:F1})-({X2:F1}, {Y2:F1}) L={Length:F1}";
}
