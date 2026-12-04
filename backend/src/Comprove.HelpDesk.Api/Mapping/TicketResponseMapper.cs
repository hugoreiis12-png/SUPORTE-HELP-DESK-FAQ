using Comprove.HelpDesk.Contracts.Http;
using Comprove.HelpDesk.Domain.Entities;

namespace Comprove.HelpDesk.Api.Mapping;

public static class TicketResponseMapper
{
    public static TicketResponse ToResponse(Ticket ticket)
    {
        var state = ticket.Snapshot();
        return new TicketResponse(
            Id: state.Id,
            TicketCode: state.Protocol.Value,
            Title: state.Title,
            Description: state.Description,
            CategoryId: state.CategoryId,
            Severity: state.Severity?.ToString(),
            SeverityScore: (int?)state.Severity,
            Impact: state.Impact.ToString(),
            Scope: state.Scope.ToString(),
            Frequency: state.Frequency.ToString(),
            Status: FrontendStatusMapper.Map(state.Status),
            CreatedAt: state.CreatedAt,
            UpdatedAt: state.UpdatedAt,
            SlaDeadline: state.SlaDeadline,
            AssignedAgent: state.AssignedTo);
    }
}
