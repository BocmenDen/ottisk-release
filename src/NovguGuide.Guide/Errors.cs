namespace NovguGuide.Guide;

public class GuideException(int status, string code, string message, Exception? inner = null) : Exception(message, inner)
{
    public int Status { get; } = status;
    public string Code { get; } = code;

    public IDictionary<string, string[]>? Errors { get; init; }
}

public sealed class GuideValidationException : GuideException
{
    public GuideValidationException(string message, IDictionary<string, string[]>? errors = null, int status = 400, string code = "validation_failed")
        : base(status, code, message) => Errors = errors;
}

public sealed class ProviderException : GuideException
{
    public string Provider { get; }

    private ProviderException(int status, string code, string provider, string message, Exception? inner)
        : base(status, code, message, inner) => Provider = provider;

    public static ProviderException Unavailable(string provider, string message, Exception? inner = null) =>
        new(503, "provider_unavailable", provider, message, inner);
    public static ProviderException NotConfigured(string provider, string message) =>
        new(503, "provider_not_configured", provider, message, null);
    public static ProviderException RateLimited(string provider, string message, Exception? inner = null) =>
        new(429, "provider_rate_limited", provider, message, inner);
    public static ProviderException Timeout(string provider, string message, Exception? inner = null) =>
        new(504, "provider_timeout", provider, message, inner);
    public static ProviderException BadResponse(string provider, string message, Exception? inner = null) =>
        new(502, "provider_bad_response", provider, message, inner);
}
