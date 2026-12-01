namespace NewLife.Vision.Calib;

/// <summary>相机内参与畸变系数</summary>
/// <remarks>
/// 采用针孔模型：像素坐标 u = fx·xd + γ·yd + cx，v = fy·yd + cy，
/// 其中 (xd, yd) 是归一化平面坐标经径向与切向畸变后的结果。
/// 由 <see cref="CameraCalibrator"/> 求解，也可以直接填入厂商给出的参数使用。
/// </remarks>
public sealed class CameraIntrinsics
{
    #region 属性
    /// <summary>横向焦距（像素）</summary>
    public Double Fx { get; set; }

    /// <summary>纵向焦距（像素）</summary>
    public Double Fy { get; set; }

    /// <summary>主点横坐标（像素）</summary>
    public Double Cx { get; set; }

    /// <summary>主点纵坐标（像素）</summary>
    public Double Cy { get; set; }

    /// <summary>坐标轴倾斜系数，方形像素下为 0</summary>
    public Double Skew { get; set; }

    /// <summary>一阶径向畸变</summary>
    public Double K1 { get; set; }

    /// <summary>二阶径向畸变</summary>
    public Double K2 { get; set; }

    /// <summary>三阶径向畸变</summary>
    public Double K3 { get; set; }

    /// <summary>切向畸变系数 p1</summary>
    public Double P1 { get; set; }

    /// <summary>切向畸变系数 p2</summary>
    public Double P2 { get; set; }

    /// <summary>标定时的图像宽度</summary>
    public Int32 ImageWidth { get; set; }

    /// <summary>标定时的图像高度</summary>
    public Int32 ImageHeight { get; set; }

    /// <summary>重投影均方根误差（像素），标定质量指标</summary>
    public Double ReprojectionError { get; set; }
    #endregion

    #region 坐标变换
    /// <summary>归一化坐标经畸变后的位置</summary>
    /// <param name="x">归一化横坐标</param>
    /// <param name="y">归一化纵坐标</param>
    /// <returns>畸变后的归一化坐标</returns>
    public (Double X, Double Y) Distort(Double x, Double y)
    {
        var r2 = x * x + y * y;
        var radial = 1 + (K1 + (K2 + K3 * r2) * r2) * r2;
        var dx = 2 * P1 * x * y + P2 * (r2 + 2 * x * x);
        var dy = P1 * (r2 + 2 * y * y) + 2 * P2 * x * y;

        return (x * radial + dx, y * radial + dy);
    }

    /// <summary>把畸变后的归一化坐标还原成理想坐标</summary>
    /// <param name="xd">畸变后的归一化横坐标</param>
    /// <param name="yd">畸变后的归一化纵坐标</param>
    /// <param name="iterations">迭代次数，默认 20，通常 5 次即可收敛</param>
    /// <returns>理想归一化坐标</returns>
    public (Double X, Double Y) Undistort(Double xd, Double yd, Int32 iterations = 20)
    {
        var x = xd;
        var y = yd;
        for (var i = 0; i < iterations; i++)
        {
            var r2 = x * x + y * y;
            var radial = 1 + (K1 + (K2 + K3 * r2) * r2) * r2;
            if (Math.Abs(radial) < 1e-9) break;

            var dx = 2 * P1 * x * y + P2 * (r2 + 2 * x * x);
            var dy = P1 * (r2 + 2 * y * y) + 2 * P2 * x * y;
            x = (xd - dx) / radial;
            y = (yd - dy) / radial;
        }

        return (x, y);
    }

    /// <summary>把归一化坐标投影成像素坐标</summary>
    /// <param name="x">归一化横坐标（已含畸变）</param>
    /// <param name="y">归一化纵坐标（已含畸变）</param>
    /// <returns>像素坐标</returns>
    public (Double X, Double Y) ToPixel(Double x, Double y) => (Fx * x + Skew * y + Cx, Fy * y + Cy);

    /// <summary>把像素坐标换算成畸变后的归一化坐标</summary>
    /// <param name="u">像素横坐标</param>
    /// <param name="v">像素纵坐标</param>
    /// <returns>归一化坐标</returns>
    public (Double X, Double Y) ToNormalized(Double u, Double v)
    {
        var y = (v - Cy) / Fy;
        var x = (u - Cx - Skew * y) / Fx;

        return (x, y);
    }
    #endregion

    /// <summary>返回可读的内参文本</summary>
    /// <returns>形如 fx=800.0 fy=800.0 cx=320.0 cy=240.0 的文本</returns>
    public override String ToString() => $"fx={Fx:F1} fy={Fy:F1} cx={Cx:F1} cy={Cy:F1} k1={K1:F4} k2={K2:F4}";
}
