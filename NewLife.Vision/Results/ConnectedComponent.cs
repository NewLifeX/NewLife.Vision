namespace NewLife.Vision;

/// <summary>连通域</summary>
public sealed class ConnectedComponent
{
    /// <summary>连通域编号，从 1 开始，按面积从大到小重新编号</summary>
    public Int32 Label { get; set; }

    /// <summary>像素面积</summary>
    public Int32 Area { get; set; }

    /// <summary>包围盒左上角 X 坐标</summary>
    public Int32 X { get; set; }

    /// <summary>包围盒左上角 Y 坐标</summary>
    public Int32 Y { get; set; }

    /// <summary>包围盒宽度</summary>
    public Int32 Width { get; set; }

    /// <summary>包围盒高度</summary>
    public Int32 Height { get; set; }

    /// <summary>质心横坐标</summary>
    public Double CenterX { get; set; }

    /// <summary>质心纵坐标</summary>
    public Double CenterY { get; set; }

    /// <summary>形状测量结果；未开启形状计算时为空</summary>
    public ShapeMeasurement Shape { get; set; }
}
