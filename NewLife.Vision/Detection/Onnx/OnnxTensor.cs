namespace NewLife.Vision.Detection.Onnx;

/// <summary>ONNX 张量：形状 + 行优先浮点数据</summary>
internal sealed class OnnxTensor
{
    /// <summary>形状</summary>
    public Int32[] Dims { get; }

    /// <summary>行优先数据</summary>
    public Single[] Data { get; }

    /// <summary>元素个数</summary>
    public Int32 Length => Data.Length;

    /// <summary>以形状与数据创建张量</summary>
    public OnnxTensor(Int32[] dims, Single[] data)
    {
        Dims = dims ?? [];
        Data = data ?? [];

        var count = 1;
        foreach (var item in Dims) count *= item;
        if (Dims.Length > 0 && count != Data.Length) throw new ArgumentException($"张量形状 {String.Join("x", Dims)} 与数据长度 {Data.Length} 不匹配");
    }

    /// <summary>以标量创建张量</summary>
    public static OnnxTensor Scalar(Single value) => new([1], [value]);

    /// <summary>以全零张量创建</summary>
    public static OnnxTensor Zeros(Int32[] dims)
    {
        var count = 1;
        foreach (var item in dims) count *= item;

        return new OnnxTensor(dims, new Single[count]);
    }

    /// <summary>按新形状返回同一份数据（元素数必须一致）</summary>
    public OnnxTensor Reshape(Int32[] dims) => new(dims, Data);

    /// <summary>返回可读描述</summary>
    public override String ToString() => $"[{String.Join(",", Dims)}]";
}
