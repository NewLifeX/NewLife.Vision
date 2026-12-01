namespace NewLife.Vision;

/// <summary>圆检测结果</summary>
public sealed class DetectedCircle
{
    /// <summary>圆心横坐标</summary>
    public Double CenterX { get; set; }

    /// <summary>圆心纵坐标</summary>
    public Double CenterY { get; set; }

    /// <summary>半径（像素）</summary>
    public Double Radius { get; set; }

    /// <summary>累加器票数</summary>
    public Int32 Votes { get; set; }

    /// <summary>圆周方向上命中边缘的比例，0~1</summary>
    public Double Support { get; set; }

    /// <summary>返回可读的圆文本</summary>
    /// <returns>形如 C(50.0, 60.0) R=20.0 的文本</returns>
    public override String ToString() => $"C({CenterX:F1}, {CenterY:F1}) R={Radius:F1}";
}
