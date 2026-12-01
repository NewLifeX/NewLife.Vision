namespace NewLife.Vision.Face;

/// <summary>模型驱动的人脸比对器</summary>
/// <remarks>
/// 用会话提取人脸特征，L2 归一化后取余弦相似度并裁剪到 0~1。
/// 预处理与 <see cref="ModelFaceDetector"/> 一致（letterbox + 均值方差归一化），会话可换成任意后端；
/// 人脸裁剪与对齐由调用方按检测结果完成，库不做业务判定。
/// </remarks>
public sealed class ModelFaceMatcher : IFaceMatcher
{
    #region 属性
    /// <summary>模型会话</summary>
    public IModelSession Session { get; }

    /// <summary>归一化均值，默认 0</summary>
    public Single Mean { get; set; }

    /// <summary>归一化标准差，默认 255</summary>
    public Single Std { get; set; } = 255;

    /// <summary>取第几个输出作为特征，默认 0</summary>
    public Int32 OutputIndex { get; set; }
    #endregion

    #region 构造
    /// <summary>以指定会话创建比对器</summary>
    /// <param name="session">模型会话</param>
    /// <exception cref="ArgumentNullException">会话为空时抛出</exception>
    public ModelFaceMatcher(IModelSession session) => Session = session ?? throw new ArgumentNullException(nameof(session));
    #endregion

    #region 比对
    /// <summary>比较两张人脸图的相似度</summary>
    /// <param name="first">第一张人脸图</param>
    /// <param name="second">第二张人脸图</param>
    /// <returns>相似度，取值 0~1，越大越像</returns>
    /// <exception cref="ArgumentNullException">任一图像为空时抛出</exception>
    /// <exception cref="InvalidOperationException">会话没有返回输出，或两次推理的特征长度不一致时抛出</exception>
    public Double Compare(VisionImage first, VisionImage second)
    {
        if (first == null) throw new ArgumentNullException(nameof(first));
        if (second == null) throw new ArgumentNullException(nameof(second));

        var a = Embedding(first);
        var b = Embedding(second);
        if (a.Length != b.Length) throw new InvalidOperationException("两次推理得到的特征长度不一致");

        var sum = 0.0;
        for (var i = 0; i < a.Length; i++) sum += a[i] * b[i];

        return sum < 0 ? 0 : sum > 1 ? 1 : sum;
    }
    #endregion

    #region 辅助
    private Single[] Embedding(VisionImage image)
    {
        var (tensor, _, _, _) = Detection.ModelInput.Letterbox(image, Session.InputWidth, Session.InputHeight, Mean, Std);
        var outputs = Session.Run(tensor);
        if (outputs == null || outputs.Count == 0) throw new InvalidOperationException("模型会话没有返回任何输出张量");

        var index = OutputIndex > 0 && OutputIndex < outputs.Count ? OutputIndex : 0;
        var source = outputs[index];
        var values = new Single[source.Length];

        var norm = 0.0;
        for (var i = 0; i < source.Length; i++) norm += source[i] * source[i];

        norm = Math.Sqrt(norm);
        if (norm <= 1e-6) return values;

        for (var i = 0; i < source.Length; i++) values[i] = (Single)(source[i] / norm);

        return values;
    }
    #endregion
}
