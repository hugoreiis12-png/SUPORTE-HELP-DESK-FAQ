namespace Comprove.HelpDesk.Api.Auth;

// Sem DataApiUrl e ApiToken a troca de sessão fica desligada. ApiToken só por variável de ambiente.
public sealed class BubbleSessionOptions
{
    public const string Section = "BubbleSession";

    public string DataApiUrl { get; set; } = string.Empty;
    public string ApiToken { get; set; } = string.Empty;
    public string SessionType { get; set; } = "helpdesksessao";
    public string PersonType { get; set; } = "cadastrodeparceiroseusuários";
    public string TenantId { get; set; } = "comprover";
    public string AdminPermission { get; set; } = "Administrador";
    public int MaxAgeSeconds { get; set; } = 60;

    // _id dos cadastros que atendem o Help Desk, separados por vírgula. Vazio: ninguém recebe o papel.
    public string SupportAgentIds { get; set; } = string.Empty;

    public bool IsConfigured => DataApiUrl.Length > 0 && ApiToken.Length > 0;

    public bool GrantsSupportAgent(string personId, string? permission) =>
        permission == AdminPermission
        && SupportAgentIds.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Contains(personId);
}
