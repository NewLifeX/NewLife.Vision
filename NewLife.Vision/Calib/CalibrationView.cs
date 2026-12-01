namespace NewLife.Vision.Calib;

/// <summary>一组标定视图：平面标靶点与对应图像点</summary>
/// <remarks>标靶取平面 Z=0，物点用标靶坐标系（毫米或格数均可）；图像点用像素坐标。</remarks>
public sealed class CalibrationView
{
    /// <summary>物点（标靶平面上的 X、Y，Z 视为 0）</summary>
    public IList<VisionPoint> ObjectPoints { get; set; }

    /// <summary>与物点一一对应的图像点（像素）</summary>
    public IList<VisionPoint> ImagePoints { get; set; }
}
