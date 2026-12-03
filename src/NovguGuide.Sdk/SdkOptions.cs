namespace NovguGuide.Sdk;

public sealed class YandexSearchOptions
{

    public string ApiKey { get; set; } = "";

    public string FolderId { get; set; } = "";

    public string BaseUrl { get; set; } = "https://searchapi.api.cloud.yandex.net/v2";

    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(60);
}
