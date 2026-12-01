using System.Diagnostics;
using System.Net.Http;
using System.Text;
using NewLife.Imaging.Codecs;
using NewLife.Serialization;

namespace NewLife.Vision.Ocr;

/// <summary>云端视觉识别器</summary>
/// <remarks>
/// 把图像编码成 data URL 后发到任意 OpenAI 兼容的 chat/completions 端点，由视觉大模型给出整段文字。
/// 核心包不引入任何大模型客户端依赖，只用标准 <see cref="HttpClient"/>；
/// 模型没有坐标能力，因此只返回整图级别的文字区域，需要逐行坐标时配合本地识别器使用。
/// </remarks>
public sealed class ChatVisionRecognizer : ITextRecognizer
{
    private static readonly HttpClient _client = new();

    /// <summary>引擎名称</summary>
    public String ProviderName => "NewLife.Vision.Chat";

    /// <summary>接口选项</summary>
    public ChatVisionOptions Options { get; }

    /// <summary>以指定选项创建识别器</summary>
    /// <param name="options">接口选项，为空时使用默认端点与模型</param>
    public ChatVisionRecognizer(ChatVisionOptions options = null) => Options = options ?? new ChatVisionOptions();

    /// <summary>识别图像中的文字</summary>
    /// <param name="image">待识别图像</param>
    /// <param name="options">识别选项，语言与置信度对云端模型无效</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>识别结果，文本为模型的整段输出</returns>
    /// <exception cref="ArgumentNullException">图像为空时抛出</exception>
    /// <exception cref="InvalidOperationException">未配置密钥或接口返回无法解析时抛出</exception>
    public async Task<OcrResult> RecognizeAsync(VisionImage image, OcrOptions options = null, CancellationToken cancellationToken = default)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));
        if (String.IsNullOrEmpty(Options.ApiKey)) throw new InvalidOperationException("未配置 ApiKey，无法调用云端视觉接口");

        var watch = Stopwatch.StartNew();
        var imageUrl = CreateDataUrl(image, Options.UseJpeg);
        var payload = CreatePayload(Options.Model, Options.Prompt, imageUrl);

        var text = await SendAsync(payload, cancellationToken).ConfigureAwait(false);
        watch.Stop();

        var regions = new List<TextRegion>();
        if (!String.IsNullOrEmpty(text))
        {
            regions.Add(new TextRegion
            {
                Text = text,
                Score = 1,
                X = 0,
                Y = 0,
                Width = image.Width,
                Height = image.Height,
            });
        }

        return new OcrResult
        {
            Text = text ?? "",
            Regions = regions,
            Elapsed = watch.Elapsed,
            Provider = ProviderName,
        };
    }

    /// <summary>把图像编码成 data URL</summary>
    /// <param name="image">视觉图像</param>
    /// <param name="useJpeg">是否用 JPEG 压缩，默认 PNG</param>
    /// <returns>形如 data:image/png;base64,... 的地址</returns>
    public static String CreateDataUrl(VisionImage image, Boolean useJpeg = false)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));

        var format = useJpeg ? "jpg" : "png";
        var bytes = ImageCodecs.Encode(image.ToImageFrame(), format, null);
        return $"data:image/{(useJpeg ? "jpeg" : "png")};base64,{Convert.ToBase64String(bytes)}";
    }

    /// <summary>构造 chat/completions 请求体</summary>
    /// <param name="model">模型名称</param>
    /// <param name="prompt">提示词</param>
    /// <param name="imageUrl">图像 data URL</param>
    /// <returns>JSON 请求体</returns>
    /// <exception cref="ArgumentNullException">模型或图像地址为空时抛出</exception>
    public static String CreatePayload(String model, String prompt, String imageUrl)
    {
        if (String.IsNullOrEmpty(model)) throw new ArgumentNullException(nameof(model));
        if (String.IsNullOrEmpty(imageUrl)) throw new ArgumentNullException(nameof(imageUrl));

        var body = new Dictionary<String, Object>
        {
            ["model"] = model,
            ["messages"] = new Object[]
            {
                new Dictionary<String, Object>
                {
                    ["role"] = "user",
                    ["content"] = new Object[]
                    {
                        new Dictionary<String, Object> { ["type"] = "text", ["text"] = prompt ?? "" },
                        new Dictionary<String, Object>
                        {
                            ["type"] = "image_url",
                            ["image_url"] = new Dictionary<String, Object> { ["url"] = imageUrl },
                        },
                    },
                },
            },
        };

        return JsonWriter.ToJson(body, new JsonOptions { WriteIndented = false });
    }

    /// <summary>从响应 JSON 中取出整段文字</summary>
    /// <param name="json">接口响应</param>
    /// <returns>模型输出的文字；结构不符时返回空字符串</returns>
    /// <exception cref="ArgumentNullException">响应为空时抛出</exception>
    public static String ParseResponse(String json)
    {
        if (json == null) throw new ArgumentNullException(nameof(json));

        var root = JsonParser.Decode(json);
        if (root == null || !root.TryGetValue("choices", out var choices)) return "";
        if (choices is not IList<Object> list || list.Count == 0) return "";
        if (list[0] is not IDictionary<String, Object> choice) return "";
        if (!choice.TryGetValue("message", out var message) || message is not IDictionary<String, Object> content) return "";
        if (!content.TryGetValue("content", out var text)) return "";

        return text as String ?? text?.ToString() ?? "";
    }

    private async Task<String> SendAsync(String payload, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Options.Endpoint);
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + Options.ApiKey);
        request.Content = new StringContent(payload, Encoding.UTF8, "application/json");

        using var timeout = Options.Timeout > 0 ? new CancellationTokenSource(TimeSpan.FromSeconds(Options.Timeout)) : null;
        using var linked = timeout == null ? null : CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        var token = linked?.Token ?? cancellationToken;

        using var response = await _client.SendAsync(request, token).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"云端视觉接口返回 {(Int32)response.StatusCode}：{Truncate(body)}");

        return ParseResponse(body).Trim();
    }

    private static String Truncate(String value)
    {
        if (String.IsNullOrEmpty(value)) return "";
        return value.Length <= 200 ? value : value.Substring(0, 200) + "...";
    }
}
