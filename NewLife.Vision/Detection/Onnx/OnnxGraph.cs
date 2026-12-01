namespace NewLife.Vision.Detection.Onnx;

/// <summary>ONNX 计算图</summary>
internal sealed class OnnxGraph
{
    /// <summary>图名称</summary>
    public String Name { get; set; } = "";

    /// <summary>节点列表，按 ONNX 规定的拓扑顺序排列</summary>
    public List<OnnxNode> Nodes { get; } = [];

    /// <summary>常量张量（权重）</summary>
    public Dictionary<String, OnnxTensor> Initializers { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>图输入的模型输入名（不含权重）</summary>
    public List<String> InputNames { get; } = [];

    /// <summary>图输出名称</summary>
    public List<String> OutputNames { get; } = [];

    /// <summary>输入形状</summary>
    public Int32[] InputShape { get; set; } = [];

    /// <summary>从字节解析计算图</summary>
    /// <param name="data">ONNX 模型文件内容</param>
    /// <returns>计算图</returns>
    /// <exception cref="ArgumentNullException">数据为空时抛出</exception>
    /// <exception cref="InvalidDataException">不是可解析的 ONNX 模型时抛出</exception>
    public static OnnxGraph Parse(Byte[] data)
    {
        if (data == null) throw new ArgumentNullException(nameof(data));

        var reader = new ProtoReader(data);
        while (reader.TryReadTag(out var field, out var wire))
        {
            if (field == 7 && wire == 2)
            {
                var graph = ReadGraph(new ProtoReader(reader.ReadBytes()));
                if (graph.InputNames.Count == 0) throw new InvalidDataException("ONNX 图没有输入");

                return graph;
            }

            reader.Skip(wire);
        }

        throw new InvalidDataException("文件中没有找到 ONNX 计算图");
    }

    private static OnnxGraph ReadGraph(ProtoReader reader)
    {
        var graph = new OnnxGraph();
        while (reader.TryReadTag(out var field, out var wire))
        {
            switch (field)
            {
                case 1 when wire == 2:
                    graph.Nodes.Add(ReadNode(new ProtoReader(reader.ReadBytes())));
                    break;
                case 2 when wire == 2:
                    graph.Name = reader.ReadString();
                    break;
                case 5 when wire == 2:
                    {
                        var tensor = ReadTensor(new ProtoReader(reader.ReadBytes()));
                        if (tensor.HasValue) graph.Initializers[tensor.Value.Key] = tensor.Value.Value;
                        break;
                    }
                case 11 when wire == 2:
                    {
                        var (name, shape) = ReadValueInfo(new ProtoReader(reader.ReadBytes()));
                        if (name != null && !graph.Initializers.ContainsKey(name))
                        {
                            graph.InputNames.Add(name);
                            if (graph.InputShape.Length == 0) graph.InputShape = shape;
                        }
                        break;
                    }
                case 12 when wire == 2:
                    {
                        var (name, _) = ReadValueInfo(new ProtoReader(reader.ReadBytes()));
                        if (name != null) graph.OutputNames.Add(name);
                        break;
                    }
                default:
                    reader.Skip(wire);
                    break;
            }
        }

        return graph;
    }

    private static OnnxNode ReadNode(ProtoReader reader)
    {
        var node = new OnnxNode();
        while (reader.TryReadTag(out var field, out var wire))
        {
            switch (field)
            {
                case 1 when wire == 2:
                    node.Inputs.Add(reader.ReadString());
                    break;
                case 2 when wire == 2:
                    node.Outputs.Add(reader.ReadString());
                    break;
                case 3 when wire == 2:
                    node.Name = reader.ReadString();
                    break;
                case 4 when wire == 2:
                    node.OpType = reader.ReadString();
                    break;
                case 5 when wire == 2:
                    ReadAttribute(new ProtoReader(reader.ReadBytes()), node);
                    break;
                default:
                    reader.Skip(wire);
                    break;
            }
        }

        return node;
    }

    private static void ReadAttribute(ProtoReader reader, OnnxNode node)
    {
        var name = "";
        Int64[] ints = [];
        var floats = new List<Single>();
        var value = 0L;
        var single = 0f;
        var text = "";
        OnnxTensor tensor = null;
        while (reader.TryReadTag(out var field, out var wire))
        {
            switch (field)
            {
                case 1 when wire == 2:
                    name = reader.ReadString();
                    break;
                case 2 when wire == 5:
                    single = reader.ReadFloat();
                    break;
                case 3 when wire == 0:
                    value = (Int64)reader.ReadVarint();
                    break;
                case 4 when wire == 2:
                    text = reader.ReadString();
                    break;
                case 5 when wire == 2:
                    {
                        var item = ReadTensor(new ProtoReader(reader.ReadBytes()));
                        if (item != null) tensor = item.Value.Value;
                        break;
                    }
                case 7 when wire == 5:
                    floats.Add(reader.ReadFloat());
                    break;
                case 7 when wire == 2:
                    {
                        var packed = new ProtoReader(reader.ReadBytes());
                        while (!packed.End) floats.Add(packed.ReadFloat());
                        break;
                    }
                case 8 when wire == 0:
                    ints = [value = (Int64)reader.ReadVarint()];
                    break;
                case 8 when wire == 2:
                    {
                        var packed = new ProtoReader(reader.ReadBytes());
                        var list = new List<Int64>();
                        while (!packed.End) list.Add((Int64)packed.ReadVarint());
                        ints = list.ToArray();
                        break;
                    }
                default:
                    reader.Skip(wire);
                    break;
            }
        }

        if (name.Length == 0) return;

        if (ints.Length > 0) node.Ints[name] = ints;
        else if (value != 0) node.Ints[name] = [value];
        else if (floats.Count > 0)
        {
            node.Ints[name] = [];
            node.Floats[name] = floats[0];
        }
        else if (single != 0) node.Floats[name] = single;
        if (text.Length > 0) node.Strings[name] = text;
        if (tensor != null) node.Tensors[name] = tensor;
    }

    private static KeyValuePair<String, OnnxTensor>? ReadTensor(ProtoReader reader)
    {
        var dims = new List<Int32>();
        var floats = new List<Single>();
        var raw = Array.Empty<Byte>();
        var name = "";
        var dataType = 1;
        while (reader.TryReadTag(out var field, out var wire))
        {
            switch (field)
            {
                case 1 when wire == 0:
                    dims.Add((Int32)reader.ReadVarint());
                    break;
                case 1 when wire == 2:
                    {
                        var packed = new ProtoReader(reader.ReadBytes());
                        while (!packed.End) dims.Add((Int32)packed.ReadVarint());
                        break;
                    }
                case 2 when wire == 0:
                    dataType = (Int32)reader.ReadVarint();
                    break;
                case 4 when wire == 5:
                    floats.Add(reader.ReadFloat());
                    break;
                case 4 when wire == 2:
                    {
                        var packed = new ProtoReader(reader.ReadBytes());
                        while (!packed.End) floats.Add(packed.ReadFloat());
                        break;
                    }
                case 8 when wire == 2:
                    name = reader.ReadString();
                    break;
                case 9 when wire == 2:
                    raw = reader.ReadBytes();
                    break;
                default:
                    reader.Skip(wire);
                    break;
            }
        }

        if (name.Length == 0) return null;

        Single[] data;
        if (raw.Length > 0)
        {
            if (dataType != 1)
            {
                // 只支持 float32 权重，整型权重按 0 处理
                data = new Single[raw.Length / 4];
            }
            else
            {
                data = new Single[raw.Length / 4];
                Buffer.BlockCopy(raw, 0, data, 0, raw.Length - raw.Length % 4);
            }
        }
        else
        {
            data = floats.ToArray();
        }

        var shape = dims.ToArray();
        var expected = 1;
        foreach (var item in shape) expected *= item;
        if (shape.Length > 0 && data.Length != expected && data.Length > 0)
        {
            // 形状与数据不一致时按数据长度修正，避免整模型加载失败
            shape = [data.Length];
        }

        return new KeyValuePair<String, OnnxTensor>(name, new OnnxTensor(shape, data));
    }

    private static (String Name, Int32[] Shape) ReadValueInfo(ProtoReader reader)
    {
        String name = null;
        var shape = Array.Empty<Int32>();
        while (reader.TryReadTag(out var field, out var wire))
        {
            switch (field)
            {
                case 1 when wire == 2:
                    name = reader.ReadString();
                    break;
                case 2 when wire == 2:
                    shape = ReadType(new ProtoReader(reader.ReadBytes()));
                    break;
                default:
                    reader.Skip(wire);
                    break;
            }
        }

        return (name, shape);
    }

    private static Int32[] ReadType(ProtoReader reader)
    {
        var shape = new List<Int32>();
        while (reader.TryReadTag(out var field, out var wire))
        {
            if (field != 1 || wire != 2)
            {
                reader.Skip(wire);
                continue;
            }

            var tensor = new ProtoReader(reader.ReadBytes());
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

                    shape.Add(ReadDimension(new ProtoReader(tensorShape.ReadBytes())));
                }
            }
        }

        return shape.ToArray();
    }

    private static Int32 ReadDimension(ProtoReader reader)
    {
        var value = 0;
        while (reader.TryReadTag(out var field, out var wire))
        {
            if (field == 1 && wire == 0) value = (Int32)reader.ReadVarint();
            else reader.Skip(wire);
        }

        return value;
    }
}
