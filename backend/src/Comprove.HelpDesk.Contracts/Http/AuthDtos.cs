namespace Comprove.HelpDesk.Contracts.Http;

public sealed record SessionTokenRequest(string SessionId);

public sealed record SessionTokenResponse(string Token, int ExpiresInSeconds);
