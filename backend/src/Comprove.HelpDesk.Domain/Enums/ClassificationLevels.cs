namespace Comprove.HelpDesk.Domain.Enums;

// Pontuação da classificação determinística (ADR-007). O valor do enum é o peso.
public enum ImpactLevel
{
    Alto = 3,
    Medio = 2,
    Baixo = 1
}

public enum ScopeLevel
{
    Alto = 3,
    Medio = 2,
    Baixo = 1
}

public enum FrequencyLevel
{
    Alta = 2,
    Media = 1,
    Baixa = 0
}
