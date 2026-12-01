namespace NewLife.Vision.Detection;

/// <summary>ONNX 模型元数据</summary>
/// <remarks>
/// 只解析 ModelProto 里的图名与第一个输入张量的形状，不执行推理。
/// 有了输入尺寸，调用方就能按模型要求准备 letterbox 与张量布局；推理仍由 <see cref="IModelSession"/> 提供。
/// </remarks>
public sealed class OnnxModelInfo
{
    /// <summary>图名称</summary>
    public String GraphName { get; set; } = "";

    /// <summary>第一个输入的名称</summary>
    public String InputName { get; set; } = "";

    /// <summary>第一个输入的形状，动态维用 0 表示</summary>
    public Int32[] InputShape { get; set; } = [];

    /// <summary>输入宽度（NCHW 的第 4 维），无法解析时为 0</summary>
    public Int32 InputWidth => InputShape.Length == 4 ? InputShape[3] : 0;

    /// <summary>输入高度（NCHW 的第 3 维），无法解析时为 0</summary>
    public Int32 InputHeight => InputShape.Length == 4 ? InputShape[2] : 0;

    /// <summary>输入尺寸是否为动态维</summary>
    public Boolean IsDynamic => InputWidth <= 0 || InputHeight <= 0;

    /// <summary>从文件解析模型元数据</summary>
    /// <param name="path">ONNX 文件路径</param>
    /// <returns>模型元数据</returns>
    /// <exception cref="ArgumentNullException">路径为空时抛出</exception>
    /// <exception cref="FileNotFoundException">文件不存在时抛出</exception>
    /// <exception cref="InvalidDataException">不是可解析的 ONNX 模型时抛出</exception>
    public static OnnxModelInfo Load(String path)
    {
        if (String.IsNullOrEmpty(path)) throw new ArgumentNullException(nameof(path));
        if (!File.Exists(path)) throw new FileNotFoundException("找不到 ONNX 模型文件", path);

        return Parse(File.ReadAllBytes(path));
    }

    /// <summary>从字节解析模型元数据</summary>
    /// <param name="data">模型文件内容</param>
    /// <returns>模型元数据</returns>
    /// <exception cref="ArgumentNullException">数据为空时抛出</exception>
    /// <exception cref="InvalidDataException">不是可解析的 ONNX 模型时抛出</exception>
    public static OnnxModelInfo Parse(Byte[] data)
    {
        if (data == null) throw new ArgumentNullException(nameof(data));

        var info = new OnnxModelInfo();
        var reader = new ProtoReader(data);
        var found = false;
        while (reader.TryReadTag(out var field, out var wire))
        {
            if (field == 7 && wire == 2)
            {
                // ModelProto.graph
                var graph = new ProtoReader(reader.ReadBytes());
                found = ParseGraph(graph, info);
                break;
            }

            reader.Skip(wire);
        }

        if (!found) throw new InvalidDataException("文件中没有找到 ONNX 图定义");

        return info;
    }

    private static Boolean ParseGraph(ProtoReader graph, OnnxModelInfo info)
    {
        var found = false;
        while (graph.TryReadTag(out var field, out var wire))
        {
            switch (field)
            {
                case 2 when wire == 2:
                    info.GraphName = System.Text.Encoding.UTF8.GetString(graph.ReadBytes());
                    break;
                case 11 when wire == 2:
                    if (!found) found = ParseInput(new ProtoReader(graph.ReadBytes()), info);
                    else graph.Skip(wire);
                    break;
                default:
                    graph.Skip(wire);
                    break;
            }
        }

        return found;
    }

    private static Boolean ParseInput(ProtoReader input, OnnxModelInfo info)
    {
        var hasShape = false;
        while (input.TryReadTag(out var field, out var wire))
        {
            switch (field)
            {
                case 1 when wire == 2:
                    info.InputName = System.Text.Encoding.UTF8.GetString(input.ReadBytes());
                    break;
                case 2 when wire == 2:
                    hasShape = ParseType(new ProtoReader(input.ReadBytes()), info);
                    break;
                default:
                    input.Skip(wire);
                    break;
            }
        }

        return hasShape;
    }

    private static Boolean ParseType(ProtoReader type, OnnxModelInfo info)
    {
        var shape = new List<Int32>();
        var hasShape = false;
        while (type.TryReadTag(out var field, out var wire))
        {
            // TypeProto.tensor_type → Tensor.shape → 各维度
            if (field != 1 || wire != 2)
            {
                type.Skip(wire);
                continue;
            }

            var tensor = new ProtoReader(type.ReadBytes());
            while (tensor.TryReadTag(out var tensorField, out var tensorWire))
            {
                if (tensorField != 2 || tensorWire != 2)
                {
                    tensor.Skip(tensorWire);
                    continue;
                }

                var tensorShape = new ProtoReader(tensor.ReadBytes());
                while (tensorShape.TryReadTag(out var dimField, out var dimWire))
                {
                    if (dimField != 1 || dimWire != 2)
                    {
                        tensorShape.Skip(dimWire);
                        continue;
                    }

                    shape.Add(ParseDimension(new ProtoReader(tensorShape.ReadBytes())));
                }
                hasShape = true;
            }
        }

        if (hasShape) info.InputShape = shape.ToArray();
        return hasShape;
    }

    private static Int32 ParseDimension(ProtoReader dimension)
    {
        var value = 0;
        while (dimension.TryReadTag(out var field, out var wire))
        {
            // Dimension.dim_value；dim_param（动态维）留 0
            if (field == 1 && wire == 0) value = (Int32)dimension.ReadVarint();
            else dimension.Skip(wire);
        }

        return value;
    }

    /// <summary>极简 protobuf 读取器，只覆盖 ONNX 元数据需要的线型</summary>
    private struct ProtoReader
    {
        private readonly Byte[] _data;
        private Int32 _offset;

        public ProtoReader(Byte[] data)
        {
            _data = data;
            _offset = 0;
        }

        public Boolean TryReadTag(out Int32 field, out Int32 wire)
        {
            field = 0;
            wire = 0;
            if (_offset >= _data.Length) return false;

            var tag = ReadVarint();
            field = (Int32)(tag >> 3);
            wire = (Int32)(tag & 0x7);

            return field > 0;
        }

        public UInt64 ReadVarint()
        {
            UInt64 result = 0;
            var shift = 0;
            while (_offset < _data.Length)
            {
                var b = _data[_offset++];
                result |= (UInt64)(b & 0x7F) << shift;
                if ((b & 0x80) == 0) break;

                shift += 7;
            }

            return result;
        }

        public Byte[] ReadBytes()
        {
            var length = (Int32)ReadVarint();
            if (length <= 0 || _offset + length > _data.Length) return [];

            var result = new Byte[length];
            Array.Copy(_data, _offset, result, 0, length);
            _offset += length;
            return result;
        }

        public void Skip(Int32 wire)
        {
            switch (wire)
            {
                case 0:
                    ReadVarint();
                    break;
                case 1:
                    _offset += 8;
                    break;
                case 2:
                    _offset += (Int32)ReadVarint();
                    break;
                case 5:
                    _offset += 4;
                    break;
                default:
                    _offset = _data.Length;
                    break;
            }
        }
    }
}
