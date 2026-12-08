namespace Techub.BaseInstalada.Application.Acesso;

/// <summary>
/// Marca a classe que lê ou grava o catálogo de equipamentos de outras empresas na réplica do catálogo (CAT-03/CAT-04) — a única exceção ao
/// filtro e à conferência da empresa (CTX-06). Os testes de isolamento reconhecem as leituras do catálogo de outra empresa só nas classes com esta
/// marca; fora delas, o build é reprovado.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false)]
public sealed class ReplicaDoCatalogoAttribute(string motivo) : Attribute
{
    public string Motivo { get; } = motivo;
}
