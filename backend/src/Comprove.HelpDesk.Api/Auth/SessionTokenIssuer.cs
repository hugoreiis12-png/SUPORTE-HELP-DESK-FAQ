using System.Text;
using Comprove.HelpDesk.Api.Configuration;
using Comprove.HelpDesk.Application.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Comprove.HelpDesk.Api.Auth;

// Assina o mesmo JWT que a autenticação da API já valida; a chave nunca sai do servidor.
public sealed class SessionTokenIssuer(
    IOptions<BubbleSecurityOptions> security, IOptions<BubbleSessionOptions> session, TimeProvider time)
{
    public int TtlSeconds => security.Value.TokenTtlSeconds;

    public string Issue(BubbleIdentity identity)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(security.Value.SigningKey));
        var claims = new Dictionary<string, object>
        {
            ["sub"] = identity.UserId,
            ["tenant_id"] = session.Value.TenantId,
            ["name"] = identity.Name ?? string.Empty,
            ["email"] = identity.Email ?? string.Empty,
            ["phone"] = identity.Phone ?? string.Empty,
            ["roles"] = identity.IsSupportAgent ? new[] { RequestContext.SupportAgentRole } : [],
            ["jti"] = Guid.NewGuid().ToString("N"),
        };
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = security.Value.Issuer,
            Audience = security.Value.Audience,
            Claims = claims,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddSeconds(TtlSeconds),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
        });
    }
}
