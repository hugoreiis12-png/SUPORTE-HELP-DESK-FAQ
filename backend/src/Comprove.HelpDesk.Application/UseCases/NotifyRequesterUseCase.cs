using Comprove.HelpDesk.Application.Abstractions;
using Comprove.HelpDesk.Application.Exceptions;
using Comprove.HelpDesk.Application.Services;
using Comprove.HelpDesk.Domain.Entities;
using Comprove.HelpDesk.Domain.Enums;

namespace Comprove.HelpDesk.Application.UseCases;

public enum RequesterNotice
{
    Opened,
    Resolved
}

public enum RequesterNoticeOutcome
{
    Sent,
    AlreadySent,
    NotResolved,
    NoPhone,
    NotOnWhatsApp
}

// Avisa quem abriu o chamado na abertura e na resolução. O histórico marca o envio; a chave no gateway cobre a falha entre enviar e marcar.
public sealed class NotifyRequesterUseCase(
    ITicketRepository tickets,
    ITicketHistoryRepository history,
    IWhatsAppGateway whatsApp,
    IClock clock)
{
    private const string OpenedKeyPrefix = "opening-notice-";
    private const string ResolvedKeyPrefix = "resolution-notice-";

    public async Task<RequesterNoticeOutcome> ExecuteAsync(
        RequestContext context, string ticketId, RequesterNotice notice, string eventId, string portalUrl, CancellationToken ct)
    {
        var ticket = await tickets.FindAsync(context.TenantId, ticketId, ct) ?? throw new TicketNotFoundException(ticketId);
        var key = KeyPrefixOf(notice) + eventId;
        if (await history.ExistsWithIdempotencyKeyAsync(context.TenantId, ticketId, key, ct))
        {
            return RequesterNoticeOutcome.AlreadySent;
        }

        // Reaberto antes do envio: avisar "resolvido" seria informação errada.
        if (notice == RequesterNotice.Resolved && !IsClosed(ticket.Snapshot().Status))
        {
            return RequesterNoticeOutcome.NotResolved;
        }

        return await SendAsync(context, ticket, notice, key, portalUrl, ct);
    }

    private static string KeyPrefixOf(RequesterNotice notice) =>
        notice == RequesterNotice.Opened ? OpenedKeyPrefix : ResolvedKeyPrefix;

    private static bool IsClosed(TicketStatus status) => status is TicketStatus.Resolvido or TicketStatus.Fechado;

    private async Task<RequesterNoticeOutcome> SendAsync(
        RequestContext context, Ticket ticket, RequesterNotice notice, string key, string portalUrl, CancellationToken ct)
    {
        var state = ticket.Snapshot();
        if (state.Requester?.Phone is not { } phone)
        {
            return RequesterNoticeOutcome.NoPhone;
        }

        if (await whatsApp.FindChatIdAsync(phone, ct) is not { } chatId)
        {
            return RequesterNoticeOutcome.NotOnWhatsApp;
        }

        var text = RequesterNoticeMessage.Compose(notice, state, portalUrl);
        await whatsApp.SendTextAsync(new WhatsAppMessage(chatId, text, key), ct);
        var entry = AuditFactory.Create(
            ticket, TicketChangeType.RequesterNotified, context.ActorId, clock.UtcNow, context.CorrelationId, idempotencyKey: key);
        await history.AppendAsync(entry, ct);
        return RequesterNoticeOutcome.Sent;
    }
}
