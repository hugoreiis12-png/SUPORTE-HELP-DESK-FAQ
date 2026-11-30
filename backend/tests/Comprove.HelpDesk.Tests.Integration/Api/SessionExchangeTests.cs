using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Comprove.HelpDesk.Api.Auth;
using Comprove.HelpDesk.Contracts.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Comprove.HelpDesk.Tests.Integration.Api;

// Bubble simulado: prova identidade pelo Created By, uso único, validade curta e papel de administrador.
public sealed class SessionExchangeTests(HelpDeskApiFactory factory) : IClassFixture<HelpDeskApiFactory>
{
    private const string SessionId = "1700000000000x100000000000000001";
    private const string UserId = "1700000000000x200000000000000002";

    [Theory]
    [InlineData("Administrador", true)]
    [InlineData("Comercial", false)]
    public async Task Session_becomes_a_token_with_the_role_of_the_creator(string permission, bool isAgent)
    {
        using var client = CreateClient(new FakeBubble(permission, DateTimeOffset.UtcNow));

        var response = await client.PostAsJsonAsync("/api/v1/auth/session", new SessionTokenRequest(SessionId));
        var body = await response.Content.ReadFromJsonAsync<SessionTokenResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.Token);
        var me = await client.GetFromJsonAsync<MeResponse>("/api/v1/me");

        Assert.Equal(UserId, me!.UserId);
        Assert.Equal(isAgent, me.IsSupportAgent);
    }

    [Fact]
    public async Task Session_cannot_be_used_twice()
    {
        using var client = CreateClient(new FakeBubble("Comercial", DateTimeOffset.UtcNow));
        await client.PostAsJsonAsync("/api/v1/auth/session", new SessionTokenRequest(SessionId));

        var second = await client.PostAsJsonAsync("/api/v1/auth/session", new SessionTokenRequest(SessionId));

        Assert.Equal(HttpStatusCode.Unauthorized, second.StatusCode);
    }

    [Theory]
    [InlineData(SessionId, -120)]
    [InlineData("../user/1700000000000x200000000000000002", 0)]
    public async Task Stale_or_malformed_session_is_rejected(string sessionId, int ageSeconds)
    {
        using var client = CreateClient(new FakeBubble("Administrador", DateTimeOffset.UtcNow.AddSeconds(ageSeconds)));

        var response = await client.PostAsJsonAsync("/api/v1/auth/session", new SessionTokenRequest(sessionId));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Anonymous_visitor_is_rejected()
    {
        using var client = CreateClient(new FakeBubble("Comercial", DateTimeOffset.UtcNow, Email: null));

        var response = await client.PostAsJsonAsync("/api/v1/auth/session", new SessionTokenRequest(SessionId));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Session_of_logged_out_visitor_is_rejected_and_deleted()
    {
        var bubble = new FakeBubble("Comercial", DateTimeOffset.UtcNow, CreatedBy: "no_user");
        using var client = CreateClient(bubble);

        var response = await client.PostAsJsonAsync("/api/v1/auth/session", new SessionTokenRequest(SessionId));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.True(bubble.Deleted);
    }

    [Fact]
    public async Task Exchange_is_off_without_configuration()
    {
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/auth/session", new SessionTokenRequest(SessionId));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Bubble_failure_becomes_service_unavailable(bool timesOut)
    {
        using var client = CreateClient(new FailingBubble(timesOut));

        var response = await client.PostAsJsonAsync("/api/v1/auth/session", new SessionTokenRequest(SessionId));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    private HttpClient CreateClient(HttpMessageHandler bubble) => factory.WithWebHostBuilder(builder =>
    {
        builder.UseSetting("BubbleSession:DataApiUrl", "https://bubble.test/api/1.1");
        builder.UseSetting("BubbleSession:ApiToken", "tests-only-token");
        builder.ConfigureTestServices(services => services.AddHttpClient<BubbleIdentityClient>()
            .ConfigurePrimaryHttpMessageHandler(() => bubble));
    }).CreateClient();

    // Bubble fora do ar: tempo esgotado (cancelamento que não veio do cliente) ou falha de rede.
    private sealed class FailingBubble(bool timesOut) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            timesOut
                ? Task.FromException<HttpResponseMessage>(new TaskCanceledException("tempo esgotado"))
                : Task.FromException<HttpResponseMessage>(new HttpRequestException("rede indisponível"));
    }

    private sealed class FakeBubble(
        string permission, DateTimeOffset createdAt, string? Email = "teste@example.com", string CreatedBy = UserId) : HttpMessageHandler
    {
        private bool _deleted;

        public bool Deleted => _deleted;

        private string Authentication => Email is null ? "{}" : $$$"""{"email":{"email":"{{{Email}}}"}}""";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var isUser = request.RequestUri!.AbsolutePath.Contains("/obj/user/");
            if (_deleted && !isUser) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            if (request.Method == HttpMethod.Delete) _deleted = true;
            var json = isUser
                ? $$$"""{"response":{"Nome":"Pessoa Teste","permissões":["{{{permission}}}"],"authentication":{{{Authentication}}}}}"""
                : $$$"""{"response":{"Created By":"{{{CreatedBy}}}","Created Date":"{{{createdAt:O}}}"}}""";
            var content = new StringContent(json, Encoding.UTF8, "application/json");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }
}
