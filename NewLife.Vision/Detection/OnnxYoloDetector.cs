namespace NewLife.Vision.Detection;

/// <summary>模型文件驱动的 YOLO 检测器</summary>
/// <remarks>
/// 模型外置在磁盘上：启动时解析 ONNX 元数据拿到输入尺寸，再由调用方提供的会话工厂创建推理会话。
/// 模型缺失、文件损坏或工厂返回空时把 <see cref="IsAvailable"/> 置为 false 并记录原因，
/// 检测调用返回空列表，业务可以选择跳过或告警，而不是崩溃。
/// </remarks>
public sealed class OnnxYoloDetector : IObjectDetector
{
    /// <summary>模型元数据，加载成功时非空</summary>
    public OnnxModelInfo Info { get; private set; }

    /// <summary>推理会话，加载失败时为空</summary>
    public IModelSession Session { get; private set; }

    /// <summary>解码选项</summary>
    public YoloOptions DecodeOptions { get; set; } = new();

    /// <summary>是否可用</summary>
    public Boolean IsAvailable => Session != null;

    /// <summary>加载失败原因，可用时为空</summary>
    public String LoadError { get; private set; } = "";

    /// <summary>尝试按模型文件创建检测器</summary>
    /// <param name="modelPath">ONNX 模型路径</param>
    /// <param name="sessionFactory">会话工厂，入参是解析出的模型元数据</param>
    /// <param name="options">解码选项，为空时使用默认值</param>
    /// <returns>检测器；加载失败时返回不可用实例而不是抛异常</returns>
    /// <exception cref="ArgumentNullException">模型路径为空时抛出</exception>
    public static OnnxYoloDetector Create(String modelPath, Func<OnnxModelInfo, IModelSession> sessionFactory, YoloOptions options = null)
    {
        if (String.IsNullOrEmpty(modelPath)) throw new ArgumentNullException(nameof(modelPath));

        var detector = new OnnxYoloDetector();
        if (options != null) detector.DecodeOptions = options;

        try
        {
            detector.Info = OnnxModelInfo.Load(modelPath);
            if (detector.Info.IsDynamic)
            {
                detector.LoadError = "模型输入尺寸是动态维，请在会话工厂里确定输入尺寸";
                return detector;
            }

            detector.Session = sessionFactory?.Invoke(detector.Info);
            if (detector.Session == null) detector.LoadError = "会话工厂没有返回推理会话";
        }
        catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException)
        {
            detector.LoadError = ex.Message;
        }

        return detector;
    }

    /// <summary>检测图像中的目标</summary>
    /// <param name="image">输入图像</param>
    /// <param name="options">检测选项</param>
    /// <returns>检测结果；检测器不可用时返回空列表</returns>
    /// <exception cref="ArgumentNullException">图像为空时抛出</exception>
    public IList<DetectionResult> Detect(VisionImage image, DetectionOptions options = null)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));
        if (!IsAvailable) return [];

        var detector = new YoloObjectDetector(Session) { DecodeOptions = DecodeOptions };
        return detector.Detect(image, options);
    }
}
