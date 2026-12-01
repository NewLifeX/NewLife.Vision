using NewLife.Vision.Detection;

namespace NewLife.Vision.Face;

/// <summary>人脸管线</summary>
/// <remarks>
/// 在任一人脸检测器之上做统一后处理：置信度过滤、活体过滤、重叠去重与结果截断。
/// 去重复用检测管线的交并比与非极大值抑制逻辑，保持两条链路口径一致。
/// </remarks>
public sealed class FacePipeline
{
    /// <summary>人脸检测器</summary>
    public IFaceDetector Detector { get; }

    /// <summary>以指定检测器创建管线</summary>
    /// <param name="detector">人脸检测器</param>
    /// <exception cref="ArgumentNullException">检测器为空时抛出</exception>
    public FacePipeline(IFaceDetector detector)
    {
        Detector = detector ?? throw new ArgumentNullException(nameof(detector));
    }

    /// <summary>检测并做后处理</summary>
    /// <param name="image">输入图像</param>
    /// <param name="options">人脸选项，为空时使用默认选项</param>
    /// <returns>过滤、去重并截断后的人脸，按分数从高到低排列</returns>
    /// <exception cref="ArgumentNullException">图像为空时抛出</exception>
    /// <exception cref="InvalidOperationException">检测器返回空集合时抛出</exception>
    public IList<FaceResult> Detect(VisionImage image, FaceOptions options = null)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));

        options ??= new FaceOptions();
        var faces = Detector.Detect(image, options) ?? throw new InvalidOperationException("人脸检测器返回空结果");

        var filtered = new List<FaceResult>();
        foreach (var item in faces)
        {
            if (item == null) continue;
            if (options.MinScore > 0 && item.Score < options.MinScore) continue;
            if (options.RequireLiveness && !item.IsLive) continue;

            filtered.Add(item);
        }

        // 转成统一的检测结果做重叠去重，再映射回来
        var boxes = new List<DetectionResult>();
        foreach (var item in filtered)
        {
            boxes.Add(new DetectionResult { X = item.X, Y = item.Y, Width = item.Width, Height = item.Height, Score = item.Score });
        }

        var kept = DetectionPipeline.Suppress(boxes, options.OverlapThreshold);
        var result = new List<FaceResult>(kept.Count);
        foreach (var box in kept)
        {
            foreach (var item in filtered)
            {
                if (item.X != box.X || item.Y != box.Y || item.Width != box.Width || item.Height != box.Height) continue;

                result.Add(item);
                break;
            }
        }

        if (options.MaxResults > 0 && result.Count > options.MaxResults) result.RemoveRange(options.MaxResults, result.Count - options.MaxResults);

        return result;
    }
}
