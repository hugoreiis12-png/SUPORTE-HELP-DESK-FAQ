using System.Net.Http.Json;
using Comprove.HelpDesk.Application.Abstractions;
using Comprove.HelpDesk.Application.UseCases;
using Comprove.HelpDesk.Contracts.Http;
using Comprove.HelpDesk.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Comprove.HelpDesk.Tests.Integration.Api;

// Do token ao aviso: o celular de quem abriu é gravado no chamado e usado na abertura e na resolução.
public sealed class RequesterNoticeTests(HelpDeskApiFactory factory) : IClassFixture<HelpDeskApiFactory>
{
    private const string PortalUrl = "https://portal.test/";

    private readonly string _tenant = $"tenant-{Guid.NewGuid():N}";
    private readonly FakeWhatsApp _whatsApp = new();

    private HttpClient Agent => factory.CreateClientFor(_tenant, "agent", RequestContext.SupportAgentRole);

    private RequestContext System => new(TenantId.From(_tenant), RequestContext.SystemActor, [], "test");

    private sealed class FakeWhatsApp : IWhatsAppGateway
    {
        public List<string> CheckedPhones { get; } = [];

        public List<WhatsAppMessage> Sent { get; } = [];

        public string? ChatId { get; set; } = "552199999999@c.us";

        public Task<string?> FindChatIdAsync(string phone, CancellationToken ct)
        {
            CheckedPhones.Add(phone);
            return Task.FromResult(ChatId);
        }

        public Task SendTextAsync(WhatsAppMessage message, CancellationToken ct)
        {
            Sent.Add(message);
            return Task.CompletedTask;
        }
    }

    private async Task<string> OpenAsync(string phone)
    {
        var client = factory.CreateClientWithProfile(_tenant, "thiago", "Thiago", phone);
        var request = new CreateFaqRequest(
            "Pedido some", "O pedido some ao sincronizar", "Logística & Rotas", "Tela de rotas",
            "Falha de Sincronização", "Pedido duplicado", "Medio", "Medio", "Media", "Media", Guid.NewGuid().ToString("N"));
        var response = await client.PostAsJsonAsync("/api/v1/faqs", request);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<FaqResponse>())!.TicketId;
    }

    private async Task ResolveAsync(string ticketId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ClassifyTicketUseCase>().ExecuteAsync(System, ticketId, default);
        await scope.ServiceProvider.GetRequiredService<DispatchTicketUseCase>().ExecuteAsync(System, ticketId, default);

        var note = new AddTicketMessageRequest("SEGREDO INTERNO", "Internal");
        (await Agent.PostAsJsonAsync($"/api/v1/tickets/{ticketId}/messages", note)).EnsureSuccessStatusCode();
        var resolution = new PublishResolutionRequest("Atualize o aplicativo", "Resolvido", Guid.NewGuid().ToString("N"));
        (await Agent.PostAsJsonAsync($"/api/v1/support/tickets/{ticketId}/resolution", resolution)).EnsureSuccessStatusCode();
    }

    private async Task<RequesterNoticeOutcome> NotifyAsync(string ticketId, RequesterNotice notice, string eventId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var useCase = ActivatorUtilities.CreateInstance<NotifyRequesterUseCase>(scope.ServiceProvider, _whatsApp);
        return await useCase.ExecuteAsync(System, ticketId, notice, eventId, PortalUrl, default);
    }

    [Fact]
    public async Task Opening_notice_carries_name_code_title_and_portal_link()
    {
        var ticketId = await OpenAsync("+55 (21) 99999-9999");

        var outcome = await NotifyAsync(ticketId, RequesterNotice.Opened, "event-open-1");

        Assert.Equal(RequesterNoticeOutcome.Sent, outcome);
        Assert.Equal("5521999999999", Assert.Single(_whatsApp.CheckedPhones));
        var message = Assert.Single(_whatsApp.Sent);
        Assert.Equal("552199999999@c.us", message.ChatId);
        Assert.StartsWith("Olá, Thiago! Tudo bem? Seu chamado SUP-", message.Text);
        Assert.Contains("foi aberto com sucesso", message.Text);
        Assert.Contains($"acesse: {PortalUrl}", message.Text);
    }

    [Fact]
    public async Task Resolved_notice_points_to_the_portal_without_the_internal_note()
    {
        var ticketId = await OpenAsync("21999999999");
        await ResolveAsync(ticketId);

        var outcome = await NotifyAsync(ticketId, RequesterNotice.Resolved, "event-1");

        Assert.Equal(RequesterNoticeOutcome.Sent, outcome);
        var message = Assert.Single(_whatsApp.Sent);
        Assert.StartsWith("Olá, Thiago! Tudo bem? Seu chamado SUP-", message.Text);
        Assert.Contains("foi finalizado com sucesso", message.Text);
        Assert.Contains($"Acesse {PortalUrl} para visualizá-la.", message.Text);
        Assert.DoesNotContain("SEGREDO INTERNO", message.Text);
    }

    [Fact]
    public async Task Redelivering_the_same_event_does_not_send_twice()
    {
        var ticketId = await OpenAsync("21999999999");

        await NotifyAsync(ticketId, RequesterNotice.Opened, "event-2");
        var second = await NotifyAsync(ticketId, RequesterNotice.Opened, "event-2");

        Assert.Equal(RequesterNoticeOutcome.AlreadySent, second);
        Assert.Single(_whatsApp.Sent);
    }

    [Fact]
    public async Task Opening_and_resolution_are_sent_separately()
    {
        var ticketId = await OpenAsync("21999999999");
        await NotifyAsync(ticketId, RequesterNotice.Opened, "event-6");
        await ResolveAsync(ticketId);

        await NotifyAsync(ticketId, RequesterNotice.Resolved, "event-7");

        Assert.Equal(2, _whatsApp.Sent.Count);
        Assert.Contains("foi aberto com sucesso", _whatsApp.Sent[0].Text);
        Assert.Contains("foi finalizado com sucesso", _whatsApp.Sent[1].Text);
    }

    [Fact]
    public async Task Ticket_without_a_valid_phone_is_not_notified()
    {
        var ticketId = await OpenAsync("sem telefone");

        Assert.Equal(RequesterNoticeOutcome.NoPhone, await NotifyAsync(ticketId, RequesterNotice.Opened, "event-3"));
        Assert.Empty(_whatsApp.Sent);
    }

    [Fact]
    public async Task Number_without_whatsapp_is_not_notified()
    {
        _whatsApp.ChatId = null;
        var ticketId = await OpenAsync("21999999999");

        Assert.Equal(RequesterNoticeOutcome.NotOnWhatsApp, await NotifyAsync(ticketId, RequesterNotice.Opened, "event-4"));
        Assert.Empty(_whatsApp.Sent);
    }

    [Fact]
    public async Task Open_ticket_is_never_announced_as_resolved()
    {
        var ticketId = await OpenAsync("21999999999");

        Assert.Equal(RequesterNoticeOutcome.NotResolved, await NotifyAsync(ticketId, RequesterNotice.Resolved, "event-5"));
        Assert.Empty(_whatsApp.Sent);
    }

    [Fact]
    public async Task Phone_is_never_returned_by_the_api()
    {
        var ticketId = await OpenAsync("21999999999");

        var support = await Agent.GetStringAsync($"/api/v1/support/tickets/{ticketId}");
        var ticket = await Agent.GetStringAsync($"/api/v1/tickets/{ticketId}");

        Assert.DoesNotContain("21999999999", support);
        Assert.DoesNotContain("21999999999", ticket);
    }
}
