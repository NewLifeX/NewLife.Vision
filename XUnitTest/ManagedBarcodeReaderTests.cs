using System.Text.Json;
using NewLife.Vision;
using NewLife.Vision.Barcode;
using Xunit;

namespace XUnitTest;

/// <summary>纯托管条码读取器测试：用 ZXing 生成的静态夹具作为独立基准</summary>
public class ManagedBarcodeReaderTests
{
    private sealed class Fixture
    {
        public String Name { get; set; }
        public String Format { get; set; }
        public String Text { get; set; }
        public Int32 Width { get; set; }
        public Int32 Height { get; set; }
        public String Gray { get; set; }
    }

    private static List<Fixture> LoadFixtures()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "barcode-fixtures.json");
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<List<Fixture>>(json);
    }

    private static VisionImage ToImage(Fixture fixture)
    {
        var data = Convert.FromBase64String(fixture.Gray);
        return new VisionImage(data, 0, fixture.Width, fixture.Height, fixture.Width, VisionPixelFormat.Gray8);
    }

    private static BarcodeFormat ToFormat(String format) => format switch
    {
        "qr" => BarcodeFormat.QrCode,
        "code128" => BarcodeFormat.Code128,
        "code39" => BarcodeFormat.Code39,
        "ean13" => BarcodeFormat.Ean13,
        "ean8" => BarcodeFormat.Ean8,
        "upca" => BarcodeFormat.Upca,
        _ => BarcodeFormat.All,
    };

    [Fact(DisplayName = "纯托管解码器覆盖全部夹具")]
    public void DecodesAllFixtures()
    {
        var reader = new ManagedBarcodeReader();
        var failures = new List<String>();

        foreach (var fixture in LoadFixtures())
        {
            var results = reader.Read(ToImage(fixture));
            var expected = ToFormat(fixture.Format);
            var hit = results.FirstOrDefault(e => e.Format == expected && e.Text == fixture.Text);
            if (hit == null)
            {
                var actual = String.Join(" | ", results.Select(e => $"{e.Format}:{e.Text}"));
                failures.Add($"{fixture.Name} 期望 {expected}:{fixture.Text}，实际 {actual}");
            }
        }

        Assert.True(failures.Count == 0, String.Join("\n", failures));
    }

    [Theory(DisplayName = "夹具旋转 90/180/270 度后仍可解码")]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void DecodesRotatedFixtures(Int32 angle)
    {
        var reader = new ManagedBarcodeReader();
        var failures = new List<String>();

        foreach (var fixture in LoadFixtures())
        {
            var image = ToImage(fixture);
            var rotated = Rotate(image, angle);
            var results = reader.Read(rotated);
            var expected = ToFormat(fixture.Format);
            if (!results.Any(e => e.Format == expected && e.Text == fixture.Text))
                failures.Add($"{fixture.Name} 旋转 {angle} 度后失败");
        }

        Assert.True(failures.Count == 0, String.Join("\n", failures));
    }

    [Fact(DisplayName = "局部损坏的二维码仍可纠正并解码")]
    public void CorrectsDamagedQr()
    {
        var reader = new ManagedBarcodeReader();
        var failures = new List<String>();

        foreach (var fixture in LoadFixtures().Where(e => e.Format == "qr"))
        {
            var image = ToImage(fixture);
            var size = Math.Max(2, image.Width / 60);
            var startX = image.Width / 3 - size / 2;
            var startY = image.Height / 3 - size / 2;
            for (var y = startY; y < startY + size; y++)
            {
                var row = image.GetRowSpan(y);
                for (var x = startX; x < startX + size; x++) row[x] = (Byte)(255 - row[x]);
            }

            var results = reader.Read(image);
            if (!results.Any(e => e.Format == BarcodeFormat.QrCode && e.Text == fixture.Text))
                failures.Add($"{fixture.Name} 局部损坏后解码失败");
        }

        Assert.True(failures.Count == 0, String.Join("\n", failures));
    }

    [Fact(DisplayName = "同图两个二维码都能解出")]
    public void FindsMultipleQrCodes()
    {
        var fixtures = LoadFixtures();
        var first = ToImage(fixtures.First(item => item.Text == "A2-2026-0001"));
        var second = ToImage(fixtures.First(item => item.Text == "HELLO WORLD"));
        var canvas = Compose(first, second, 40);

        var results = new ManagedBarcodeReader().Read(canvas);

        var qr = results.Where(item => item.Format == BarcodeFormat.QrCode).ToList();
        Assert.Equal(2, qr.Count);
        Assert.Contains(qr, item => item.Text == "A2-2026-0001");
        Assert.Contains(qr, item => item.Text == "HELLO WORLD");
        Assert.True(qr[0].X < qr[1].X, "结果按从左到右排列");
    }

    [Fact(DisplayName = "二维码与一维码同图都能解出")]
    public void FindsQrAndOneDimensionalCode()
    {
        var fixtures = LoadFixtures();
        var qr = ToImage(fixtures.First(item => item.Format == "qr"));
        var one = ToImage(fixtures.First(item => item.Format == "code128"));
        var canvas = Compose(qr, one, 30);

        var results = new ManagedBarcodeReader().Read(canvas);

        Assert.Contains(results, item => item.Format == BarcodeFormat.QrCode);
        Assert.Contains(results, item => item.Format == BarcodeFormat.Code128);
    }

    [Fact(DisplayName = "定位优先后仍能找到同图的两个二维码")]
    public void LocatesBeforeDecoding()
    {
        var fixtures = LoadFixtures();
        var first = ToImage(fixtures.First(item => item.Text == "A2-2026-0001"));
        var second = ToImage(fixtures.First(item => item.Text == "HELLO WORLD"));
        var canvas = Compose(first, second, 40);

        var results = new ManagedBarcodeReader().Read(canvas, new BarcodeOptions { LocateFirst = true });

        var qr = results.Where(item => item.Format == BarcodeFormat.QrCode).ToList();
        Assert.Equal(2, qr.Count);
        Assert.All(qr, item =>
        {
            Assert.InRange(item.X, 0, canvas.Width);
            Assert.InRange(item.Y, 0, canvas.Height);
            Assert.True(item.Width > 0 && item.Height > 0, "命中区域应有尺寸");
        });
    }

    [Fact(DisplayName = "空白图开启定位优先后返回空结果")]
    public void ReturnsEmptyWhenNothingFound()
    {
        var image = VisionImage.Create(200, 100, VisionPixelFormat.Gray8);
        for (var y = 0; y < image.Height; y++) image.GetRowSpan(y).Fill(255);

        var results = new ManagedBarcodeReader().Read(image, new BarcodeOptions { LocateFirst = true });

        Assert.Empty(results);
    }

    [Fact(DisplayName = "受损二维码的置信度低于完好二维码")]
    public void ReportsLowerScoreForDamagedCode()
    {
        var fixtures = LoadFixtures();
        var clean = ToImage(fixtures.First(item => item.Format == "qr"));
        var damaged = ToImage(fixtures.First(item => item.Format == "qr"));

        // 涂黑一小块，落在纠错能力内仍可解码
        for (var y = 150; y < 190; y++)
        {
            var row = damaged.GetRowSpan(y);
            for (var x = 150; x < 190; x++) row[x] = 0;
        }

        var reader = new ManagedBarcodeReader();
        var cleanResults = reader.Read(clean);
        var damagedResults = reader.Read(damaged);

        var cleanHit = Assert.Single(cleanResults);
        var damagedHit = Assert.Single(damagedResults);
        Assert.InRange(cleanHit.Score, 0.99, 1.0);
        Assert.True(damagedHit.Score < cleanHit.Score, $"受损 {damagedHit.Score:F3} 不应高于完好 {cleanHit.Score:F3}");
        Assert.True(damagedHit.Score >= 0, "置信度不应为负");
    }

    [Fact(DisplayName = "一维码多条扫描线一致时置信度为满分")]
    public void ReportsScoreForOneDimensionalCode()
    {
        var fixtures = LoadFixtures();
        var image = ToImage(fixtures.First(item => item.Format == "code128"));

        var results = new ManagedBarcodeReader().Read(image, new BarcodeOptions { Formats = [BarcodeFormat.Code128] });

        var hit = Assert.Single(results);
        Assert.Equal(1, hit.Score, 3);
    }

    /// <summary>把两张图并排拼到白底画布上，中间留出间距</summary>
    private static VisionImage Compose(VisionImage left, VisionImage right, Int32 gap)
    {
        var height = Math.Max(left.Height, right.Height) + gap * 2;
        var width = left.Width + right.Width + gap * 3;
        var canvas = VisionImage.Create(width, height, VisionPixelFormat.Gray8);
        for (var y = 0; y < height; y++) canvas.GetRowSpan(y).Fill(255);

        Draw(left, gap, gap);
        Draw(right, gap * 2 + left.Width, gap);
        return canvas;

        void Draw(VisionImage source, Int32 offsetX, Int32 offsetY)
        {
            for (var y = 0; y < source.Height; y++)
            {
                var row = source.GetRowSpan(y);
                var target = canvas.GetRowSpan(offsetY + y);
                for (var x = 0; x < source.Width; x++) target[offsetX + x] = row[x];
            }
        }
    }

    private static VisionImage Rotate(VisionImage image, Int32 angle)
    {
        var width = image.Width;
        var height = image.Height;
        var result = angle == 180
            ? VisionImage.Create(width, height, VisionPixelFormat.Gray8)
            : VisionImage.Create(height, width, VisionPixelFormat.Gray8);

        for (var y = 0; y < height; y++)
        {
            var row = image.GetRowSpan(y);
            for (var x = 0; x < width; x++)
            {
                switch (angle)
                {
                    case 90:
                        result.GetRowSpan(x)[height - 1 - y] = row[x];
                        break;
                    case 180:
                        result.GetRowSpan(height - 1 - y)[width - 1 - x] = row[x];
                        break;
                    default:
                        result.GetRowSpan(width - 1 - x)[y] = row[x];
                        break;
                }
            }
        }

        return result;
    }
}
