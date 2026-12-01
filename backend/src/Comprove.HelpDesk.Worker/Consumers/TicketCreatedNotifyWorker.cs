using Comprove.HelpDesk.Application.UseCases;
using Comprove.HelpDesk.Contracts.Events;
using Comprove.HelpDesk.Contracts.Integration;
using Comprove.HelpDesk.Infrastructure.Messaging.RabbitMq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Comprove.HelpDesk.Worker.Consumers;

// Aviso de abertura: helpdesk.ticket.created → WhatsApp para quem abriu o chamado (ADR-013).
public sealed class TicketCreatedNotifyWorker(
    IServiceScopeFactory scopes,
    RabbitConnectionHolder connections,
    ILogger<TicketCreatedNotifyWorker> logger) : RabbitQueueWorker(scopes, connections, logger)
{
    private readonly ILogger<TicketCreatedNotifyWorker> _logger = logger;

    protected override string QueueName => RabbitTopology.CreatedNotifyQueue;

    protected override string ConsumerName => nameof(TicketCreatedNotifyWorker);

    // O envio fica fora da transação do inbox: repetir uma transação reenviaria a mensagem.
    protected override async Task ProcessOnceAsync(IServiceProvider services, EventEnvelope envelope, CancellationToken ct)
    {
        await base.ProcessOnceAsync(services, envelope, ct);
        var payload = EnvelopeReader.ReadPayload<TicketCreatedPayload>(envelope);
        await RequesterNoticeSender.SendAsync(services, envelope, payload.TicketId, RequesterNotice.Opened, _logger, ct);
    }

    protected override Task ProcessAsync(IServiceProvider services, EventEnvelope envelope, CancellationToken ct) =>
        Task.CompletedTask;
}
