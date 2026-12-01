namespace NewLife.Vision.Detection;

/// <summary>目标检测管线</summary>
/// <remarks>
/// 在任意识别器之上做统一后处理：置信度过滤、类别过滤、非极大值抑制与结果截断。
/// 抑制按类别分别进行，避免不同类别的邻近目标互相吃掉。
/// </remarks>
public sealed class DetectionPipeline
{
    /// <summary>目标检测器</summary>
    public IObjectDetector Detector { get; }

    /// <summary>以指定检测器创建管线</summary>
    /// <param name="detector">目标检测器</param>
    /// <exception cref="ArgumentNullException">检测器为空时抛出</exception>
    public DetectionPipeline(IObjectDetector detector)
    {
        Detector = detector ?? throw new ArgumentNullException(nameof(detector));
    }

    /// <summary>检测并做后处理</summary>
    /// <param name="image">输入图像</param>
    /// <param name="options">检测选项，为空时使用默认选项</param>
    /// <returns>过滤、抑制并截断后的结果，按分数从高到低排列</returns>
    /// <exception cref="ArgumentNullException">图像为空时抛出</exception>
    /// <exception cref="InvalidOperationException">检测器返回空集合时抛出</exception>
    public IList<DetectionResult> Detect(VisionImage image, DetectionOptions options = null)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));

        options ??= new DetectionOptions();
        var detections = Detector.Detect(image, options) ?? throw new InvalidOperationException("目标检测器返回空结果");

        var filtered = new List<DetectionResult>();
        foreach (var item in detections)
        {
            if (item == null) continue;
            if (options.MinScore > 0 && item.Score < options.MinScore) continue;
            if (options.ClassIds != null && options.ClassIds.Length > 0 && Array.IndexOf(options.ClassIds, item.ClassId) < 0) continue;

            filtered.Add(item);
        }

        var suppressed = Suppress(filtered, options.NmsThreshold);
        if (options.MaxResults > 0 && suppressed.Count > options.MaxResults) suppressed.RemoveRange(options.MaxResults, suppressed.Count - options.MaxResults);

        return suppressed;
    }

    /// <summary>按类别做非极大值抑制</summary>
    /// <param name="detections">候选目标</param>
    /// <param name="threshold">交并比阈值，小于等于 0 表示不抑制</param>
    /// <returns>保留下来的目标，按分数从高到低排列</returns>
    public static List<DetectionResult> Suppress(IList<DetectionResult> detections, Double threshold)
    {
        var sorted = new List<DetectionResult>();
        foreach (var item in detections) sorted.Add(item);

        sorted.Sort((a, b) => b.Score.CompareTo(a.Score));
        if (threshold <= 0) return sorted;

        var kept = new List<DetectionResult>();
        foreach (var item in sorted)
        {
            var overlapped = false;
            foreach (var exist in kept)
            {
                if (exist.ClassId != item.ClassId) continue;
                if (IntersectionOverUnion(exist, item) <= threshold) continue;

                overlapped = true;
                break;
            }
            if (!overlapped) kept.Add(item);
        }

        return kept;
    }

    /// <summary>计算两个包围盒的交并比</summary>
    /// <param name="a">第一个目标</param>
    /// <param name="b">第二个目标</param>
    /// <returns>交并比，无交集时为 0</returns>
    /// <exception cref="ArgumentNullException">任一目标为空时抛出</exception>
    public static Double IntersectionOverUnion(DetectionResult a, DetectionResult b)
    {
        if (a == null) throw new ArgumentNullException(nameof(a));
        if (b == null) throw new ArgumentNullException(nameof(b));

        var left = Math.Max(a.X, b.X);
        var top = Math.Max(a.Y, b.Y);
        var right = Math.Min(a.X + a.Width, b.X + b.Width);
        var bottom = Math.Min(a.Y + a.Height, b.Y + b.Height);
        if (right <= left || bottom <= top) return 0;

        var intersection = (Double)(right - left) * (bottom - top);
        var union = a.Area + b.Area - intersection;
        return union <= 0 ? 0 : intersection / union;
    }
}
