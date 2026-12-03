using Comprove.HelpDesk.Application.Abstractions;
using Comprove.HelpDesk.Application.Queries;
using Comprove.HelpDesk.Domain.Entities;
using Comprove.HelpDesk.Domain.ValueObjects;

namespace Comprove.HelpDesk.Application.Services;

// Resolve em lote a imagem de cada chamado (só upload concluído) e assina um link curto de download.
public sealed class AttachmentLinkResolver(IAttachmentRepository attachments, IObjectStorage storage, AttachmentLimits limits)
{
    // Imagem do problema: o primeiro anexo de cada chamado. Anexos excluídos (imagem da resolução) não entram.
    public async Task<IReadOnlyDictionary<string, AttachmentLink>> ForTicketsAsync(
        TenantId tenant,
        IReadOnlyCollection<string> ticketIds,
        CancellationToken ct,
        IReadOnlyCollection<string>? excludedAttachmentIds = null)
    {
        var links = new Dictionary<string, AttachmentLink>();
        if (ticketIds.Count == 0)
        {
            return links;
        }

        var excluded = excludedAttachmentIds is null ? new HashSet<string>() : new HashSet<string>(excludedAttachmentIds);
        var found = await attachments.ListByTicketIdsAsync(tenant, ticketIds, ct);
        var firstImages = (await ImagesAsync(found.Where(a => !excluded.Contains(a.Id)).ToList(), ct))
            .OrderBy(a => a.CreatedAt)
            .GroupBy(a => a.TicketId)
            .Select(group => group.First());

        foreach (var image in firstImages)
        {
            links[image.TicketId] = await LinkAsync(image, ct);
        }

        return links;
    }

    // Imagem de resolução: um link por anexo, usado pela tela do FAQ.
    public async Task<IReadOnlyDictionary<string, AttachmentLink>> ForResolutionsAsync(
        TenantId tenant,
        IReadOnlyCollection<string> attachmentIds,
        CancellationToken ct)
    {
        var links = new Dictionary<string, AttachmentLink>();
        if (attachmentIds.Count == 0)
        {
            return links;
        }

        var found = await attachments.ListByIdsAsync(tenant, attachmentIds, ct);
        foreach (var image in await ImagesAsync(found, ct))
        {
            links[image.Id] = await LinkAsync(image, ct);
        }

        return links;
    }

    // Só imagem permitida e com upload concluído (o binário existe no storage).
    private async Task<List<TicketAttachment>> ImagesAsync(IReadOnlyList<TicketAttachment> found, CancellationToken ct)
    {
        var stored = await storage.FindStoredAsync(found.Select(a => a.ObjectKey).ToArray(), ct);
        return found
            .Where(a => AttachmentContentTypes.IsAllowed(a.ContentType) && stored.Contains(a.ObjectKey))
            .ToList();
    }

    private async Task<AttachmentLink> LinkAsync(TicketAttachment image, CancellationToken ct)
    {
        var url = await storage.CreateDownloadUrlAsync(image.ObjectKey, limits.UploadUrlTtl, ct);
        return new AttachmentLink(image.Id, image.ContentType, url);
    }
}
