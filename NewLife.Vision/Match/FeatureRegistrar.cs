using NewLife.Imaging.Processing;
using NewLife.Vision.Internal;
using NewLife.Vision.Prep;

namespace NewLife.Vision.Match;

/// <summary>特征点配准</summary>
/// <remarks>
/// 用于模板匹配覆盖不了的大幅形变场景：模板与目标图各提特征点，按描述子做比值检验匹配，
/// 再用 RANSAC 估计单应矩阵，剔除误匹配后输出把模板四角映射到目标图的四边形。
/// 特征与描述子全部自研，不引用第三方视觉库。
/// </remarks>
public sealed class FeatureRegistrar : ITemplateMatcher
{
    /// <summary>最多保留的特征点数，默认 300</summary>
    public Int32 MaxFeatures { get; set; } = 300;

    /// <summary>FAST 角点阈值，默认 20</summary>
    public Int32 FastThreshold { get; set; } = 20;

    /// <summary>描述子匹配的汉明距离上限，默认 64</summary>
    public Int32 MaxDistance { get; set; } = 64;

    /// <summary>RANSAC 重投影误差阈值（像素），默认 3</summary>
    public Double ReprojectionError { get; set; } = 3;

    /// <summary>RANSAC 迭代次数，默认 300</summary>
    public Int32 Iterations { get; set; } = 300;

    /// <summary>判定配准成功所需的最少内点数，默认 8</summary>
    public Int32 MinInliers { get; set; } = 8;

    /// <summary>候选尺度，按模板边长等比缩放后分别配准，取内点最多者；为空表示只用原始尺度</summary>
    public Double[] Scales { get; set; }

    /// <summary>只做模板匹配，返回外接矩形；配准请使用 <see cref="Register"/></summary>
    /// <param name="image">源图</param>
    /// <param name="template">模板图</param>
    /// <param name="options">匹配选项</param>
    /// <returns>命中结果，取四边形外接矩形</returns>
    public IList<MatchResult> Match(VisionImage image, VisionImage template, MatchOptions options = null)
    {
        var registration = Register(image, template);
        if (!registration.Success) return [];

        var minX = Double.MaxValue;
        var minY = Double.MaxValue;
        var maxX = Double.MinValue;
        var maxY = Double.MinValue;
        foreach (var point in registration.Quad)
        {
            if (point.X < minX) minX = point.X;
            if (point.Y < minY) minY = point.Y;
            if (point.X > maxX) maxX = point.X;
            if (point.Y > maxY) maxY = point.Y;
        }

        var score = registration.InlierRatio;
        if (options != null && options.MinScore > 0 && score < options.MinScore) return [];

        return
        [
            new MatchResult
            {
                X = (Int32)Math.Round(minX),
                Y = (Int32)Math.Round(minY),
                Width = (Int32)Math.Round(maxX - minX),
                Height = (Int32)Math.Round(maxY - minY),
                CenterX = (minX + maxX) / 2,
                CenterY = (minY + maxY) / 2,
                Score = score,
                Angle = registration.Angle,
            },
        ];
    }

    /// <summary>把模板配准到目标图</summary>
    /// <param name="image">目标图</param>
    /// <param name="template">模板图</param>
    /// <returns>配准结果，包含单应矩阵与模板四角在目标图中的位置</returns>
    /// <exception cref="ArgumentNullException">图像或模板为空时抛出</exception>
    public RegistrationResult Register(VisionImage image, VisionImage template)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));
        if (template == null) throw new ArgumentNullException(nameof(template));

        var target = GrayFrame.FromImage(image);

        // BRIEF 描述子不具备尺度不变性，按候选尺度分别配准，取内点最多者
        var scales = Scales != null && Scales.Length > 0 ? Scales : [1.0];
        RegistrationResult best = null;
        foreach (var scale in scales)
        {
            if (scale <= 0) continue;

            var scaled = ScaleTemplate(template, scale);
            if (scaled == null) continue;

            var current = RegisterCore(target, scaled);
            current.Scale = scale;
            if (current.Matches > 0) current.InlierRatio = (Double)current.Inliers / current.Matches;

            if (best == null || current.Inliers > best.Inliers) best = current;
            if (current.Success && current.InlierRatio > 0.9) break;
        }

        return best ?? new RegistrationResult { Success = false, Quad = [] };
    }

    private RegistrationResult RegisterCore(GrayFrame target, VisionImage template)
    {
        var source = GrayFrame.FromImage(template);
        var sourceFeatures = FeatureDetector.Detect(source, MaxFeatures, FastThreshold);
        var targetFeatures = FeatureDetector.Detect(target, MaxFeatures, FastThreshold);
        var result = new RegistrationResult { Success = false, Quad = [] };
        if (sourceFeatures.Count < MinInliers || targetFeatures.Count < MinInliers) return result;

        var pairs = MatchFeatures(sourceFeatures, targetFeatures, out var matchCount);
        result.Matches = matchCount;
        if (pairs.Count < 4) return result;

        var homography = Ransac(pairs, out var inliers);
        result.Inliers = inliers;
        result.InlierRatio = matchCount > 0 ? (Double)inliers / matchCount : 0;
        result.Success = homography != null && inliers >= MinInliers;
        if (!result.Success) return result;

        result.Homography = homography;
        result.Quad =
        [
            ToPoint(homography, 0, 0),
            ToPoint(homography, template.Width - 1, 0),
            ToPoint(homography, template.Width - 1, template.Height - 1),
            ToPoint(homography, 0, template.Height - 1),
        ];
        result.Angle = Math.Round(Math.Atan2(result.Quad[1].Y - result.Quad[0].Y, result.Quad[1].X - result.Quad[0].X) * 180 / Math.PI, 1);

        return result;
    }

    private static VisionImage ScaleTemplate(VisionImage template, Double scale)
    {
        var width = (Int32)Math.Round(template.Width * scale);
        var height = (Int32)Math.Round(template.Height * scale);
        if (width < 24 || height < 24) return null;
        if (width == template.Width && height == template.Height) return template;

        return ImageProcessor.Resize(template.ToImageFrame(), width, height, ImageResizeMode.Bilinear).ToVisionImage();
    }

    private List<(FeatureDetector.FeaturePoint Source, FeatureDetector.FeaturePoint Target)> MatchFeatures(List<FeatureDetector.FeaturePoint> source, List<FeatureDetector.FeaturePoint> target, out Int32 matchCount)
    {
        var pairs = new List<(FeatureDetector.FeaturePoint, FeatureDetector.FeaturePoint)>();
        matchCount = 0;
        foreach (var item in source)
        {
            var best = -1;
            var bestDistance = Int32.MaxValue;
            var second = Int32.MaxValue;
            for (var i = 0; i < target.Count; i++)
            {
                var distance = FeatureDetector.Distance(item.Descriptor, target[i].Descriptor);
                if (distance < bestDistance)
                {
                    second = bestDistance;
                    bestDistance = distance;
                    best = i;
                }
                else if (distance < second)
                {
                    second = distance;
                }
            }
            if (best < 0 || bestDistance > MaxDistance) continue;

            matchCount++;

            // 比值检验：最优距离要明显优于次优，避免重复纹理带来的误匹配
            if (second < Int32.MaxValue && bestDistance > second * 0.8) continue;

            pairs.Add((item, target[best]));
        }

        return pairs;
    }

    /// <summary>RANSAC 估计单应矩阵，返回内点数</summary>
    private Double[] Ransac(List<(FeatureDetector.FeaturePoint Source, FeatureDetector.FeaturePoint Target)> pairs, out Int32 inliers)
    {
        inliers = 0;
        if (pairs.Count < 4) return null;

        var random = new Random(20261201);
        Double[] best = null;
        var bestCount = 0;
        for (var iteration = 0; iteration < Iterations; iteration++)
        {
            var corners = new List<Int32>(4);
            while (corners.Count < 4)
            {
                var index = random.Next(pairs.Count);
                if (!corners.Contains(index)) corners.Add(index);
            }

            VisionPoint[] from =
            [
                new VisionPoint(pairs[corners[0]].Source.X, pairs[corners[0]].Source.Y),
                new VisionPoint(pairs[corners[1]].Source.X, pairs[corners[1]].Source.Y),
                new VisionPoint(pairs[corners[2]].Source.X, pairs[corners[2]].Source.Y),
                new VisionPoint(pairs[corners[3]].Source.X, pairs[corners[3]].Source.Y),
            ];
            VisionPoint[] to =
            [
                new VisionPoint(pairs[corners[0]].Target.X, pairs[corners[0]].Target.Y),
                new VisionPoint(pairs[corners[1]].Target.X, pairs[corners[1]].Target.Y),
                new VisionPoint(pairs[corners[2]].Target.X, pairs[corners[2]].Target.Y),
                new VisionPoint(pairs[corners[3]].Target.X, pairs[corners[3]].Target.Y),
            ];

            Double[] matrix;
            try
            {
                matrix = Homography.Solve(from, to);
            }
            catch (InvalidOperationException)
            {
                continue;
            }

            var count = 0;
            foreach (var pair in pairs)
            {
                var (x, y) = Homography.Apply(matrix, pair.Source.X, pair.Source.Y);
                var dx = x - pair.Target.X;
                var dy = y - pair.Target.Y;
                if (dx * dx + dy * dy <= ReprojectionError * ReprojectionError) count++;
            }

            if (count <= bestCount) continue;

            bestCount = count;
            best = matrix;
            if (count >= pairs.Count * 0.9) break;
        }

        inliers = bestCount;
        if (best == null) return null;

        // 用全部内点重新拟合，再按新模型重选内点迭代一次，收敛到更稳的解
        var model = best;
        for (var round = 0; round < 2; round++)
        {
            var inlierSource = new List<VisionPoint>();
            var inlierTarget = new List<VisionPoint>();
            foreach (var pair in pairs)
            {
                var (x, y) = Homography.Apply(model, pair.Source.X, pair.Source.Y);
                var dx = x - pair.Target.X;
                var dy = y - pair.Target.Y;
                if (dx * dx + dy * dy > ReprojectionError * ReprojectionError) continue;

                inlierSource.Add(new VisionPoint(pair.Source.X, pair.Source.Y));
                inlierTarget.Add(new VisionPoint(pair.Target.X, pair.Target.Y));
            }
            if (inlierSource.Count < 4) break;

            model = Homography.SolveLeastSquares(inlierSource, inlierTarget);
        }

        return model;
    }

    private static VisionPoint ToPoint(Double[] matrix, Double x, Double y)
    {
        var (px, py) = Homography.Apply(matrix, x, y);
        return new VisionPoint(Math.Round(px, 1), Math.Round(py, 1));
    }
}
