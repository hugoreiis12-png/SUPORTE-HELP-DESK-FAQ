namespace Comprove.HelpDesk.Api.Auth;

// O Bubble não respondeu (rede, tempo esgotado ou erro dele): o login falha como serviço indisponível, não como 500.
public sealed class BubbleUnavailableException(Exception inner)
    : Exception("Login do Comprove indisponível no momento. Tente novamente em instantes.", inner);
