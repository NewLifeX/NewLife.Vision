namespace NewLife.Vision.Ocr;

/// <summary>云端视觉识别选项</summary>
/// <remarks>面向任意 OpenAI 兼容的 chat/completions 端点，模型名与提示词都可替换。</remarks>
public sealed class ChatVisionOptions
{
    /// <summary>接口地址，默认 OpenAI 官方端点；可换成自建网关或兼容服务</summary>
    public String Endpoint { get; set; } = "https://api.openai.com/v1/chat/completions";

    /// <summary>模型名称，默认 gpt-4o-mini</summary>
    public String Model { get; set; } = "gpt-4o-mini";

    /// <summary>访问密钥，作为 Bearer 令牌发送</summary>
    public String ApiKey { get; set; }

    /// <summary>提示词，默认要求只输出图中文字</summary>
    public String Prompt { get; set; } = "请识别图片中的所有文字，按自然行输出，不要解释、不要加引号。";

    /// <summary>超时秒数，默认 30</summary>
    public Int32 Timeout { get; set; } = 30;

    /// <summary>编码成 PNG 时是否压缩，默认 false（PNG 无损）</summary>
    public Boolean UseJpeg { get; set; }
}
