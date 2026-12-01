namespace NewLife.Vision;

/// <summary>条码格式</summary>
public enum BarcodeFormat
{
    /// <summary>不限格式，用于搜索全部支持的码制</summary>
    All = 0,

    /// <summary>Code 128</summary>
    Code128 = 1,

    /// <summary>Code 39</summary>
    Code39 = 2,

    /// <summary>Code 93</summary>
    Code93 = 3,

    /// <summary>EAN-13</summary>
    Ean13 = 4,

    /// <summary>EAN-8</summary>
    Ean8 = 5,

    /// <summary>UPC-A</summary>
    Upca = 6,

    /// <summary>QR Code</summary>
    QrCode = 7,

    /// <summary>Data Matrix</summary>
    DataMatrix = 8,

    /// <summary>PDF417</summary>
    Pdf417 = 9,

    /// <summary>Aztec</summary>
    Aztec = 10,
}
