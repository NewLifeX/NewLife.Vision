namespace NewLife.Vision.Detection.Onnx;

/// <summary>纯托管 ONNX 推理会话</summary>
/// <remarks>
/// 直接解析 ONNX 模型并用内置算子执行，不依赖任何原生库或第三方推理包。
/// 覆盖卷积类模型常见算子（Conv、池化、激活、逐元素、矩阵乘、拼接与形状变换、缩放与切片），
/// 遇到未实现的算子会抛 <see cref="NotSupportedException"/> 并指出节点名，便于判断模型是否可用。
/// </remarks>
public sealed class OnnxSession : IModelSession
{
    private readonly OnnxGraph _graph;

    /// <summary>图名称</summary>
    public String GraphName => _graph.Name;

    /// <summary>模型输入宽度（输入形状的第 4 维）</summary>
    public Int32 InputWidth { get; }

    /// <summary>模型输入高度（输入形状的第 3 维）</summary>
    public Int32 InputHeight { get; }

    /// <summary>模型输入通道数</summary>
    public Int32 InputChannels { get; }

    /// <summary>模型输出数量</summary>
    public Int32 OutputCount => _graph.OutputNames.Count;

    private OnnxSession(OnnxGraph graph)
    {
        _graph = graph;

        var shape = graph.InputShape;
        if (shape.Length == 4)
        {
            InputChannels = shape[1] > 0 ? shape[1] : 3;
            InputHeight = shape[2];
            InputWidth = shape[3];
        }
    }

    /// <summary>从文件加载模型</summary>
    /// <param name="path">ONNX 文件路径</param>
    /// <returns>推理会话</returns>
    /// <exception cref="ArgumentNullException">路径为空时抛出</exception>
    /// <exception cref="FileNotFoundException">文件不存在时抛出</exception>
    /// <exception cref="InvalidDataException">模型不可解析或输入尺寸为动态维时抛出</exception>
    public static OnnxSession Load(String path)
    {
        if (String.IsNullOrEmpty(path)) throw new ArgumentNullException(nameof(path));
        if (!File.Exists(path)) throw new FileNotFoundException("找不到 ONNX 模型文件", path);

        var session = new OnnxSession(OnnxGraph.Parse(File.ReadAllBytes(path)));
        if (session.InputWidth <= 0 || session.InputHeight <= 0) throw new InvalidDataException("模型输入尺寸是动态维，无法直接执行");

        return session;
    }

    /// <summary>从字节加载模型</summary>
    /// <param name="data">模型文件内容</param>
    /// <returns>推理会话</returns>
    /// <exception cref="ArgumentNullException">数据为空时抛出</exception>
    /// <exception cref="InvalidDataException">模型不可解析或输入尺寸为动态维时抛出</exception>
    public static OnnxSession Parse(Byte[] data)
    {
        var session = new OnnxSession(OnnxGraph.Parse(data));
        if (session.InputWidth <= 0 || session.InputHeight <= 0) throw new InvalidDataException("模型输入尺寸是动态维，无法直接执行");

        return session;
    }

    /// <summary>执行一次推理</summary>
    /// <param name="input">按 NCHW 展平的输入张量</param>
    /// <returns>各输出张量的展平数据</returns>
    /// <exception cref="ArgumentNullException">输入为空时抛出</exception>
    /// <exception cref="ArgumentException">输入长度与模型不符时抛出</exception>
    public IList<Single[]> Run(Single[] input)
    {
        if (input == null) throw new ArgumentNullException(nameof(input));

        var expected = InputChannels * InputHeight * InputWidth;
        if (input.Length != expected) throw new ArgumentException($"输入长度 {input.Length} 与模型期望的 {expected} 不一致", nameof(input));

        var tensors = RunTensors(new Dictionary<String, OnnxTensor>(StringComparer.OrdinalIgnoreCase)
        {
            [_graph.InputNames[0]] = new OnnxTensor([1, InputChannels, InputHeight, InputWidth], input),
        });

        var outputs = new List<Single[]>(_graph.OutputNames.Count);
        foreach (var name in _graph.OutputNames)
        {
            if (tensors.TryGetValue(name, out var tensor) && tensor != null) outputs.Add(tensor.Data);
        }

        return outputs;
    }

    /// <summary>按名称执行推理，便于多输入模型与调试（内部可见，公共入口是 Run）</summary>
    /// <param name="inputs">输入张量，键为图输入名</param>
    /// <returns>全部中间结果与输出，键为张量名</returns>
    /// <exception cref="ArgumentNullException">输入为空时抛出</exception>
    /// <exception cref="NotSupportedException">模型含未实现的算子时抛出</exception>
    internal Dictionary<String, OnnxTensor> RunTensors(IDictionary<String, OnnxTensor> inputs)
    {
        if (inputs == null) throw new ArgumentNullException(nameof(inputs));

        var environment = new Dictionary<String, OnnxTensor>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in _graph.Initializers) environment[item.Key] = item.Value;
        foreach (var item in inputs) environment[item.Key] = item.Value;

        foreach (var node in _graph.Nodes)
        {
            var values = new OnnxTensor[node.Inputs.Count];
            for (var i = 0; i < values.Length; i++)
            {
                var name = node.Inputs[i];
                if (name.Length > 0 && environment.TryGetValue(name, out var tensor)) values[i] = tensor;
            }

            OnnxTensor[] outputs;
            try
            {
                outputs = OnnxOps.Execute(node, values);
            }
            catch (NotSupportedException ex)
            {
                var name = node.Name.Length > 0 ? node.Name : node.OpType;
                throw new NotSupportedException($"节点 {name}（{node.OpType}）无法执行：{ex.Message}", ex);
            }

            for (var i = 0; i < outputs.Length && i < node.Outputs.Count; i++)
            {
                if (node.Outputs[i].Length > 0) environment[node.Outputs[i]] = outputs[i];
            }
        }

        return environment;
    }
}
