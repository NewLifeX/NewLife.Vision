namespace NewLife.Vision;

/// <summary>轮廓与形状测量结果</summary>
public sealed class ShapeMeasurement
{
    /// <summary>像素面积</summary>
    public Int32 Area { get; set; }

    /// <summary>凸包周长，用于估算圆度</summary>
    public Double Perimeter { get; set; }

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

    /// <summary>外接矩形长宽比，长边比短边，小于 1 时按 1 处理</summary>
    public Double AspectRatio { get; set; }

    /// <summary>圆度，4πA/P²，越接近 1 越像圆</summary>
    public Double Circularity { get; set; }

    /// <summary>填充率，面积占包围盒的比例</summary>
    public Double FillRatio { get; set; }

    /// <summary>最小外接矩形的中心横坐标</summary>
    public Double RectCenterX { get; set; }

    /// <summary>最小外接矩形的中心纵坐标</summary>
    public Double RectCenterY { get; set; }

    /// <summary>最小外接矩形宽度（长边）</summary>
    public Double RectWidth { get; set; }

    /// <summary>最小外接矩形高度（短边）</summary>
    public Double RectHeight { get; set; }

    /// <summary>最小外接矩形长边相对水平方向的旋转角（度），范围 [-90, 90)</summary>
    public Double RectAngle { get; set; }

    /// <summary>最小外接圆圆心横坐标</summary>
    public Double CircleCenterX { get; set; }

    /// <summary>最小外接圆圆心纵坐标</summary>
    public Double CircleCenterY { get; set; }

    /// <summary>最小外接圆半径</summary>
    public Double CircleRadius { get; set; }

    /// <summary>多边形逼近结果，未开启逼近时为空</summary>
    public IList<VisionPoint> Polygon { get; set; }
}
