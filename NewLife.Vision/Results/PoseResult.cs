namespace NewLife.Vision;

/// <summary>带关键点的检测结果</summary>
public sealed class PoseResult : DetectionResult
{
    /// <summary>关键点列表，顺序由模型定义（COCO 17 点为鼻、眼、耳、肩、肘、腕、髋、膝、踝）</summary>
    public IList<Keypoint> Keypoints { get; set; } = [];
}
