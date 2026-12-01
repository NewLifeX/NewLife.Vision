namespace NewLife.Vision;

/// <summary>目标检测结果</summary>
public class DetectionResult
{
    /// <summary>类别编号</summary>
    public Int32 ClassId { get; set; }

    /// <summary>类别名称</summary>
    public String Label { get; set; } = "";

    /// <summary>置信度，取值 0~1</summary>
    public Double Score { get; set; }

    /// <summary>包围盒左上角 X 坐标</summary>
    public Int32 X { get; set; }

    /// <summary>包围盒左上角 Y 坐标</summary>
    public Int32 Y { get; set; }

    /// <summary>包围盒宽度</summary>
    public Int32 Width { get; set; }

    /// <summary>包围盒高度</summary>
    public Int32 Height { get; set; }

    /// <summary>中心横坐标</summary>
    public Double CenterX => X + Width / 2.0;

    /// <summary>中心纵坐标</summary>
    public Double CenterY => Y + Height / 2.0;

    /// <summary>包围盒面积</summary>
    public Int32 Area => Math.Max(0, Width) * Math.Max(0, Height);
}
