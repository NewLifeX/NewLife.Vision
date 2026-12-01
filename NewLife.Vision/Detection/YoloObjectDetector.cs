namespace NewLife.Vision.Detection;

/// <summary>基于模型会话的 YOLO 检测器</summary>
/// <remarks>
/// 负责从原图到检测框的整条非推理链路：letterbox 预处理 → NCHW 张量 → 会话推理 → 输出解码 → 坐标反算。
/// 推理本身由 <see cref="IModelSession"/> 提供，自研推理栈落地后换一个会话即可接入真实模型。
/// </remarks>
public sealed class YoloObjectDetector : IObjectDetector
{
    /// <summary>模型会话</summary>
    public IModelSession Session { get; }

    /// <summary>解码选项，含类别数、布局与 letterbox 参数</summary>
    public YoloOptions DecodeOptions { get; set; } = new();

    /// <summary>归一化均值，默认 0</summary>
    public Single Mean { get; set; }

    /// <summary>归一化标准差，默认 255（即把 0~255 归一到 0~1）</summary>
    public Single Std { get; set; } = 255;

    /// <summary>以指定会话创建检测器</summary>
    /// <param name="session">模型会话</param>
    /// <exception cref="ArgumentNullException">会话为空时抛出</exception>
    public YoloObjectDetector(IModelSession session) => Session = session ?? throw new ArgumentNullException(nameof(session));

    /// <summary>检测图像中的目标</summary>
    /// <param name="image">输入图像</param>
    /// <param name="options">检测选项，覆盖解码选项里的分数阈值</param>
    /// <returns>检测结果，未做非极大值抑制</returns>
    /// <exception cref="ArgumentNullException">图像为空时抛出</exception>
    /// <exception cref="InvalidOperationException">会话没有返回输出时抛出</exception>
    public IList<DetectionResult> Detect(VisionImage image, DetectionOptions options = null)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));

        var (tensor, scale, padX, padY) = ModelInput.Letterbox(image, Session.InputWidth, Session.InputHeight, Mean, Std);
        var outputs = Session.Run(tensor);
        if (outputs == null || outputs.Count == 0) throw new InvalidOperationException("模型会话没有返回任何输出张量");

        var decode = new YoloOptions
        {
            ClassCount = DecodeOptions.ClassCount,
            HasObjectness = DecodeOptions.HasObjectness,
            Transposed = DecodeOptions.Transposed,
            MinScore = options != null && options.MinScore > 0 ? options.MinScore : DecodeOptions.MinScore,
            Labels = DecodeOptions.Labels,
            LetterboxScale = scale,
            PadX = padX,
            PadY = padY,
        };

        // 通道数决定锚点数量：长度 = 锚点 × (4 + 可选目标置信度 + 类别数)
        var stride = 4 + (decode.HasObjectness ? 1 : 0) + Math.Max(1, decode.ClassCount);
        var anchors = outputs[0].Length / stride;
        if (anchors <= 0) return [];

        return YoloPostprocessor.Decode(outputs[0], anchors, decode);
    }
}
