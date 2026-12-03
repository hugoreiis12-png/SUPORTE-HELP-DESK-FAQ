using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace Comprove.HelpDesk.Api.Auth;

public sealed record BubbleIdentity(string UserId, string? Name, string? Email, string? Phone, bool IsAdmin);

// A identidade vem do "Created By", que só o servidor do Bubble preenche; nada enviado pela página é confiado.
public sealed partial class BubbleIdentityClient(HttpClient http, IOptions<BubbleSessionOptions> options, TimeProvider time)
{
    private readonly BubbleSessionOptions _options = options.Value;

    public async Task<BubbleIdentity?> ConsumeAsync(string sessionId, CancellationToken cancellationToken)
    {
        try
        {
            return await ConsumeCoreAsync(sessionId, cancellationToken);
        }
        // Cancelamento pelo próprio cliente segue como cancelamento; o resto é falha do Bubble.
        catch (Exception ex) when (ex is HttpRequestException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new BubbleUnavailableException(ex);
        }
    }

    private async Task<BubbleIdentity?> ConsumeCoreAsync(string sessionId, CancellationToken cancellationToken)
    {
        if (!BubbleId().IsMatch(sessionId)) return null;

        var path = $"obj/{_options.SessionType}/{sessionId}";
        var session = await GetAsync<SessionRecord>(path, cancellationToken);
        if (session is null) return null;
        // Uso único e sem acúmulo: apaga antes de validar, inclusive a sessão de visitante (no_user).
        if (!await DeleteAsync(path, cancellationToken)) return null;
        if (session.CreatedBy is not { } userId || !BubbleId().IsMatch(userId) || IsStale(session.CreatedDate)) return null;

        var user = await GetAsync<UserRecord>($"obj/user/{userId}", cancellationToken);
        // Visitante anônimo do Bubble não tem e-mail: não vira usuário da API.
        if (user?.Authentication?.Email?.Address is not { Length: > 0 }) return null;
        var isAdmin = user.Permissions?.Contains(_options.AdminPermission) ?? false;
        return new BubbleIdentity(userId, user.Name, user.Authentication?.Email?.Address, user.Phone, isAdmin);
    }

    private bool IsStale(DateTimeOffset createdDate) =>
        time.GetUtcNow() - createdDate > TimeSpan.FromSeconds(_options.MaxAgeSeconds);

    private async Task<T?> GetAsync<T>(string path, CancellationToken cancellationToken) where T : class
    {
        using var response = await SendAsync(HttpMethod.Get, path, cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<Envelope<T>>(cancellationToken);
        return body?.Response;
    }

    private async Task<bool> DeleteAsync(string path, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Delete, path, cancellationToken);
        return response.IsSuccessStatusCode;
    }

    // Grava nome e celular no cadastro do usuário do Bubble. False: o usuário não existe mais.
    public async Task<bool> UpdateProfileAsync(string userId, string name, string phone, CancellationToken cancellationToken)
    {
        if (!BubbleId().IsMatch(userId)) return false;
        try
        {
            using var response = await SendAsync(
                HttpMethod.Patch, $"obj/user/{userId}", cancellationToken, new ProfileUpdate(name, phone));
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return false;
            response.EnsureSuccessStatusCode();
            return true;
        }
        catch (HttpRequestException ex)
        {
            throw new BubbleUnavailableException(ex);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string path, CancellationToken cancellationToken, object? body = null)
    {
        var baseUrl = new Uri(_options.DataApiUrl.TrimEnd('/') + "/");
        using var request = new HttpRequestMessage(method, new Uri(baseUrl, path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiToken);
        if (body is not null) request.Content = JsonContent.Create(body);
        return await http.SendAsync(request, cancellationToken);
    }

    [GeneratedRegex(@"^\d{10,}x\d{10,}$")]
    private static partial Regex BubbleId();

    private sealed record Envelope<T>([property: JsonPropertyName("response")] T? Response);

    private sealed record SessionRecord(
        [property: JsonPropertyName("Created By")] string? CreatedBy,
        [property: JsonPropertyName("Created Date")] DateTimeOffset CreatedDate);

    private sealed record UserRecord(
        [property: JsonPropertyName("Nome")] string? Name,
        [property: JsonPropertyName("Telefone")] string? Phone,
        [property: JsonPropertyName("permissões")] string[]? Permissions,
        [property: JsonPropertyName("authentication")] AuthenticationRecord? Authentication);

    private sealed record ProfileUpdate(
        [property: JsonPropertyName("Nome")] string Name,
        [property: JsonPropertyName("Telefone")] string Phone);

    private sealed record AuthenticationRecord([property: JsonPropertyName("email")] EmailRecord? Email);

    private sealed record EmailRecord([property: JsonPropertyName("email")] string? Address);
}
