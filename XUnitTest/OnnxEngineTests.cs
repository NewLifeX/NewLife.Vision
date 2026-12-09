using NewLife.Imaging.Drawing;
using NewLife.Vision;
using NewLife.Vision.Detection;
using NewLife.Vision.Detection.Onnx;
using Xunit;

namespace XUnitTest;

/// <summary>纯托管 ONNX 推理引擎测试：用程序构造的小模型验证算子数值与整链路接入</summary>
public class OnnxEngineTests
{
    /// <summary>极简 ONNX 构造器：只写测试需要的字段</summary>
    private sealed class Builder
    {
        private readonly List<Byte> _graph = [];
        private readonly List<Byte> _nodes = new();
        private readonly List<Byte> _initializers = new();

        public Builder AddInitializer(String name, Int32[] dims, Single[] data)
        {
            var tensor = new List<Byte>();
            foreach (var dim in dims)
            {
                tensor.Add(0x08);
                WriteVarint(tensor, (UInt64)dim);
            }
            tensor.Add(0x10); // data_type = 1 (float)
            WriteVarint(tensor, 1);

            var raw = new Byte[data.Length * 4];
            Buffer.BlockCopy(data, 0, raw, 0, raw.Length);
            tensor.Add(0x4A); // raw_data = 9
            WriteVarint(tensor, (UInt64)raw.Length);
            tensor.AddRange(raw);

            tensor.Add(0x42); // name = 8
            var nameBytes = System.Text.Encoding.UTF8.GetBytes(name);
            WriteVarint(tensor, (UInt64)nameBytes.Length);
            tensor.AddRange(nameBytes);

            _initializers.Add(0x2A); // GraphProto.initializer = 5
            WriteVarint(_initializers, (UInt64)tensor.Count);
            _initializers.AddRange(tensor);
            return this;
        }

        public Builder AddNode(String opType, String[] inputs, String[] outputs, params (String Name, Int64[] Values)[] ints)
        {
            var node = new List<Byte>();
            foreach (var input in inputs)
            {
                node.Add(0x0A); // input = 1
                var bytes = System.Text.Encoding.UTF8.GetBytes(input);
                WriteVarint(node, (UInt64)bytes.Length);
                node.AddRange(bytes);
            }
            foreach (var output in outputs)
            {
                node.Add(0x12); // output = 2
                var bytes = System.Text.Encoding.UTF8.GetBytes(output);
                WriteVarint(node, (UInt64)bytes.Length);
                node.AddRange(bytes);
            }

            node.Add(0x22); // op_type = 4
            var opBytes = System.Text.Encoding.UTF8.GetBytes(opType);
            WriteVarint(node, (UInt64)opBytes.Length);
            node.AddRange(opBytes);

            foreach (var attribute in ints)
            {
                var attr = new List<Byte>();
                attr.Add(0x0A); // name = 1
                var nameBytes = System.Text.Encoding.UTF8.GetBytes(attribute.Name);
                WriteVarint(attr, (UInt64)nameBytes.Length);
                attr.AddRange(nameBytes);

                var packed = new List<Byte>();
                foreach (var value in attribute.Values) WriteVarint(packed, (UInt64)value);
                attr.Add(0x42); // ints = 8
                WriteVarint(attr, (UInt64)packed.Count);
                attr.AddRange(packed);

                node.Add(0x2A); // attribute = 5
                WriteVarint(node, (UInt64)attr.Count);
                node.AddRange(attr);
            }

            _nodes.Add(0x0A); // GraphProto.node = 1
            WriteVarint(_nodes, (UInt64)node.Count);
            _nodes.AddRange(node);
            return this;
        }

        public Byte[] Build(String inputName, Int32[] inputShape, String outputName)
        {
            _graph.AddRange(_nodes);
            _graph.AddRange(_initializers);

            // GraphProto.name = 2
            _graph.Add(0x12);
            var graphName = System.Text.Encoding.UTF8.GetBytes("test");
            WriteVarint(_graph, (UInt64)graphName.Length);
            _graph.AddRange(graphName);

            // GraphProto.input = 11
            _graph.Add(0x5A);
            var input = BuildValueInfo(inputName, inputShape);
            WriteVarint(_graph, (UInt64)input.Count);
            _graph.AddRange(input);

            // GraphProto.output = 12
            _graph.Add(0x62);
            var output = BuildValueInfo(outputName, [0]);
            WriteVarint(_graph, (UInt64)output.Count);
            _graph.AddRange(output);

            var model = new List<Byte> { 0x3A }; // ModelProto.graph = 7
            WriteVarint(model, (UInt64)_graph.Count);
            model.AddRange(_graph);
            return model.ToArray();
        }

        private static List<Byte> BuildValueInfo(String name, Int32[] shape)
        {
            var info = new List<Byte>();
            info.Add(0x0A); // name = 1
            var nameBytes = System.Text.Encoding.UTF8.GetBytes(name);
            WriteVarint(info, (UInt64)nameBytes.Length);
            info.AddRange(nameBytes);

            var shapeBytes = new List<Byte>();
            foreach (var dim in shape)
            {
                var dimension = new List<Byte> { 0x08 };
                WriteVarint(dimension, (UInt64)dim);

                shapeBytes.Add(0x0A); // TensorShapeProto.dim = 1
                WriteVarint(shapeBytes, (UInt64)dimension.Count);
                shapeBytes.AddRange(dimension);
            }

            var tensor = new List<Byte> { 0x12 }; // Tensor.shape = 2
            WriteVarint(tensor, (UInt64)shapeBytes.Count);
            tensor.AddRange(shapeBytes);

            var type = new List<Byte> { 0x0A }; // TypeProto.tensor_type = 1
            WriteVarint(type, (UInt64)tensor.Count);
            type.AddRange(tensor);

            info.Add(0x12); // type = 2
            WriteVarint(info, (UInt64)type.Count);
            info.AddRange(type);
            return info;
        }

        private static void WriteVarint(List<Byte> target, UInt64 value)
        {
            while (value >= 0x80)
            {
                target.Add((Byte)(value | 0x80));
                value >>= 7;
            }
            target.Add((Byte)value);
        }
    }

    [Fact(DisplayName = "卷积与激活的数值正确")]
    public void ComputesConvAndRelu()
    {
        var model = new Builder()
            .AddInitializer("W", [1, 1, 2, 2], [1, 1, 1, 1])
            .AddNode("Conv", ["input", "W"], ["conv"], ("kernel_shape", [2L, 2L]), ("pads", [0L, 0L, 0L, 0L]))
            .AddNode("Relu", ["conv"], ["out"])
            .Build("input", [1, 1, 3, 3], "out");

        var session = OnnxSession.Parse(model);
        var input = new Single[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 };
        var output = session.Run(input);

        var data = Assert.Single(output);
        Assert.Equal([12f, 16f, 24f, 28f], data);
    }

    [Fact(DisplayName = "最大池化与全局平均池化输出形状正确")]
    public void ComputesPooling()
    {
        var model = new Builder()
            .AddNode("MaxPool", ["input"], ["pooled"], ("kernel_shape", [2L, 2L]), ("strides", [2L, 2L]))
            .AddNode("GlobalAveragePool", ["pooled"], ["out"])
            .Build("input", [1, 1, 4, 4], "out");

        var session = OnnxSession.Parse(model);
        var input = new Single[16];
        for (var i = 0; i < input.Length; i++) input[i] = i;
        var output = session.Run(input);

        var data = Assert.Single(output);
        // 2x2 池化取四个块的最大值：5、7、13、15，其平均 = 10
        Assert.Equal(10f, data[0], 3);
    }

    [Fact(DisplayName = "按通道广播的加法正确")]
    public void BroadcastsChannelAdd()
    {
        var model = new Builder()
            .AddInitializer("B", [2], [10, 20])
            .AddNode("Add", ["input", "B"], ["out"])
            .Build("input", [1, 2, 2, 2], "out");

        var session = OnnxSession.Parse(model);
        var input = new Single[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        var output = session.Run(input);

        var data = Assert.Single(output);
        Assert.Equal([11f, 12f, 13f, 14f, 25f, 26f, 27f, 28f], data);
    }

    [Fact(DisplayName = "packed 整数属性按全部元素解析")]
    public void ReadsPackedIntegerAttribute()
    {
        // kernel_shape 用 proto3 packed 写法编码：外层 tag 0x42 后连续两个 varint，不带元素 tag
        var model = new Builder()
            .AddInitializer("W", [1, 1, 2, 2], [1, 1, 1, 1])
            .AddNode("Conv", ["input", "W"], ["out"], ("kernel_shape", [2L, 2L]))
            .Build("input", [1, 1, 3, 3], "out");

        var session = OnnxSession.Parse(model);
        var data = Assert.Single(session.Run([1, 2, 3, 4, 5, 6, 7, 8, 9]));
        Assert.Equal([12f, 16f, 24f, 28f], data);
    }

    [Fact(DisplayName = "拼接与转置后的形状与数值正确")]
    public void ConcatsAndTransposes()
    {
        var model = new Builder()
            .AddNode("Concat", ["input", "input"], ["cat"], ("axis", [1L]))
            .AddNode("Transpose", ["cat"], ["out"], ("perm", [0L, 2L, 3L, 1L]))
            .Build("input", [1, 1, 2, 2], "out");

        var session = OnnxSession.Parse(model);
        var output = session.Run([1, 2, 3, 4]);

        var data = Assert.Single(output);
        Assert.Equal(8, data.Length);
        // [1,2,2,2] → NCHW→NHWC 后每个位置的通道对依次是 (1,1)
        Assert.Equal([1f, 1f, 2f, 2f, 3f, 3f, 4f, 4f], data);
    }

    [Fact(DisplayName = "未实现的算子抛出不支持异常并带节点名")]
    public void RejectsUnsupportedOperator()
    {
        var model = new Builder()
            .AddNode("NonMaxSuppression", ["input"], ["out"])
            .Build("input", [1, 1, 1, 1], "out");

        var session = OnnxSession.Parse(model);
        var ex = Assert.Throws<NotSupportedException>(() => session.Run([1]));
        Assert.Contains("NonMaxSuppression", ex.Message);
    }

    [Fact(DisplayName = "动态输入形状或缺失文件时给出明确异常")]
    public void RejectsDynamicOrMissing()
    {
        var model = new Builder().AddNode("Relu", ["input"], ["out"]).Build("input", [1, 1, 0, 0], "out");
        Assert.Throws<InvalidDataException>(() => OnnxSession.Parse(model));
        Assert.Throws<FileNotFoundException>(() => OnnxSession.Load(Path.Combine(Path.GetTempPath(), $"none-{Guid.NewGuid():N}.onnx")));
    }

    [Fact(DisplayName = "模型会话接入 YOLO 检测器完成端到端解码")]
    public void DetectsThroughOnnxModel()
    {
        // 3 通道 1x1 卷积，权重全零、只靠偏置输出 5 个通道：cx、cy、w、h、score
        var model = new Builder()
            .AddInitializer("W", [5, 3, 1, 1], new Single[15])
            .AddInitializer("B", [5], [32, 32, 20, 10, 0.8f])
            .AddNode("Conv", ["input", "W", "B"], ["out"], ("kernel_shape", [1L, 1L]))
            .Build("input", [1, 3, 1, 1], "out");

        var path = Path.Combine(Path.GetTempPath(), $"yolo-{Guid.NewGuid():N}.onnx");
        File.WriteAllBytes(path, model);
        try
        {
            var session = OnnxSession.Load(path);
            Assert.Equal(1, session.InputWidth);
            Assert.Equal(1, session.InputHeight);

            var detector = new YoloObjectDetector(session) { DecodeOptions = new YoloOptions { ClassCount = 1, Transposed = true, MinScore = 0.2 } };
            var results = detector.Detect(VisionImage.Create(2, 2, VisionPixelFormat.Rgb24));

            var hit = Assert.Single(results);
            Assert.Equal(0.8, hit.Score, 3);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
