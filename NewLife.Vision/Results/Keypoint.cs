namespace NewLife.Vision;

/// <summary>人体关键点</summary>
public readonly struct Keypoint
{
    /// <summary>横坐标（原图像素）</summary>
    public Double X { get; }

    /// <summary>纵坐标（原图像素）</summary>
    public Double Y { get; }

    /// <summary>关键点置信度，0~1</summary>
    public Double Score { get; }

    /// <summary>以坐标与置信度创建关键点</summary>
    /// <param name="x">横坐标</param>
    /// <param name="y">纵坐标</param>
    /// <param name="score">置信度</param>
    public Keypoint(Double x, Double y, Double score)
    {
        X = x;
        Y = y;
        Score = score;
    }

    /// <summary>返回可读的关键点文本</summary>
    /// <returns>形如 (12.3, 45.6) 0.92 的文本</returns>
    public override String ToString() => $"({X:F1}, {Y:F1}) {Score:F2}";
}
