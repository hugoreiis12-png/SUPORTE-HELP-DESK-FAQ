using Comprove.HelpDesk.Application.Services;
using Comprove.HelpDesk.Application.UseCases;
using Comprove.HelpDesk.Domain.Entities;
using Comprove.HelpDesk.Domain.Enums;
using Comprove.HelpDesk.Domain.ValueObjects;
using Xunit;

namespace Comprove.HelpDesk.Tests.Unit.Application;

public sealed class RequesterNoticeMessageTests
{
    private const string PortalUrl = "https://portal.test/";
    private static readonly DateTimeOffset OpenedAt = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    private static TicketSnapshot OpenTicket(string? name) => Ticket.Open(
        "t-1",
        TenantId.From("tenant-a"),
        ProtocolNumber.Create(2026, 7),
        "user-1",
        "cat-1",
        "Relatório não abre",
        "Descrição",
        ImpactLevel.Medio,
        ScopeLevel.Medio,
        FrequencyLevel.Media,
        UrgencyLevel.Media,
        OpenedAt,
        idempotencyKey: null,
        new RequesterProfile(name, "5521999999999", []))
        .Snapshot();

    [Fact]
    public void Opening_text_has_greeting_code_title_and_link()
    {
        var text = RequesterNoticeMessage.Compose(RequesterNotice.Opened, OpenTicket("Thiago"), PortalUrl);

        Assert.Equal(
            "Olá, Thiago! Tudo bem? Seu chamado SUP-2026-000007 — \"Relatório não abre\" foi aberto com sucesso e encaminhado "
            + "para nossa equipe de suporte. Em breve entraremos em contato com a resolução. "
            + "Caso queira acompanhar o progresso, acesse: https://portal.test/",
            text);
    }

    [Fact]
    public void Resolved_text_says_it_is_finished_and_points_to_the_portal()
    {
        var text = RequesterNoticeMessage.Compose(RequesterNotice.Resolved, OpenTicket("Thiago"), PortalUrl);

        Assert.Equal(
            "Olá, Thiago! Tudo bem? Seu chamado SUP-2026-000007 — \"Relatório não abre\" foi finalizado com sucesso. "
            + "Sua resolução está registrada em nosso sistema. Acesse https://portal.test/ para visualizá-la.",
            text);
    }

    [Fact]
    public void Without_a_name_the_greeting_is_generic()
    {
        var text = RequesterNoticeMessage.Compose(RequesterNotice.Opened, OpenTicket("   "), PortalUrl);

        Assert.StartsWith("Olá! Tudo bem? Seu chamado SUP-", text);
    }
}
