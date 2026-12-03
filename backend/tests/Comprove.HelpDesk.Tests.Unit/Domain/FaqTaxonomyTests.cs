using Comprove.HelpDesk.Domain.Exceptions;
using Comprove.HelpDesk.Domain.Rules;
using Xunit;

namespace Comprove.HelpDesk.Tests.Unit.Domain;

public sealed class FaqTaxonomyTests
{
    [Theory]
    [InlineData("Notificações & WhatsApp", "Falha de Notificação / WhatsApp")]
    [InlineData("Faturamento & Financeiro", "Erro ao Salvar / Gravar Dados")]
    [InlineData("Outro / Não sei classificar", "Outro (descrever no detalhe)")]
    public void Accepts_the_options_offered_by_the_form(string problemField, string bugType) =>
        FaqTaxonomy.EnsureKnown(problemField, bugType);

    [Fact]
    public void Rejects_a_problem_field_outside_the_list() =>
        Assert.Throws<DomainRuleViolationException>(() =>
            FaqTaxonomy.EnsureKnown("Campo inventado", "Falha de Sincronização"));

    [Fact]
    public void Rejects_a_bug_type_outside_the_list() =>
        Assert.Throws<DomainRuleViolationException>(() =>
            FaqTaxonomy.EnsureKnown("Pedidos do Campo", "Tipo inventado"));
}
