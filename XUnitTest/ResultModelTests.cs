using NewLife.Vision;
using Xunit;

namespace XUnitTest;

[DisplayName("识别结果模型默认值")]
public class ResultModelTests
{
    [Fact]
    [DisplayName("文字区域默认文本为空且坐标为零")]
    public void TextRegionDefaults()
    {
        var region = new TextRegion();

        Assert.Equal("", region.Text);
        Assert.Equal(0, region.Score);
        Assert.Equal(0, region.X);
        Assert.Equal(0, region.Y);
        Assert.Equal(0, region.Width);
        Assert.Equal(0, region.Height);
        Assert.Equal(0, region.Angle);
    }

    [Fact]
    [DisplayName("识别结果初始化非空集合且条码默认格式为不限")]
    public void ResultCollectionsAreInitialized()
    {
        var ocr = new OcrResult();
        var vision = new VisionResult();
        var barcode = new BarcodeResult();

        Assert.NotNull(ocr.Regions);
        Assert.Empty(ocr.Regions);
        Assert.NotNull(vision.Regions);
        Assert.NotNull(vision.Barcodes);
        Assert.Equal("", ocr.Text);
        Assert.Equal("", ocr.Provider);
        Assert.Equal(1, barcode.Score);
        Assert.Equal(BarcodeFormat.All, barcode.Format);
    }
}
