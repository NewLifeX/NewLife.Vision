namespace NewLife.Vision;

/// <summary>人脸检测结果</summary>
public sealed class FaceResult
{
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

    /// <summary>关键点坐标，按引擎约定顺序排列；引擎不提供时为空</summary>
    public IList<VisionPoint> Landmarks { get; set; } = [];

    /// <summary>是否通过活体判定；未做活体判定时为 true</summary>
    public Boolean IsLive { get; set; } = true;

    /// <summary>中心横坐标</summary>
    public Double CenterX => X + Width / 2.0;

    /// <summary>中心纵坐标</summary>
    public Double CenterY => Y + Height / 2.0;

    /// <summary>包围盒面积</summary>
    public Int32 Area => Math.Max(0, Width) * Math.Max(0, Height);
}
