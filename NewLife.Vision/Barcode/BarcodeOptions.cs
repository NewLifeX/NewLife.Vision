namespace NewLife.Vision;

/// <summary>条码读取选项</summary>
public sealed class BarcodeOptions
{
    /// <summary>期望的码制集合，默认包含 <see cref="BarcodeFormat.All"/> 表示搜索全部支持的码制</summary>
    public BarcodeFormat[] Formats { get; set; } = [BarcodeFormat.All];

    /// <summary>是否启用更耗时的穷举策略，默认 true</summary>
    public Boolean TryHarder { get; set; } = true;

    /// <summary>是否尝试多角度旋转，默认 true</summary>
    public Boolean TryRotate { get; set; } = true;

    /// <summary>最大结果数，小于等于 0 表示不限</summary>
    public Int32 MaxResults { get; set; }

    /// <summary>是否先定位候选区域再逐区解码，默认 false；大图、小码、多码场景可开启</summary>
    public Boolean LocateFirst { get; set; }

    /// <summary>定位时把邻近黑像素合并成块的膨胀半径（像素），默认 8</summary>
    public Int32 DilationRadius { get; set; } = 8;
}
