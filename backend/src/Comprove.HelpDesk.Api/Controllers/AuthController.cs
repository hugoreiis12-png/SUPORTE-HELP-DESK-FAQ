using Comprove.HelpDesk.Api.Auth;
using Comprove.HelpDesk.Contracts.Http;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Comprove.HelpDesk.Api.Controllers;

// Troca a sessão de uso único criada no Bubble por um JWT curto. É a única rota sem Bearer além dos anexos.
[ApiController]
[AllowAnonymous]
[Route("api/v1/auth")]
public sealed class AuthController(
    BubbleIdentityClient bubble, SessionTokenIssuer issuer, IOptions<BubbleSessionOptions> options) : ControllerBase
{
    [HttpPost("session")]
    public async Task<ActionResult<SessionTokenResponse>> Exchange(
        SessionTokenRequest request, CancellationToken cancellationToken)
    {
        if (!options.Value.IsConfigured) return NotFound();
        var identity = await bubble.ConsumeAsync(request.SessionId, cancellationToken);
        if (identity is null) return Unauthorized();
        return Ok(new SessionTokenResponse(issuer.Issue(identity), issuer.TtlSeconds));
    }
}
