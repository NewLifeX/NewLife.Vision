namespace NewLife.Vision.Detection.Onnx;

/// <summary>ONNX 节点</summary>
internal sealed class OnnxNode
{
    /// <summary>算子类型，如 Conv、Relu</summary>
    public String OpType { get; set; } = "";

    /// <summary>节点名称</summary>
    public String Name { get; set; } = "";

    /// <summary>输入名称</summary>
    public List<String> Inputs { get; } = [];

    /// <summary>输出名称</summary>
    public List<String> Outputs { get; } = [];

    /// <summary>整数属性</summary>
    public Dictionary<String, Int64[]> Ints { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>浮点属性</summary>
    public Dictionary<String, Single> Floats { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>字符串属性</summary>
    public Dictionary<String, String> Strings { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>张量属性（如 Constant 的值）</summary>
    public Dictionary<String, OnnxTensor> Tensors { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>取第一个整数属性，缺省返回默认值</summary>
    public Int32 GetInt32(String name, Int32 defaultValue = 0) => Ints.TryGetValue(name, out var values) && values.Length > 0 ? (Int32)values[0] : defaultValue;

    /// <summary>取整数数组属性</summary>
    public Int32[] GetInts(String name, Int32[] defaultValue = null)
    {
        if (!Ints.TryGetValue(name, out var values)) return defaultValue ?? [];

        var result = new Int32[values.Length];
        for (var i = 0; i < values.Length; i++) result[i] = (Int32)values[i];
        return result;
    }

    /// <summary>取浮点属性</summary>
    public Single GetFloat(String name, Single defaultValue = 0) => Floats.TryGetValue(name, out var value) ? value : defaultValue;

    /// <summary>取字符串属性</summary>
    public String GetString(String name, String defaultValue = "") => Strings.TryGetValue(name, out var value) ? value : defaultValue;

    /// <summary>取张量属性</summary>
    public OnnxTensor GetTensor(String name) => Tensors.TryGetValue(name, out var value) ? value : null;
}
