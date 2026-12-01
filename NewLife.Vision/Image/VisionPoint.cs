namespace NewLife.Vision;

/// <summary>浮点坐标点，用于角点与几何计算</summary>
public readonly struct VisionPoint
{
    /// <summary>横坐标</summary>
    public Double X { get; }

    /// <summary>纵坐标</summary>
    public Double Y { get; }

    /// <summary>以坐标创建点</summary>
    /// <param name="x">横坐标</param>
    /// <param name="y">纵坐标</param>
    public VisionPoint(Double x, Double y)
    {
        X = x;
        Y = y;
    }

    /// <summary>返回可读的坐标文本</summary>
    /// <returns>形如 (12.3, 45.6) 的文本</returns>
    public override String ToString() => $"({X:F1}, {Y:F1})";
}
