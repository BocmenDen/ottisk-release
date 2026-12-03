using System.Diagnostics;
using System.Text.Json;
using NovguGuide.Guide;
using NovguGuide.Guide.Contracts;
using NovguGuide.Guide.Providers;

namespace NovguGuide.Server;

public static class Problems
{
    public static Task WriteAsync(HttpContext ctx, int status, string code, string detail, IDictionary<string, string[]>? errors)
    {
        if (ctx.Response.HasStarted) return Task.CompletedTask;
        ctx.Response.Clear();
        if (V1.V1Endpoints.IsV1(ctx))
        {

            var (st, c) = V1.V1Endpoints.Code(status, code);
            ctx.Response.StatusCode = st;
            ctx.Response.ContentType = "application/json; charset=utf-8";
            return ctx.Response.WriteAsync(JsonSerializer.Serialize(new ErrorV1 { Code = c, Message = V1Lang.IsEn ? EnglishPass.Error(c, detail) : detail, TraceId = Activity.Current?.Id ?? ctx.TraceIdentifier }, GuideJson.Options));
        }
        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = "application/problem+json; charset=utf-8";
        var body = new Dictionary<string, object?>
        {
            ["type"] = $"https://novguguide.invalid/problems/{code}",
            ["title"] = Title(status),
            ["status"] = status,
            ["detail"] = detail,
            ["code"] = code,
            ["traceId"] = Activity.Current?.Id ?? ctx.TraceIdentifier,
        };
        if (errors is { Count: > 0 }) body["errors"] = errors;
        return ctx.Response.WriteAsync(JsonSerializer.Serialize(body, GuideJson.Options));
    }

    static string Title(int status) => status switch
    {
        400 => "Некорректный запрос",
        413 => "Слишком большой запрос",
        415 => "Неподдерживаемый формат",
        422 => "Запрос не может быть обработан",
        429 => "Слишком много запросов",
        502 => "Ошибка внешнего сервиса",
        503 => "Сервис недоступен",
        504 => "Превышено время ожидания",
        _ => "Ошибка",
    };
}

public sealed class ErrorAndTimeoutMiddleware(RequestDelegate next, GuideOptions options, ILogger<ErrorAndTimeoutMiddleware> log)
{
    public async Task InvokeAsync(HttpContext ctx)
    {
        V1Lang.Begin();
        if (ctx.Connection.RemoteIpAddress is { } ip && System.Net.IPAddress.IsLoopback(ip) && ctx.Request.Headers["X-Raw-Language"] == "1") V1Lang.SetRaw(true);
        V1Lang.Set(ctx.Request.Query["lang"].FirstOrDefault());
        var clientAborted = ctx.RequestAborted;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(clientAborted);

        var seconds = ctx.GetEndpoint()?.Metadata.GetMetadata<V1.LongRequest>()?.Seconds ?? options.Limits.RequestTimeoutSeconds;
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, seconds)));
        ctx.RequestAborted = timeout.Token;
        try
        {
            await next(ctx);
        }
        catch (OperationCanceledException) when (clientAborted.IsCancellationRequested)
        {
            log.LogInformation("Request cancelled by client");
            if (!ctx.Response.HasStarted) ctx.Response.StatusCode = 499;
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            log.LogWarning("Request timeout after {Seconds} s", seconds);
            await Problems.WriteAsync(ctx, 504, "request_timeout", $"Запрос не уложился в {seconds} с.", null);
        }
        catch (ProviderException ex)
        {
            log.LogWarning("Provider error {Code} from {Provider} ({Inner})", ex.Code, ex.Provider, ex.InnerException?.GetType().Name ?? "-");
            await Problems.WriteAsync(ctx, ex.Status, ex.Code, ex.Message, null);
        }
        catch (GuideException ex)
        {
            log.LogInformation("Rejected request {Code}", ex.Code);
            await Problems.WriteAsync(ctx, ex.Status, ex.Code, ex.Message, ex.Errors);
        }
        catch (BadHttpRequestException ex)
        {
            var (code, detail) = ex.StatusCode switch
            {
                413 => ("payload_too_large", "Тело запроса больше допустимого."),
                415 => ("unsupported_media_type", "Неподдерживаемый Content-Type."),
                _ => ("validation_failed", "Тело запроса не является корректным JSON нужной структуры" + JsonPath(ex) + "."),
            };
            log.LogInformation("Bad request {Code}", code);
            await Problems.WriteAsync(ctx, ex.StatusCode is 413 or 415 ? ex.StatusCode : 400, code, detail, null);
        }
        catch (InvalidDataException)
        {

            await Problems.WriteAsync(ctx, 413, "photo_too_large", $"Фото больше {options.Limits.MaxPhotoBytes / 1024 / 1024} МБ.", null);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Unhandled error");
            await Problems.WriteAsync(ctx, 500, "internal_error", "Внутренняя ошибка сервера.", null);
        }
    }

    static string JsonPath(Exception ex)
    {
        for (var e = ex.InnerException; e is not null; e = e.InnerException)
            if (e is JsonException { Path: { Length: > 0 } p }) return $" (поле {p})";
        return "";
    }
}
