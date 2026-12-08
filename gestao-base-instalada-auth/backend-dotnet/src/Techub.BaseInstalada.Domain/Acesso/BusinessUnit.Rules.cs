namespace Techub.BaseInstalada.Domain.Acesso;

/// <summary>Situações da Empresa (<c>business_units.status</c>, EMP-03).</summary>
public static class EmpresaStatus
{
    public const string Ativa = "ATIVA";
    public const string Bloqueada = "BLOQUEADA";
    public const string Inativa = "INATIVA";
    public const string Encerrada = "ENCERRADA";

    public static readonly IReadOnlyList<string> All = [Ativa, Bloqueada, Inativa, Encerrada];

    public static bool IsValid(string? status) => status is not null && All.Contains(status, StringComparer.Ordinal);

    /// <summary>Rótulo da tela e das mensagens ("Ativa", "Bloqueada"...).</summary>
    public static string Label(string status) => status switch
    {
        Ativa => "Ativa",
        Bloqueada => "Bloqueada",
        Inativa => "Inativa",
        Encerrada => "Encerrada",
        _ => status,
    };
}

/// <summary>Ações de situação da Empresa (EMP-03): de → para.</summary>
public static class EmpresaAcao
{
    public const string Bloquear = "BLOQUEAR";
    public const string Inativar = "INATIVAR";
    public const string Reativar = "REATIVAR";
    public const string Encerrar = "ENCERRAR";

    public static readonly IReadOnlyList<string> All = [Bloquear, Inativar, Reativar, Encerrar];

    private static readonly Dictionary<string, (string[] De, string Para)> Transicoes = new(StringComparer.Ordinal)
    {
        [Bloquear] = ([EmpresaStatus.Ativa, EmpresaStatus.Inativa], EmpresaStatus.Bloqueada),
        [Inativar] = ([EmpresaStatus.Ativa, EmpresaStatus.Bloqueada], EmpresaStatus.Inativa),
        [Reativar] = ([EmpresaStatus.Bloqueada, EmpresaStatus.Inativa], EmpresaStatus.Ativa),
        [Encerrar] = ([EmpresaStatus.Ativa, EmpresaStatus.Bloqueada, EmpresaStatus.Inativa], EmpresaStatus.Encerrada),
    };

    public static bool IsValid(string? acao) => acao is not null && Transicoes.ContainsKey(acao);

    /// <summary>Situação de destino da ação a partir da atual; nulo = a transição não cabe na situação atual.</summary>
    public static string? Destino(string acao, string situacaoAtual) =>
        Transicoes.TryGetValue(acao, out var t) && t.De.Contains(situacaoAtual, StringComparer.Ordinal) ? t.Para : null;

    /// <summary>Ações possíveis na situação atual, na ordem da tela (a Encerrada não tem nenhuma).</summary>
    public static IReadOnlyList<string> Possiveis(string situacaoAtual) =>
        All.Where(a => Destino(a, situacaoAtual) is not null).ToList();

    /// <summary>A inativação e o encerramento conferem a trava (cadastros ativos ou ciclos não encerrados).</summary>
    public static bool TemTrava(string acao) => acao is Inativar or Encerrar;

    /// <summary>"inativada" / "encerrada" (mensagem da trava).</summary>
    public static string Participio(string acao) => acao == Encerrar ? "encerrada" : "inativada";
}

/// <summary>
/// "Empresa disponível para o usuário" (EMP-03, usada pelo contexto da sessão): para o administrador global, toda empresa Ativa e, só para
/// consulta, a Inativa e a Encerrada; para os demais, a empresa Ativa em que o usuário tem vínculo vigente. A Bloqueada não está disponível
/// para ninguém.
/// </summary>
public readonly record struct EmpresaDisponibilidade(bool Disponivel, bool SomenteConsulta)
{
    public static readonly EmpresaDisponibilidade Indisponivel = new(false, false);

    public static EmpresaDisponibilidade Avaliar(string status, bool administradorGlobal, bool temVinculoVigente) => status switch
    {
        EmpresaStatus.Ativa when administradorGlobal || temVinculoVigente => new(true, false),
        EmpresaStatus.Inativa or EmpresaStatus.Encerrada when administradorGlobal => new(true, true),
        _ => Indisponivel,
    };

    /// <summary>"Empresa Inativa: somente consulta." (gravação recusada no contexto só de consulta — Anexo A, item 1).</summary>
    public static string MensagemSomenteConsulta(string status) => $"Empresa {EmpresaStatus.Label(status)}: somente consulta.";
}

/// <summary>Regras do cadastro da Empresa (EMP-01/EMP-02).</summary>
public partial class BusinessUnit
{
    public const int CodigoMaxLength = 10;
    public const int NomeMaxLength = 255;
    public const int RazaoSocialMaxLength = 255;
    public const int DescricaoMaxLength = 1000;
    public const int JustificativaMaxLength = 1000;

    public bool IsEncerrada => Status == EmpresaStatus.Encerrada;

    /// <summary>Código só com letras A-Z/a-z e dígitos 0-9 (ASCII), sem espaço nem pontuação.</summary>
    public static bool CodigoAlfanumerico(string codigo) => codigo.Length > 0 && codigo.All(char.IsAsciiLetterOrDigit);

    /// <summary>Código gravado: em maiúsculas (invariante).</summary>
    public static string NormalizarCodigo(string codigo) => codigo.ToUpperInvariant();
}
