using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Lagoon.Services;

/// <summary>
/// "Свой ИИ" — a chat over any OpenAI-compatible API the user points it at.
/// Base URL, key and model are entered by the user in Settings ("ИИ-агенты") and
/// kept only on this PC; the key is stored encrypted (DPAPI) and sent only to the
/// configured endpoint, in the Authorization header, and never written to logs.
/// </summary>
public static class CustomAi
{
    public sealed record ChatMessage(string Role, string Content);

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(120) };

    /// <summary>One reply for the whole conversation so far (history first, newest last).</summary>
    public static async Task<string> AskAsync(IReadOnlyList<ChatMessage> history, string baseUrl, string apiKey, string model, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(model))
            throw new InvalidOperationException(L.T("Заполните Base URL, ключ API и модель в Настройках — раздел «ИИ-агенты»"));
        Log.Hide(apiKey);

        var endpoint = NormalizeEndpoint(baseUrl);

        var messages = new List<object>
        {
            new
            {
                role = "system",
                content = "Ты — полезный ассистент. Отвечай на русском, если собеседник пишет по-русски."
            }
        };
        foreach (var m in history) messages.Add(new { role = m.Role, content = m.Content });

        var payload = new
        {
            model = model.Trim(),
            messages,
            temperature = 0.7,
            max_tokens = 2048
        };
        var json = JsonSerializer.Serialize(payload);

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
        request.Content = new StringContent(json, Encoding.UTF8, "application/json");

        string body;
        try
        {
            using var response = await Http.SendAsync(request, ct);
            body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException(FriendlyError(response.StatusCode, body));
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new HttpRequestException(L.T("Сервер долго не отвечает — попробуйте ещё раз"));
        }
        catch (HttpRequestException) { throw; }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new HttpRequestException(L.T("Нет соединения с сервером — проверьте интернет и Base URL"));
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            var text = doc.RootElement
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content").GetString();
            if (string.IsNullOrWhiteSpace(text)) throw new HttpRequestException(L.T("Сервер вернул пустой ответ"));
            return text.Trim();
        }
        catch (HttpRequestException) { throw; }
        catch (Exception)
        {
            throw new HttpRequestException(L.T("Сервер вернул непонятный ответ"));
        }
    }

    /// <summary>Lagoon AI: the island's built-in assistant (GPT-6.2 Sol) through the Lagoon server.
    /// No key on the user's PC — the key lives only on the server, which also forces the model
    /// and system prompt and enforces the shared daily limit.</summary>
    public const string LagoonAiUrl = "https://chart-female-figure-eating.trycloudflare.com/v1";

    public static async Task<string> AskLagoonAsync(IReadOnlyList<ChatMessage> history, CancellationToken ct = default)
    {
        var messages = history.Select(m => new { role = m.Role, content = m.Content }).ToList();
        var json = JsonSerializer.Serialize(new { messages });
        using var request = new HttpRequestMessage(HttpMethod.Post, NormalizeEndpoint(LagoonAiUrl));
        request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        string body;
        try
        {
            using var response = await Http.SendAsync(request, ct);
            body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException(ServerError(body) ?? FriendlyError(response.StatusCode, body));
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new HttpRequestException(L.T("Сервер долго не отвечает — попробуйте ещё раз"));
        }
        catch (HttpRequestException) { throw; }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new HttpRequestException(L.T("Нет соединения с сервером Lagoon AI — проверьте интернет"));
        }
        try
        {
            using var doc = JsonDocument.Parse(body);
            var text = doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString();
            if (string.IsNullOrWhiteSpace(text)) throw new HttpRequestException(L.T("Сервер вернул пустой ответ"));
            return text.Trim();
        }
        catch (HttpRequestException) { throw; }
        catch (Exception) { throw new HttpRequestException(L.T("Сервер вернул непонятный ответ")); }
    }

    /// <summary>The friendly error text our own server sends, if any.</summary>
    public static string? ServerError(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var msg = doc.RootElement.GetProperty("error").GetProperty("message").GetString();
            return string.IsNullOrWhiteSpace(msg) ? null : L.T(msg);
        }
        catch { return null; }
    }

    /// <summary>Turn whatever the user pasted into the /chat/completions URL: trims the input, drops a trailing slash, and adds the path unless it is already there.</summary>
    public static string NormalizeEndpoint(string baseUrl)
    {
        var url = baseUrl.Trim().TrimEnd('/');
        if (url.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)) return url;
        return url + "/chat/completions";
    }

    private static string FriendlyError(HttpStatusCode status, string body)
    {
        if ((int)status == 401) return L.T("Ключ не подошёл — проверьте его в Настройках (раздел «ИИ-агенты»)");
        if ((int)status == 404) return L.T("Сервер не нашёл такой адрес или модель — проверьте Base URL и модель в Настройках");
        if ((int)status == 429) return L.T("Слишком много запросов — подождите немного и попробуйте снова");
        if ((int)status >= 500) return L.T("Сервер сейчас недоступен — попробуйте позже");
        var detail = "";
        try
        {
            using var doc = JsonDocument.Parse(body);
            detail = doc.RootElement.GetProperty("error").GetProperty("message").GetString() ?? "";
        }
        catch { /* the body is not the error json we expected */ }
        return L.T("Сервер ответил ошибкой ") + (int)status + (detail.Length > 0 ? ": " + detail : "");
    }
}
