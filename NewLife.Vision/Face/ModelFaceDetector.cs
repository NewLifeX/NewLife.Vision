namespace NewLife.Vision.Face;

/// <summary>基于模型会话的人脸检测器</summary>
/// <remarks>
/// 约定输出为 SCRFD/RetinaFace 风格：每行 15 个数，依次是 x1、y1、x2、y2、score 与 5 个关键点的 x/y。
/// 预处理与坐标反算沿用 letterbox，推理由 <see cref="IModelSession"/> 提供，特征向量不进入结果模型。
/// </remarks>
public sealed class ModelFaceDetector : IFaceDetector
{
    /// <summary>模型会话</summary>
    public IModelSession Session { get; }

    /// <summary>最低分数，默认 0.5</summary>
    public Double MinScore { get; set; } = 0.5;

    /// <summary>归一化均值，默认 0</summary>
    public Single Mean { get; set; }

    /// <summary>归一化标准差，默认 255</summary>
    public Single Std { get; set; } = 255;

    /// <summary>以指定会话创建检测器</summary>
    /// <param name="session">模型会话</param>
    /// <exception cref="ArgumentNullException">会话为空时抛出</exception>
    public ModelFaceDetector(IModelSession session) => Session = session ?? throw new ArgumentNullException(nameof(session));

    /// <summary>检测图像中的人脸</summary>
    /// <param name="image">输入图像</param>
    /// <param name="options">人脸选项，覆盖检测器的最低分数</param>
    /// <returns>人脸候选，未做去重</returns>
    /// <exception cref="ArgumentNullException">图像为空时抛出</exception>
    /// <exception cref="InvalidOperationException">会话没有返回输出时抛出</exception>
    public IList<FaceResult> Detect(VisionImage image, FaceOptions options = null)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));

        var (tensor, scale, padX, padY) = Detection.ModelInput.Letterbox(image, Session.InputWidth, Session.InputHeight, Mean, Std);
        var outputs = Session.Run(tensor);
        if (outputs == null || outputs.Count == 0) throw new InvalidOperationException("模型会话没有返回任何输出张量");

        var minScore = options != null && options.MinScore > 0 ? options.MinScore : MinScore;
        var data = outputs[0];
        const Int32 stride = 15;
        var results = new List<FaceResult>();
        for (var offset = 0; offset + stride <= data.Length; offset += stride)
        {
            var score = data[offset + 4];
            if (score < minScore) continue;

            var x1 = (data[offset] - padX) / scale;
            var y1 = (data[offset + 1] - padY) / scale;
            var x2 = (data[offset + 2] - padX) / scale;
            var y2 = (data[offset + 3] - padY) / scale;
            if (x2 <= x1 || y2 <= y1) continue;

            var landmarks = new List<VisionPoint>(5);
            for (var i = 0; i < 5; i++)
            {
                var lx = (data[offset + 5 + i * 2] - padX) / scale;
                var ly = (data[offset + 6 + i * 2] - padY) / scale;
                landmarks.Add(new VisionPoint(Math.Round(lx, 1), Math.Round(ly, 1)));
            }

            results.Add(new FaceResult
            {
                Score = score,
                X = (Int32)Math.Round(x1),
                Y = (Int32)Math.Round(y1),
                Width = (Int32)Math.Round(x2 - x1),
                Height = (Int32)Math.Round(y2 - y1),
                Landmarks = landmarks,
            });
        }

        return results;
    }
}
