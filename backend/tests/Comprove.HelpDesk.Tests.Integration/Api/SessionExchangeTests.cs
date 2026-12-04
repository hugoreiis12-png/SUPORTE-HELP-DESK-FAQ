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

// Bubble simulado: a empresa loga (Created By), a pessoa vem do cadastro da sessão; uso único, validade curta e papel.
public sealed class SessionExchangeTests(HelpDeskApiFactory factory) : IClassFixture<HelpDeskApiFactory>
{
    private const string SessionId = "1700000000000x100000000000000001";
    private const string UserId = "1700000000000x200000000000000002";
    private const string PersonId = "1700000000000x300000000000000003";

    [Theory]
    [InlineData("Administrador", true)]
    [InlineData("Comercial", false)]
    public async Task Session_becomes_a_token_of_the_person_not_the_company(string permission, bool isAgent)
    {
        using var client = CreateClient(new FakeBubble(permission, DateTimeOffset.UtcNow));

        var me = await ExchangeAndReadMeAsync(client);

        Assert.Equal(PersonId, me.UserId);
        Assert.Equal("Pessoa Teste", me.Name);
        Assert.Equal(isAgent, me.IsSupportAgent);
    }

    [Theory]
    [InlineData("")]
    [InlineData("1700000000000x999999999999999999")]
    public async Task Administrator_outside_the_support_list_gets_no_help_desk(string supportAgentIds)
    {
        using var client = CreateClient(new FakeBubble("Administrador", DateTimeOffset.UtcNow), supportAgentIds);

        var me = await ExchangeAndReadMeAsync(client);

        Assert.Equal(PersonId, me.UserId);
        Assert.False(me.IsSupportAgent);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(PersonId, false)]
    public async Task Session_without_an_active_person_is_rejected(string? personId, bool active)
    {
        using var client = CreateClient(new FakeBubble("Comercial", DateTimeOffset.UtcNow, Person: personId, Active: active));

        var response = await client.PostAsJsonAsync("/api/v1/auth/session", new SessionTokenRequest(SessionId));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Profile_update_writes_to_the_person_not_the_company()
    {
        var bubble = new FakeBubble("Comercial", DateTimeOffset.UtcNow);
        using var client = CreateClient(bubble);
        var session = await client.PostAsJsonAsync("/api/v1/auth/session", new SessionTokenRequest(SessionId));
        var body = await session.Content.ReadFromJsonAsync<SessionTokenResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.Token);

        var response = await client.PutAsJsonAsync("/api/v1/me/profile", new UpdateProfileRequest("Pessoa Nova", "21999998888"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains($"/obj/{PersonType}/{PersonId}", bubble.PatchedPath);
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

    private static async Task<MeResponse> ExchangeAndReadMeAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/v1/auth/session", new SessionTokenRequest(SessionId));
        var body = await response.Content.ReadFromJsonAsync<SessionTokenResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.Token);
        return (await client.GetFromJsonAsync<MeResponse>("/api/v1/me"))!;
    }

    private HttpClient CreateClient(HttpMessageHandler bubble, string supportAgentIds = PersonId) => factory.WithWebHostBuilder(builder =>
    {
        builder.UseSetting("BubbleSession:DataApiUrl", "https://bubble.test/api/1.1");
        builder.UseSetting("BubbleSession:ApiToken", "tests-only-token");
        builder.UseSetting("BubbleSession:SupportAgentIds", supportAgentIds);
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

    private const string PersonType = "cadastrodeparceiroseusuários";

    private sealed class FakeBubble(
        string permission,
        DateTimeOffset createdAt,
        string? Email = "teste@example.com",
        string CreatedBy = UserId,
        string? Person = PersonId,
        bool Active = true) : HttpMessageHandler
    {
        private bool _deleted;

        public bool Deleted => _deleted;

        public string? PatchedPath { get; private set; }

        private string Authentication => Email is null ? "{}" : $$$"""{"email":{"email":"{{{Email}}}"}}""";

        private string PersonField => Person is null ? string.Empty : $$$""","usuario":"{{{Person}}}" """;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = Uri.UnescapeDataString(request.RequestUri!.AbsolutePath);
            var isSession = path.Contains("/obj/helpdesksessao/");
            if (_deleted && isSession) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            if (request.Method == HttpMethod.Delete) _deleted = true;
            if (request.Method == HttpMethod.Patch) PatchedPath = path;
            return Task.FromResult(Json(Respond(path, isSession)));
        }

        private string Respond(string path, bool isSession)
        {
            if (isSession) return $$$"""{"response":{"Created By":"{{{CreatedBy}}}","Created Date":"{{{createdAt:O}}}"{{{PersonField}}}}}""";
            if (path.Contains("/obj/user/")) return $$$"""{"response":{"Nome":"grupo jfc","authentication":{{{Authentication}}}}}""";
            var active = Active ? "true" : "false";
            return $$$"""{"response":{"Nome":"Pessoa Teste","telefone":"21988887777","permissão":"{{{permission}}}","ativo":{{{active}}}}}""";
        }

        private static HttpResponseMessage Json(string json) =>
            new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}
