namespace Comprove.HelpDesk.Contracts.Http;

// Cadastro corrigido pelo próprio usuário. O celular é normalizado no servidor (formato do gateway de mensagens).
public sealed record UpdateProfileRequest(string Name, string Phone);
