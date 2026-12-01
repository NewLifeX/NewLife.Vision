namespace NewLife.Vision;

/// <summary>模板匹配结果</summary>
public sealed class MatchResult
{
    /// <summary>命中区域左上角 X 坐标</summary>
    public Int32 X { get; set; }

    /// <summary>命中区域左上角 Y 坐标</summary>
    public Int32 Y { get; set; }

    /// <summary>命中区域宽度</summary>
    public Int32 Width { get; set; }

    /// <summary>命中区域高度</summary>
    public Int32 Height { get; set; }

    /// <summary>中心横坐标</summary>
    public Double CenterX { get; set; }

    /// <summary>中心纵坐标</summary>
    public Double CenterY { get; set; }

    /// <summary>归一化相关系数，1 表示完全一致</summary>
    public Double Score { get; set; }

    /// <summary>命中的模板尺度</summary>
    public Double Scale { get; set; } = 1;

    /// <summary>命中的模板角度（度）</summary>
    public Double Angle { get; set; }
}
