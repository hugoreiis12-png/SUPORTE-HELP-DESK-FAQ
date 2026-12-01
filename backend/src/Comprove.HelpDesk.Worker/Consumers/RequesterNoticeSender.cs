using Comprove.HelpDesk.Application.UseCases;
using Comprove.HelpDesk.Contracts.Events;
using Comprove.HelpDesk.Infrastructure.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Comprove.HelpDesk.Worker.Consumers;

// Envio do aviso ao solicitante, fora da transação do inbox. Desligado: nada é enviado e a mensagem é dada como tratada.
public static class RequesterNoticeSender
{
    public static async Task SendAsync(
        IServiceProvider services, EventEnvelope envelope, string ticketId, RequesterNotice notice, ILogger logger, CancellationToken ct)
    {
        var options = services.GetRequiredService<IOptions<OpenWaOptions>>().Value;
        if (!options.Enabled)
        {
            return;
        }

        var outcome = await services.GetRequiredService<NotifyRequesterUseCase>().ExecuteAsync(
            EnvelopeReader.SystemContext(envelope), ticketId, notice, envelope.EventId.ToString(), options.PortalUrl, ct);
        logger.LogInformation("Aviso ({Notice}) do chamado {TicketId}: {Outcome}.", notice, ticketId, outcome);
    }
}
