using NewLife.Vision;
using NewLife.Vision.Calib;
using Xunit;

namespace XUnitTest;

/// <summary>相机标定测试：合成投影数据上验证内参、畸变恢复与重映射</summary>
public class CameraCalibrationTests
{
    private static List<VisionPoint> Grid(Int32 cols = 6, Int32 rows = 4, Double step = 30)
    {
        var points = new List<VisionPoint>();
        for (var y = 0; y < rows; y++)
        {
            for (var x = 0; x < cols; x++) points.Add(new VisionPoint(x * step, y * step));
        }
        return points;
    }

    private static Double[][] Rotation(Double ax, Double ay)
    {
        var cx = Math.Cos(ax);
        var sx = Math.Sin(ax);
        var cy = Math.Cos(ay);
        var sy = Math.Sin(ay);

        // R = Rx · Ry
        return
        [
            [cy, 0, sy],
            [sx * sy, cx, -sx * cy],
            [-cx * sy, sx, cx * cy],
        ];
    }

    private static IList<CalibrationView> Synthesize(CameraIntrinsics truth, Boolean distortion)
    {
        (Double Ax, Double Ay, Double Tx, Double Ty)[] poses =
        [
            (0.00, 0.00, 0, 0),
            (-0.20, 0.15, -40, -20),
            (0.18, -0.22, 30, 25),
            (-0.05, 0.25, -20, 30),
            (0.22, 0.05, 20, -30),
        ];

        var grid = Grid();
        var views = new List<CalibrationView>();
        foreach (var pose in poses)
        {
            var r = Rotation(pose.Ax, pose.Ay);
            Double[] t = [pose.Tx, pose.Ty, 420];

            var image = new List<VisionPoint>(grid.Count);
            foreach (var point in grid)
            {
                var xc = r[0][0] * point.X + r[0][1] * point.Y + t[0];
                var yc = r[1][0] * point.X + r[1][1] * point.Y + t[1];
                var zc = r[2][0] * point.X + r[2][1] * point.Y + t[2];

                var (xd, yd) = distortion ? truth.Distort(xc / zc, yc / zc) : (xc / zc, yc / zc);
                var (u, v) = truth.ToPixel(xd, yd);
                image.Add(new VisionPoint(u, v));
            }

            views.Add(new CalibrationView { ObjectPoints = grid, ImagePoints = image });
        }

        return views;
    }

    [Fact(DisplayName = "无畸变合成数据能还原焦距与主点")]
    public void RecoversIntrinsicsWithoutDistortion()
    {
        var truth = new CameraIntrinsics { Fx = 900, Fy = 900, Cx = 328, Cy = 244 };
        var views = Synthesize(truth, false);

        var result = new CameraCalibrator().Calibrate(views, 640, 480);

        Assert.InRange(result.Fx, 897, 903);
        Assert.InRange(result.Fy, 897, 903);
        Assert.InRange(result.Cx, 325, 331);
        Assert.InRange(result.Cy, 241, 247);
        Assert.InRange(result.ReprojectionError, 0, 0.5);
        Assert.InRange(Math.Abs(result.K1), 0, 1e-3);
    }

    [Fact(DisplayName = "带畸变的数据能同时还原内参与 k1/k2")]
    public void RecoversIntrinsicsWithDistortion()
    {
        var truth = new CameraIntrinsics { Fx = 900, Fy = 880, Cx = 328, Cy = 244, K1 = -0.12, K2 = 0.06 };
        var views = Synthesize(truth, true);

        var result = new CameraCalibrator().Calibrate(views, 640, 480);

        Assert.InRange(result.Fx, 890, 910);
        Assert.InRange(result.Fy, 870, 890);
        Assert.InRange(result.Cx, 320, 336);
        Assert.InRange(result.Cy, 236, 252);
        Assert.InRange(result.K1, -0.15, -0.09);
        Assert.InRange(result.K2, 0.03, 0.09);
        Assert.InRange(result.ReprojectionError, 0, 0.5);
    }

    [Fact(DisplayName = "畸变与反畸变互为逆运算")]
    public void UndistortInvertsDistortion()
    {
        var intrinsics = new CameraIntrinsics { Fx = 800, Fy = 800, Cx = 320, Cy = 240, K1 = -0.2, K2 = 0.05, P1 = 0.001, P2 = -0.001 };

        foreach (var (x, y) in new[] { (0.0, 0.0), (0.3, -0.2), (-0.4, 0.35), (0.05, 0.45) })
        {
            var (xd, yd) = intrinsics.Distort(x, y);
            var (ux, uy) = intrinsics.Undistort(xd, yd);

            Assert.Equal(x, ux, 6);
            Assert.Equal(y, uy, 6);
        }
    }

    [Fact(DisplayName = "零畸变时矫正不改变图像内容")]
    public void UndistortKeepsImageWithoutDistortion()
    {
        var intrinsics = new CameraIntrinsics { Fx = 800, Fy = 800, Cx = 100, Cy = 80 };
        var image = VisionImage.Create(200, 160, VisionPixelFormat.Rgb24);
        for (var y = 0; y < image.Height; y++)
        {
            var row = image.GetRowSpan(y);
            for (var x = 0; x < image.Width; x++)
            {
                row[x * 3] = (Byte)(x % 256);
                row[x * 3 + 1] = (Byte)(y % 256);
                row[x * 3 + 2] = 128;
            }
        }

        var result = new ImageUndistorter().Undistort(image, intrinsics);

        for (var y = 0; y < image.Height; y++)
        {
            Assert.Equal(image.GetRowSpan(y).ToArray(), result.GetRowSpan(y).ToArray());
        }
    }

    [Fact(DisplayName = "有畸变时角点像素被重映射，中心保持不变")]
    public void UndistortMovesCornersOnly()
    {
        var intrinsics = new CameraIntrinsics { Fx = 400, Fy = 400, Cx = 100, Cy = 100, K1 = -0.3 };
        var image = VisionImage.Create(200, 200, VisionPixelFormat.Gray8);
        for (var y = 0; y < image.Height; y++)
        {
            var row = image.GetRowSpan(y);
            for (var x = 0; x < image.Width; x++) row[x] = (Byte)((x / 10 + y / 10) % 2 == 0 ? 0 : 255);
        }

        var result = new ImageUndistorter().Undistort(image, intrinsics);

        Assert.Equal(image.GetRowSpan(100)[100], result.GetRowSpan(100)[100]);
        Assert.Equal(image.GetRowSpan(100)[0], result.GetRowSpan(100)[0]);
        Assert.NotEqual(image.GetRowSpan(150)[10], result.GetRowSpan(150)[10]);
    }

    [Fact(DisplayName = "视图或点数不足时拒绝标定")]
    public void RejectsInsufficientData()
    {
        var truth = new CameraIntrinsics { Fx = 900, Fy = 900, Cx = 320, Cy = 240 };
        var views = Synthesize(truth, false);

        Assert.Throws<ArgumentNullException>(() => new CameraCalibrator().Calibrate(null, 640, 480));
        Assert.Throws<ArgumentException>(() => new CameraCalibrator().Calibrate(views.Take(2).ToList(), 640, 480));

        var few = new List<CalibrationView> { new() { ObjectPoints = Grid().Take(3).ToList(), ImagePoints = views[0].ImagePoints.Take(3).ToList() } };
        Assert.Throws<ArgumentException>(() => new CameraCalibrator().Calibrate(few, 640, 480));

        var mismatch = new List<CalibrationView> { new() { ObjectPoints = Grid(), ImagePoints = views[0].ImagePoints.Take(5).ToList() } };
        Assert.Throws<ArgumentException>(() => new CameraCalibrator().Calibrate(mismatch, 640, 480));
    }
}
