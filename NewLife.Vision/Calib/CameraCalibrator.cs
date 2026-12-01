using static NewLife.Vision.Calib.LinearAlgebra;

namespace NewLife.Vision.Calib;

/// <summary>平面标靶相机标定</summary>
/// <remarks>
/// 标靶取平面 Z=0，至少 3 个不同姿态、每个视图至少 4 个点。
/// 求解分两步：先用单应矩阵分解出各视图的近似位姿，再以重投影误差为目标，用
/// Levenberg–Marquardt 联合优化 fx、fy、cx、cy 与径向畸变 k1、k2（位姿每轮由单应矩阵解析给出）。
/// 这样即便标定图带明显桶形畸变也能收敛，不需要先验内参。
/// 切向畸变与三阶径向畸变不参与拟合，保持为 0。
/// </remarks>
public sealed class CameraCalibrator
{
    /// <summary>最少视图数，默认 3；少于该值内参不可解</summary>
    public Int32 MinViews { get; set; } = 3;

    /// <summary>最大迭代次数，默认 60</summary>
    public Int32 MaxIterations { get; set; } = 60;

    /// <summary>执行标定</summary>
    /// <param name="views">标定视图集合</param>
    /// <param name="imageWidth">图像宽度</param>
    /// <param name="imageHeight">图像高度</param>
    /// <returns>相机内参与畸变系数，含重投影误差</returns>
    /// <exception cref="ArgumentNullException">视图集合为空时抛出</exception>
    /// <exception cref="ArgumentException">视图数或点数不足、点数不匹配时抛出</exception>
    /// <exception cref="InvalidOperationException">数据退化导致无法求解时抛出</exception>
    public CameraIntrinsics Calibrate(IList<CalibrationView> views, Int32 imageWidth, Int32 imageHeight)
    {
        if (views == null) throw new ArgumentNullException(nameof(views));

        var minViews = Math.Max(1, MinViews);
        if (views.Count < minViews) throw new ArgumentException($"至少需要 {minViews} 个标定视图", nameof(views));

        foreach (var view in views)
        {
            if (view == null) throw new ArgumentException("标定视图不能为空", nameof(views));
            if (view.ObjectPoints == null || view.ImagePoints == null) throw new ArgumentException("标定视图的物点与图像点不能为空", nameof(views));
            if (view.ObjectPoints.Count < 4) throw new ArgumentException("每个视图至少需要 4 个点", nameof(views));
            if (view.ObjectPoints.Count != view.ImagePoints.Count) throw new ArgumentException("物点与图像点数量必须一致", nameof(views));
        }

        // 初值取图像中心与长边尺度，畸变为 0
        var size = Math.Max(imageWidth, imageHeight);
        Double[] initial = [size, size, imageWidth / 2.0, imageHeight / 2.0, 0, 0];

        var parameters = Optimize(views, initial);

        var intrinsics = new CameraIntrinsics
        {
            Fx = parameters[0],
            Fy = parameters[1],
            Cx = parameters[2],
            Cy = parameters[3],
            K1 = parameters[4],
            K2 = parameters[5],
            ImageWidth = imageWidth,
            ImageHeight = imageHeight,
        };
        intrinsics.ReprojectionError = ComputeReprojectionError(views, intrinsics);

        return intrinsics;
    }

    #region 优化
    /// <summary>Levenberg–Marquardt 优化内参与畸变，位姿每轮由单应矩阵解析给出</summary>
    private Double[] Optimize(IList<CalibrationView> views, Double[] initial)
    {
        var x = (Double[])initial.Clone();
        var residuals = BuildResiduals(views, x);
        var current = SumSquares(residuals);
        var lambda = 1e-3;

        var iterations = Math.Max(1, MaxIterations);
        var rejected = 0;
        for (var iteration = 0; iteration < iterations; iteration++)
        {
            // 已到数值极限（合成数据往往几轮就收敛）或连续拒绝，提前结束
            if (current < 1e-12 || rejected >= 6) break;

            var n = x.Length;
            var jacobian = new Double[n][];
            for (var j = 0; j < n; j++)
            {
                var step = 1e-6 * Math.Max(1, Math.Abs(x[j]));
                var probe = (Double[])x.Clone();
                probe[j] += step;

                var shifted = BuildResiduals(views, probe);
                var column = new Double[shifted.Length];
                for (var i = 0; i < shifted.Length; i++) column[i] = (shifted[i] - residuals[i]) / step;
                jacobian[j] = column;
            }

            // 构造法方程 (JᵀJ + λ·diag) δ = -Jᵀr
            var normal = new Double[n][];
            var rhs = new Double[n];
            for (var i = 0; i < n; i++)
            {
                normal[i] = new Double[n];
                for (var j = 0; j < n; j++)
                {
                    var sum = 0.0;
                    for (var k = 0; k < residuals.Length; k++) sum += jacobian[i][k] * jacobian[j][k];
                    normal[i][j] = sum;
                }

                var value = 0.0;
                for (var k = 0; k < residuals.Length; k++) value -= jacobian[i][k] * residuals[k];
                rhs[i] = value;
            }

            for (var i = 0; i < n; i++) normal[i][i] += lambda * Math.Max(1e-9, normal[i][i]);

            Double[] delta;
            try
            {
                delta = Solve(normal, rhs);
            }
            catch (InvalidOperationException)
            {
                lambda *= 10;
                continue;
            }

            var candidate = new Double[n];
            for (var i = 0; i < n; i++) candidate[i] = x[i] + delta[i];

            var candidateResiduals = BuildResiduals(views, candidate);
            var next = SumSquares(candidateResiduals);
            if (next < current)
            {
                x = candidate;
                residuals = candidateResiduals;
                current = next;
                lambda = Math.Max(1e-9, lambda / 3);
                rejected = 0;
            }
            else
            {
                lambda *= 5;
                rejected++;
            }
        }

        return x;
    }

    private static Double SumSquares(Double[] values)
    {
        var sum = 0.0;
        foreach (var value in values) sum += value * value;

        return sum;
    }

    /// <summary>在纠偏后的理想像素空间计算重投影残差</summary>
    private static Double[] BuildResiduals(IList<CalibrationView> views, Double[] parameters)
    {
        var intrinsics = new CameraIntrinsics
        {
            Fx = parameters[0],
            Fy = parameters[1],
            Cx = parameters[2],
            Cy = parameters[3],
            K1 = parameters[4],
            K2 = parameters[5],
        };

        // 参数越界时给一个巨大的惩罚项，避免优化跑到非物理区域
        if (intrinsics.Fx < 1 || intrinsics.Fy < 1 || Math.Abs(intrinsics.K1) > 5 || Math.Abs(intrinsics.K2) > 5) return [1e6];

        var residuals = new List<Double>();
        foreach (var view in views)
        {
            var ideal = new List<VisionPoint>(view.ImagePoints.Count);
            foreach (var point in view.ImagePoints)
            {
                var (xd, yd) = intrinsics.ToNormalized(point.X, point.Y);
                var (xu, yu) = intrinsics.Undistort(xd, yd, 8);
                var (u, v) = intrinsics.ToPixel(xu, yu);
                ideal.Add(new VisionPoint(u, v));
            }

            var homography = ComputeHomography(view.ObjectPoints, ideal);
            if (!TryDecomposePose(intrinsics, homography, out var r, out var t)) return [1e6];

            for (var i = 0; i < view.ObjectPoints.Count; i++)
            {
                var point = view.ObjectPoints[i];
                var (x, y, z) = Project(r, t, point.X, point.Y);
                if (z <= 1e-9) return [1e6];

                var (u, v) = intrinsics.ToPixel(x / z, y / z);
                residuals.Add(ideal[i].X - u);
                residuals.Add(ideal[i].Y - v);
            }
        }

        return [.. residuals];
    }
    #endregion

    #region 单应矩阵
    /// <summary>归一化 DLT 求平面单应矩阵</summary>
    private static Double[][] ComputeHomography(IList<VisionPoint> objectPoints, IList<VisionPoint> imagePoints)
    {
        var (objectNormalized, objectScale, objectCenter) = Normalize(objectPoints);
        var (imageNormalized, imageScale, imageCenter) = Normalize(imagePoints);

        var count = objectNormalized.Count;
        var rows = new Double[count * 2][];
        for (var i = 0; i < count; i++)
        {
            var (x, y) = objectNormalized[i];
            var (u, v) = imageNormalized[i];

            rows[i * 2] = [-x, -y, -1, 0, 0, 0, u * x, u * y, u];
            rows[i * 2 + 1] = [0, 0, 0, -x, -y, -1, v * x, v * y, v];
        }

        var normal = new Double[9][];
        for (var i = 0; i < 9; i++)
        {
            normal[i] = new Double[9];
            for (var j = 0; j < 9; j++)
            {
                var sum = 0.0;
                foreach (var row in rows) sum += row[i] * row[j];
                normal[i][j] = sum;
            }
        }

        var h = SmallestEigenvector(normal);
        var normalized = new Double[][]
        {
            [h[0], h[1], h[2]],
            [h[3], h[4], h[5]],
            [h[6], h[7], h[8]],
        };

        // 反归一化：H = T_img⁻¹ · Hn · T_obj
        var toImage = Multiply(normalized, NormalizeMatrix(objectScale, objectCenter));
        var homography = Multiply(Inverse3(NormalizeMatrix(imageScale, imageCenter)), toImage);

        var scale = Math.Abs(homography[2][2]) > 1e-12 ? homography[2][2] : 1;
        for (var i = 0; i < 3; i++)
        {
            for (var j = 0; j < 3; j++) homography[i][j] /= scale;
        }

        return homography;
    }

    private static (List<(Double X, Double Y)> Points, Double Scale, (Double X, Double Y) Center) Normalize(IList<VisionPoint> points)
    {
        var centerX = 0.0;
        var centerY = 0.0;
        foreach (var point in points)
        {
            centerX += point.X;
            centerY += point.Y;
        }
        centerX /= points.Count;
        centerY /= points.Count;

        var distance = 0.0;
        foreach (var point in points)
        {
            var dx = point.X - centerX;
            var dy = point.Y - centerY;
            distance += Math.Sqrt(dx * dx + dy * dy);
        }
        distance /= points.Count;

        var scale = distance > 1e-12 ? Math.Sqrt(2) / distance : 1;
        var list = new List<(Double X, Double Y)>(points.Count);
        foreach (var point in points) list.Add(((point.X - centerX) * scale, (point.Y - centerY) * scale));

        return (list, scale, (centerX, centerY));
    }

    private static Double[][] NormalizeMatrix(Double scale, (Double X, Double Y) center) =>
    [
        [scale, 0, -scale * center.X],
        [0, scale, -scale * center.Y],
        [0, 0, 1],
    ];
    #endregion

    #region 位姿
    /// <summary>由单应矩阵分解出相机位姿，失败返回 false</summary>
    private static Boolean TryDecomposePose(CameraIntrinsics intrinsics, Double[][] homography, out Double[][] rotation, out Double[] translation)
    {
        rotation = null;
        translation = null;

        var k = new Double[][]
        {
            [intrinsics.Fx, intrinsics.Skew, intrinsics.Cx],
            [0, intrinsics.Fy, intrinsics.Cy],
            [0, 0, 1],
        };

        Double[][] inverse;
        try
        {
            inverse = Inverse3(k);
        }
        catch (InvalidOperationException)
        {
            return false;
        }

        var h1 = new[] { homography[0][0], homography[1][0], homography[2][0] };
        var h2 = new[] { homography[0][1], homography[1][1], homography[2][1] };
        var h3 = new[] { homography[0][2], homography[1][2], homography[2][2] };

        var k1 = Transform(inverse, h1);
        var k2 = Transform(inverse, h2);
        var k3 = Transform(inverse, h3);

        var norm = Math.Sqrt(k1[0] * k1[0] + k1[1] * k1[1] + k1[2] * k1[2]);
        if (norm < 1e-12 || Double.IsNaN(norm)) return false;

        var lambda = 1 / norm;
        var r1 = new[] { k1[0] * lambda, k1[1] * lambda, k1[2] * lambda };
        var r2 = new[] { k2[0] * lambda, k2[1] * lambda, k2[2] * lambda };
        var t = new[] { k3[0] * lambda, k3[1] * lambda, k3[2] * lambda };

        if (t[2] < 0)
        {
            for (var i = 0; i < 3; i++)
            {
                r1[i] = -r1[i];
                r2[i] = -r2[i];
                t[i] = -t[i];
            }
        }

        // 施密特正交化，保证 R 是旋转矩阵
        var r1Norm = Math.Sqrt(r1[0] * r1[0] + r1[1] * r1[1] + r1[2] * r1[2]);
        for (var i = 0; i < 3; i++) r1[i] /= r1Norm;

        var dot = r2[0] * r1[0] + r2[1] * r1[1] + r2[2] * r1[2];
        for (var i = 0; i < 3; i++) r2[i] -= dot * r1[i];

        var r2Norm = Math.Sqrt(r2[0] * r2[0] + r2[1] * r2[1] + r2[2] * r2[2]);
        if (r2Norm < 1e-12) return false;
        for (var i = 0; i < 3; i++) r2[i] /= r2Norm;

        var r3 = new[]
        {
            r1[1] * r2[2] - r1[2] * r2[1],
            r1[2] * r2[0] - r1[0] * r2[2],
            r1[0] * r2[1] - r1[1] * r2[0],
        };

        rotation = new Double[][]
        {
            [r1[0], r2[0], r3[0]],
            [r1[1], r2[1], r3[1]],
            [r1[2], r2[2], r3[2]],
        };
        translation = t;

        return true;
    }

    private static Double[] Transform(Double[][] matrix, Double[] vector) =>
    [
        matrix[0][0] * vector[0] + matrix[0][1] * vector[1] + matrix[0][2] * vector[2],
        matrix[1][0] * vector[0] + matrix[1][1] * vector[1] + matrix[1][2] * vector[2],
        matrix[2][0] * vector[0] + matrix[2][1] * vector[1] + matrix[2][2] * vector[2],
    ];

    private static (Double X, Double Y, Double Z) Project(Double[][] r, Double[] t, Double x, Double y) => (
        r[0][0] * x + r[0][1] * y + t[0],
        r[1][0] * x + r[1][1] * y + t[1],
        r[2][0] * x + r[2][1] * y + t[2]);
    #endregion

    #region 误差
    /// <summary>按原图（含畸变）计算重投影均方根误差</summary>
    private static Double ComputeReprojectionError(IList<CalibrationView> views, CameraIntrinsics intrinsics)
    {
        var sum = 0.0;
        var count = 0;
        foreach (var view in views)
        {
            // 位姿要用理想点求，否则畸变会把单应矩阵带偏
            var ideal = new List<VisionPoint>(view.ImagePoints.Count);
            foreach (var point in view.ImagePoints)
            {
                var (xd, yd) = intrinsics.ToNormalized(point.X, point.Y);
                var (xu, yu) = intrinsics.Undistort(xd, yd, 20);
                var (u, v) = intrinsics.ToPixel(xu, yu);
                ideal.Add(new VisionPoint(u, v));
            }

            var homography = ComputeHomography(view.ObjectPoints, ideal);
            if (!TryDecomposePose(intrinsics, homography, out var r, out var t)) continue;

            for (var i = 0; i < view.ObjectPoints.Count; i++)
            {
                var point = view.ObjectPoints[i];
                var (x, y, z) = Project(r, t, point.X, point.Y);
                if (z <= 1e-9) continue;

                var (xd, yd) = intrinsics.Distort(x / z, y / z);
                var (u, v) = intrinsics.ToPixel(xd, yd);
                var dx = u - view.ImagePoints[i].X;
                var dy = v - view.ImagePoints[i].Y;
                sum += dx * dx + dy * dy;
                count++;
            }
        }

        return count == 0 ? 0 : Math.Sqrt(sum / count);
    }
    #endregion
}
