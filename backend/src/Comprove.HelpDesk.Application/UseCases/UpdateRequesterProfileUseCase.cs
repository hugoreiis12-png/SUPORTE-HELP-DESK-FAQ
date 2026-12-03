using Comprove.HelpDesk.Application.Abstractions;
using Comprove.HelpDesk.Domain.Entities;
using Comprove.HelpDesk.Domain.ValueObjects;

namespace Comprove.HelpDesk.Application.UseCases;

// O disparo de WhatsApp usa o snapshot gravado no chamado: por isso o cadastro corrigido vale também para os chamados e FAQs já abertos.
public sealed class UpdateRequesterProfileUseCase(ITicketRepository tickets, IFaqRepository faqs)
{
    public async Task ExecuteAsync(TenantId tenant, string requesterId, string name, string phone, CancellationToken ct)
    {
        await tickets.UpdateRequesterProfileAsync(tenant, requesterId, new RequesterProfile(name, phone, []), ct);
        await faqs.UpdateRequesterNameAsync(tenant, requesterId, name, ct);
    }
}
