using NewLife.Vision;
using NewLife.Vision.Ocr;
using Xunit;

namespace XUnitTest;

[DisplayName("OCR 管线与文本合并")]
public class OcrPipelineTests
{
    [Fact]
    [DisplayName("文字区域按 Y 再按 X 排序")]
    public void SortOrdersByYThenX()
    {
        var regions = new List<TextRegion>
        {
            new() { Text = "C", X = 50, Y = 10 },
            new() { Text = "A", X = 10, Y = 10 },
            new() { Text = "B", X = 10, Y = 40 },
        };

        var sorted = OcrTextMerger.Sort(regions);

        Assert.Equal(new[] { "A", "C", "B" }, sorted.Select(r => r.Text));
        Assert.Equal("C", regions[0].Text);
    }

    [Fact]
    [DisplayName("按纵坐标聚类后逐行合并文本")]
    public void MergeGroupsRows()
    {
        var regions = new List<TextRegion>
        {
            new() { Text = "World", X = 60, Y = 12, Width = 40, Height = 16 },
            new() { Text = "Hello", X = 10, Y = 10, Width = 40, Height = 16 },
            new() { Text = "Second", X = 10, Y = 60, Width = 40, Height = 16 },
        };

        var text = OcrTextMerger.Merge(regions);

        Assert.Equal("Hello World\nSecond", text);
    }

    [Fact]
    [DisplayName("管线按最低置信度过滤并重算整段文本")]
    public async Task PipelineFiltersByMinScore()
    {
        var recognizer = new FakeRecognizer
        {
            Result = new OcrResult
            {
                Text = "原始文本",
                Provider = "fake",
                Regions = new List<TextRegion>
                {
                    new() { Text = "低分", Score = 0.2, X = 10, Y = 10, Width = 20, Height = 10 },
                    new() { Text = "高分", Score = 0.9, X = 10, Y = 40, Width = 20, Height = 10 },
                },
            },
        };
        var pipeline = new OcrPipeline(recognizer);

        var result = await pipeline.RecognizeAsync(VisionImage.Create(64, 64, VisionPixelFormat.Gray8), new OcrOptions { MinScore = 0.5 });

        Assert.Single(result.Regions);
        Assert.Equal("高分", result.Regions[0].Text);
        Assert.Equal("高分", result.Text);
        Assert.Equal("fake", result.Provider);
    }

    [Fact]
    [DisplayName("识别器没有区域时保留引擎整段文本")]
    public async Task PipelineKeepsEngineTextWhenNoRegions()
    {
        var recognizer = new FakeRecognizer
        {
            Result = new OcrResult { Text = "整段文本", Provider = "fake" },
        };
        var pipeline = new OcrPipeline(recognizer);

        var result = await pipeline.RecognizeAsync(VisionImage.Create(8, 8, VisionPixelFormat.Gray8));

        Assert.Empty(result.Regions);
        Assert.Equal("整段文本", result.Text);
    }

    private sealed class FakeRecognizer : ITextRecognizer
    {
        public OcrResult Result { get; set; }

        public Task<OcrResult> RecognizeAsync(VisionImage image, OcrOptions options = null, CancellationToken cancellationToken = default)
            => Task.FromResult(Result);
    }
}
