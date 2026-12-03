using Comprove.HelpDesk.Api.Auth;
using Comprove.HelpDesk.Application.UseCases;
using Comprove.HelpDesk.Contracts.Http;
using Comprove.HelpDesk.Domain.ValueObjects;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Comprove.HelpDesk.Api.Controllers;

// Identidade do token do Bubble. O front usa para saber quem é o usuário e se vê o Help Desk.
[ApiController]
[Authorize]
[Route("api/v1/me")]
public sealed class MeController(
    BubbleIdentityClient bubble,
    SessionTokenIssuer issuer,
    UpdateRequesterProfileUseCase requesterProfiles,
    IValidator<UpdateProfileRequest> validator) : ControllerBase
{
    [HttpGet]
    public ActionResult<MeResponse> Get()
    {
        var context = RequestContextFactory.Create(HttpContext);
        return Ok(new MeResponse(
            context.ActorId,
            context.TenantId.Value,
            context.ActorName,
            context.ActorEmail,
            context.ActorUnit,
            context.Roles.ToArray(),
            context.IsAgent,
            context.ActorPhone));
    }

    // Nome e celular do próprio cadastro no Bubble. Devolve um token novo, com os dados corrigidos.
    [HttpPut("profile")]
    public async Task<ActionResult<SessionTokenResponse>> UpdateProfile(
        [FromBody] UpdateProfileRequest request, CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid) return ValidationProblem(new ValidationProblemDetails(ToErrors(validation)));

        var context = RequestContextFactory.Create(HttpContext);
        var name = request.Name.Trim();
        var phone = PhoneNumber.Normalize(request.Phone) ?? throw new InvalidOperationException("Celular validado sem normalização.");
        if (!await bubble.UpdateProfileAsync(context.ActorId, name, phone, ct)) return Unauthorized();

        await requesterProfiles.ExecuteAsync(context.TenantId, context.ActorId, name, phone, ct);
        var identity = new BubbleIdentity(context.ActorId, name, context.ActorEmail, phone, context.IsAgent);
        return Ok(new SessionTokenResponse(issuer.Issue(identity), issuer.TtlSeconds));
    }

    private static Dictionary<string, string[]> ToErrors(ValidationResult validation) =>
        validation.Errors
            .GroupBy(error => error.PropertyName)
            .ToDictionary(group => group.Key, group => group.Select(error => error.ErrorMessage).ToArray());
}
