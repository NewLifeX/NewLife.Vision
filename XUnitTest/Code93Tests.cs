using NewLife.Vision;
using NewLife.Vision.Barcode;
using Xunit;

namespace XUnitTest;

/// <summary>Code93 解码测试：测试内自带编码器生成夹具</summary>
public class Code93Tests
{
    private const String Alphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ-. $/+%abcd*";

    private static readonly Int32[] Patterns =
    [
        0x114, 0x148, 0x144, 0x142, 0x128, 0x124, 0x122, 0x150, 0x112, 0x10A,
        0x1A8, 0x1A4, 0x1A2, 0x194, 0x192, 0x18A, 0x168, 0x164, 0x162, 0x134,
        0x11A, 0x158, 0x14C, 0x146, 0x12C, 0x116, 0x1B4, 0x1B2, 0x1AC, 0x1A6,
        0x196, 0x19A, 0x16C, 0x166, 0x136, 0x13A,
        0x12E, 0x1D4, 0x1D2, 0x1CA, 0x16E, 0x176, 0x1AE,
        0x126, 0x1DA, 0x1D6, 0x132, 0x15E,
    ];

    /// <summary>把文本转成 Code93 字符序列，小写字母用 (+) 移位符表示</summary>
    private static List<Char> ToSymbols(String text)
    {
        var data = new List<Char>();
        foreach (var ch in text)
        {
            if (ch >= 'a' && ch <= 'z')
            {
                data.Add('d');
                data.Add((Char)(ch - 32));
            }
            else
            {
                Assert.True(Alphabet.IndexOf(ch) >= 0 && Alphabet.IndexOf(ch) < 47, $"字符 {ch} 不在 Code93 基本字符集内");
                data.Add(ch);
            }
        }

        var checkC = CheckChar(data, 20);
        var withC = new List<Char>(data) { checkC };
        var checkK = CheckChar(withC, 15);

        var symbols = new List<Char> { '*' };
        symbols.AddRange(data);
        symbols.Add(checkC);
        symbols.Add(checkK);
        symbols.Add('*');
        return symbols;
    }

    private static Char CheckChar(List<Char> data, Int32 maxWeight)
    {
        var sum = 0;
        var weight = 1;
        for (var i = data.Count - 1; i >= 0 && weight <= maxWeight; i--, weight++) sum += Alphabet.IndexOf(data[i]) * weight;

        return Alphabet[sum % 47];
    }

    private static VisionImage Render(String text, Int32 scale = 3, Int32 height = 48)
    {
        var symbols = ToSymbols(text);
        const Int32 quiet = 12;
        var width = (symbols.Count * 9 + quiet * 2) * scale;
        var image = VisionImage.Create(width, height, VisionPixelFormat.Gray8);
        for (var y = 0; y < height; y++) image.GetRowSpan(y).Fill(255);

        var left = quiet * scale;
        foreach (var symbol in symbols)
        {
            var bits = Patterns[Alphabet.IndexOf(symbol)];
            for (var i = 8; i >= 0; i--)
            {
                if ((bits >> i & 1) != 0)
                {
                    for (var y = 0; y < height; y++)
                    {
                        var row = image.GetRowSpan(y);
                        for (var k = 0; k < scale; k++) row[left + k] = 0;
                    }
                }
                left += scale;
            }
        }

        return image;
    }

    [Fact(DisplayName = "解码 Code93 基本字符集文本")]
    public void DecodesPlainText()
    {
        var image = Render("A2-2026");

        var results = new ManagedBarcodeReader().Read(image, new BarcodeOptions { Formats = [BarcodeFormat.Code93] });

        var hit = Assert.Single(results);
        Assert.Equal(BarcodeFormat.Code93, hit.Format);
        Assert.Equal("A2-2026", hit.Text);
        Assert.True(hit.Score > 0.99, $"多条扫描线一致时置信度应为满分，实际 {hit.Score:F3}");
    }

    [Fact(DisplayName = "解码带移位符的小写文本")]
    public void DecodesShiftedLowercase()
    {
        var image = Render("abc1");

        var results = new ManagedBarcodeReader().Read(image, new BarcodeOptions { Formats = [BarcodeFormat.Code93] });

        var hit = Assert.Single(results);
        Assert.Equal("abc1", hit.Text);
    }

    [Fact(DisplayName = "校验符被破坏时不返回结果")]
    public void RejectsBrokenChecksum()
    {
        var image = Render("TEST-01");
        // 全高篡改一个模块，游程结构被破坏且 C/K 校验对不上
        var column = image.Width / 2;
        for (var y = 0; y < image.Height; y++)
        {
            var row = image.GetRowSpan(y);
            row[column] = row[column] == 0 ? (Byte)255 : (Byte)0;
        }

        var results = new ManagedBarcodeReader().Read(image, new BarcodeOptions { Formats = [BarcodeFormat.Code93] });

        Assert.Empty(results);
    }

    [Fact(DisplayName = "只勾选其他码制时不误判 Code93")]
    public void RespectsFormatFilter()
    {
        var image = Render("A2-2026");

        var results = new ManagedBarcodeReader().Read(image, new BarcodeOptions { Formats = [BarcodeFormat.Code128, BarcodeFormat.Code39] });

        Assert.Empty(results);
    }

    [Fact(DisplayName = "Code93 转置 90 度后仍可解码")]
    public void DecodesTransposed()
    {
        var image = Render("LINE-9");
        var rotated = VisionImage.Create(image.Height, image.Width, VisionPixelFormat.Gray8);
        for (var y = 0; y < image.Height; y++)
        {
            var row = image.GetRowSpan(y);
            for (var x = 0; x < image.Width; x++) rotated.GetRowSpan(x)[image.Height - 1 - y] = row[x];
        }

        var results = new ManagedBarcodeReader().Read(rotated, new BarcodeOptions { Formats = [BarcodeFormat.Code93] });

        var hit = Assert.Single(results);
        Assert.Equal("LINE-9", hit.Text);
    }
}
