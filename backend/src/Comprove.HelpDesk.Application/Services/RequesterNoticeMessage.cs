using Comprove.HelpDesk.Application.UseCases;
using Comprove.HelpDesk.Domain.Entities;

namespace Comprove.HelpDesk.Application.Services;

// Textos enviados a quem abriu o chamado. Não incluem a resolução nem notas internas: o link leva ao Comprove.
public static class RequesterNoticeMessage
{
    public static string Compose(RequesterNotice notice, TicketSnapshot ticket, string portalUrl) => notice switch
    {
        RequesterNotice.Opened => Opened(ticket, portalUrl),
        RequesterNotice.Resolved => Resolved(ticket, portalUrl),
        _ => throw new ArgumentOutOfRangeException(nameof(notice), notice, "Aviso desconhecido."),
    };

    private static string Opened(TicketSnapshot ticket, string portalUrl) =>
        $"{Greeting(ticket)} Tudo bem? Seu chamado {Reference(ticket)} foi aberto com sucesso e encaminhado para nossa equipe de suporte. " +
        $"Em breve entraremos em contato com a resolução. Caso queira acompanhar o progresso, acesse: {portalUrl}";

    private static string Resolved(TicketSnapshot ticket, string portalUrl) =>
        $"{Greeting(ticket)} Tudo bem? Seu chamado {Reference(ticket)} foi finalizado com sucesso. " +
        $"Sua resolução está registrada em nosso sistema. Acesse {portalUrl} para visualizá-la.";

    private static string Greeting(TicketSnapshot ticket) =>
        string.IsNullOrWhiteSpace(ticket.Requester?.Name) ? "Olá!" : $"Olá, {ticket.Requester.Name.Trim()}!";

    private static string Reference(TicketSnapshot ticket) => $"{ticket.Protocol.Value} — \"{ticket.Title}\"";
}
