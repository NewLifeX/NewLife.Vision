using NewLife.Vision;
using NewLife.Vision.Barcode;
using Xunit;

namespace XUnitTest;

[DisplayName("条码管线")]
public class BarcodePipelineTests
{
    [Fact]
    [DisplayName("相同内容与码制的结果被去重")]
    public void RemovesDuplicates()
    {
        var reader = new FakeReader
        {
            Results = new List<BarcodeResult>
            {
                new() { Text = "A", Format = BarcodeFormat.QrCode },
                new() { Text = "A", Format = BarcodeFormat.QrCode },
                new() { Text = "B", Format = BarcodeFormat.QrCode },
                new() { Text = "A", Format = BarcodeFormat.Code128 },
            },
        };
        var pipeline = new BarcodePipeline(reader);

        var results = pipeline.Read(VisionImage.Create(16, 16, VisionPixelFormat.Gray8));

        Assert.Equal(3, results.Count);
        Assert.Equal(new[] { "A", "B", "A" }, results.Select(r => r.Text));
    }

    [Fact]
    [DisplayName("按最大结果数截断")]
    public void AppliesMaxResults()
    {
        var reader = new FakeReader
        {
            Results = new List<BarcodeResult>
            {
                new() { Text = "A", Format = BarcodeFormat.QrCode },
                new() { Text = "B", Format = BarcodeFormat.QrCode },
                new() { Text = "C", Format = BarcodeFormat.QrCode },
            },
        };
        var pipeline = new BarcodePipeline(reader);

        var results = pipeline.Read(VisionImage.Create(16, 16, VisionPixelFormat.Gray8), new BarcodeOptions { MaxResults = 2 });

        Assert.Equal(2, results.Count);
        Assert.Equal("A", results[0].Text);
        Assert.Equal("B", results[1].Text);
    }

    private sealed class FakeReader : IBarcodeReader
    {
        public IList<BarcodeResult> Results { get; set; }

        public IList<BarcodeResult> Read(VisionImage image, BarcodeOptions options = null) => Results;
    }
}
