using System.Net;
using System.Text;
using NewLife.Vision;
using NewLife.Vision.Ocr;
using Xunit;

namespace XUnitTest;

/// <summary>云端视觉识别测试：请求体与响应解析的纯逻辑，以及走本地 HTTP 桩的端到端调用</summary>
public class ChatVisionTests
{
    private static VisionImage Blank(Int32 width = 32, Int32 height = 16)
    {
        var image = VisionImage.Create(width, height, VisionPixelFormat.Gray8);
        for (var y = 0; y < height; y++) image.GetRowSpan(y).Fill(255);
        return image;
    }

    [Fact(DisplayName = "图像编码为 PNG data URL")]
    public void CreatesDataUrl()
    {
        var url = ChatVisionRecognizer.CreateDataUrl(Blank());

        Assert.StartsWith("data:image/png;base64,", url);
        var bytes = Convert.FromBase64String(url.Substring("data:image/png;base64,".Length));
        Assert.True(bytes.Length > 8, "PNG 字节数过少");
    }

    [Fact(DisplayName = "请求体包含模型、提示词与图像地址")]
    public void CreatesPayload()
    {
        var json = ChatVisionRecognizer.CreatePayload("gpt-4o-mini", "识别文字", "data:image/png;base64,AAAA");

        Assert.Contains("\"model\":\"gpt-4o-mini\"", json.Replace(" ", ""));
        Assert.Contains("识别文字", json);
        Assert.Contains("data:image/png;base64,AAAA", json);
        Assert.Contains("image_url", json);
    }

    [Fact(DisplayName = "从标准响应中解析出整段文字")]
    public void ParsesResponse()
    {
        const String json = """{"choices":[{"message":{"role":"assistant","content":"A2-2026\nSN 8F-19"}}]}""";

        var text = ChatVisionRecognizer.ParseResponse(json);

        Assert.Equal("A2-2026\nSN 8F-19", text);
    }

    [Fact(DisplayName = "结构不符的响应返回空字符串而不是崩溃")]
    public void HandlesUnexpectedResponse()
    {
        Assert.Equal("", ChatVisionRecognizer.ParseResponse("{}"));
        Assert.Equal("", ChatVisionRecognizer.ParseResponse("""{"choices":[]}"""));
        Assert.Equal("", ChatVisionRecognizer.ParseResponse("""{"choices":[{"message":{}}]}"""));
    }

    [Fact(DisplayName = "缺少密钥时给出明确异常")]
    public async Task RequiresApiKey()
    {
        var recognizer = new ChatVisionRecognizer(new ChatVisionOptions { Endpoint = "http://127.0.0.1:1/v1/chat/completions" });

        await Assert.ThrowsAsync<InvalidOperationException>(() => recognizer.RecognizeAsync(Blank()));
    }

    [Fact(DisplayName = "通过本地 HTTP 桩完成一次完整调用")]
    public async Task WorksAgainstStubServer()
    {
        var listener = new HttpListener();
        var port = 24000 + new Random().Next(1000);
        var prefix = $"http://127.0.0.1:{port}/";
        listener.Prefixes.Add(prefix);
        try
        {
            listener.Start();
        }
        catch (HttpListenerException)
        {
            // 端口被占用时跳过，避免环境问题导致误报
            return;
        }

        var received = "";
        var server = Task.Run(() =>
        {
            var context = listener.GetContext();
            using var reader = new System.IO.StreamReader(context.Request.InputStream, Encoding.UTF8);
            received = reader.ReadToEnd();

            var body = """{"choices":[{"message":{"content":"HELLO 42"}}]}""";
            var bytes = Encoding.UTF8.GetBytes(body);
            context.Response.ContentType = "application/json";
            context.Response.ContentLength64 = bytes.Length;
            context.Response.OutputStream.Write(bytes, 0, bytes.Length);
            context.Response.Close();
        });

        try
        {
            var options = new ChatVisionOptions
            {
                Endpoint = prefix + "v1/chat/completions",
                ApiKey = "test-key",
                Timeout = 10,
            };
            var result = await new ChatVisionRecognizer(options).RecognizeAsync(Blank());

            await server;

            Assert.Equal("HELLO 42", result.Text);
            Assert.Equal("NewLife.Vision.Chat", result.Provider);
            var region = Assert.Single(result.Regions);
            Assert.Equal(32, region.Width);

            // 密钥走请求头，不会出现在请求体里
            Assert.DoesNotContain("test-key", received);
            Assert.Contains("gpt-4o-mini", received);
            Assert.Contains("data:image/png;base64,", received);
        }
        finally
        {
            listener.Stop();
        }
    }
}
