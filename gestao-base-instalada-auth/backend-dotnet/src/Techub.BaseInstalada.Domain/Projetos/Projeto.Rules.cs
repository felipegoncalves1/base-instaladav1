using System.Globalization;
using System.Text;
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Projetos;

/// <summary>
/// Situações do projeto (<c>projetos.status</c>), as do Novo OE (bloco B03, PRJ-03): Ativo, Inativo, Bloqueado, Encerrado e Cancelado.
/// <see cref="Concluido"/> e <see cref="Pausado"/> são os valores antigos, que só a conversão da PRJ-03 lê (CONCLUIDO → Encerrado,
/// PAUSADO → Bloqueado).
/// </summary>
public static class ProjetoStatus
{
    public const string Ativo = "ATIVO";
    public const string Inativo = "INATIVO";
    public const string Bloqueado = "BLOQUEADO";
    public const string Encerrado = "ENCERRADO";
    public const string Cancelado = "CANCELADO";

    /// <summary>Valor antigo (o serviço do Node gravava): vira Encerrado na conversão.</summary>
    public const string Concluido = "CONCLUIDO";

    /// <summary>Valor antigo (só o ENUM do MySQL tinha): vira Bloqueado na conversão.</summary>
    public const string Pausado = "PAUSADO";

    public static readonly IReadOnlyList<string> All = [Ativo, Inativo, Bloqueado, Encerrado, Cancelado];

    public static bool IsValid(string? status) => status is not null && All.Contains(status);

    /// <summary>Encerrado e Cancelado: finais, somente leitura.</summary>
    public static bool IsFinal(string? status) => status is Encerrado or Cancelado;

    /// <summary>Rótulo da situação na tela e nas mensagens.</summary>
    public static string Label(string? status) => status switch
    {
        Ativo => "Ativo",
        Inativo => "Inativo",
        Bloqueado => "Bloqueado",
        Encerrado => "Encerrado",
        Cancelado => "Cancelado",
        Concluido => "Concluído",
        Pausado => "Pausado",
        _ => status ?? string.Empty,
    };
}

/// <summary>Origem do projeto (PRJ-01): Interno (tela ou importação feita por usuário) ou Integração (credencial técnica ou Solicitação do OE).</summary>
public static class ProjetoOrigem
{
    public const string Interno = "INTERNO";
    public const string Integracao = "INTEGRACAO";

    public static readonly IReadOnlyList<string> All = [Interno, Integracao];

    public static string Label(string? origem) => origem switch
    {
        Interno => "Interno",
        Integracao => "Integração",
        _ => origem ?? string.Empty,
    };
}

/// <summary>Segmento do projeto (PRJ-01): opcional, Corporativo ou Governo, em lista. Não vai ao Novo OE.</summary>
public static class ProjetoSegmento
{
    public const string Corporativo = "Corporativo";
    public const string Governo = "Governo";

    public static readonly IReadOnlyList<string> All = [Corporativo, Governo];

    /// <summary>
    /// A forma da lista do valor, comparando sem diferenciar maiúsculas e acentos e sem os espaços das pontas ("corporativo" → "Corporativo",
    /// "GOVERNO" → "Governo"); nulo quando o valor está fora da lista (ou vazio).
    /// </summary>
    public static string? NaLista(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var chave = Projeto.Chave(valor.Trim());
        return All.FirstOrDefault(s => Projeto.Chave(s) == chave);
    }
}

/// <summary>Ações de situação do projeto (PRJ-03) e as transições.</summary>
public static class ProjetoAcao
{
    public const string Inativar = "INATIVAR";
    public const string Bloquear = "BLOQUEAR";
    public const string Reativar = "REATIVAR";
    public const string Encerrar = "ENCERRAR";
    public const string Cancelar = "CANCELAR";

    public static readonly IReadOnlyList<string> All = [Inativar, Bloquear, Reativar, Encerrar, Cancelar];

    /// <summary>
    /// As ações que cabem na situação atual (a que não cabe não aparece na tela e é recusada pela rota): Ativo → Inativar, Bloquear, Encerrar,
    /// Cancelar; Inativo ou Bloqueado → Reativar, Encerrar, Cancelar; Encerrado e Cancelado são finais.
    /// </summary>
    public static IReadOnlyList<string> Possiveis(string? status) => status switch
    {
        ProjetoStatus.Ativo => [Inativar, Bloquear, Encerrar, Cancelar],
        ProjetoStatus.Inativo or ProjetoStatus.Bloqueado => [Reativar, Encerrar, Cancelar],
        _ => [],
    };

    /// <summary>A situação de destino da ação.</summary>
    public static string Destino(string acao) => acao switch
    {
        Inativar => ProjetoStatus.Inativo,
        Bloquear => ProjetoStatus.Bloqueado,
        Reativar => ProjetoStatus.Ativo,
        Encerrar => ProjetoStatus.Encerrado,
        Cancelar => ProjetoStatus.Cancelado,
        _ => throw new ArgumentOutOfRangeException(nameof(acao), acao, "Ação de situação desconhecida."),
    };

    /// <summary>Encerrar e cancelar: travados por ciclo não encerrado e por Contrato Ativo; encerram os vínculos de cliente.</summary>
    public static bool Final(string acao) => acao is Encerrar or Cancelar;

    public static string Label(string acao) => acao switch
    {
        Inativar => "Inativar",
        Bloquear => "Bloquear",
        Reativar => "Reativar",
        Encerrar => "Encerrar",
        Cancelar => "Cancelar",
        _ => acao,
    };
}

/// <summary>O tipo do registro novo conferido pela verificação "Projeto aceita inclusão".</summary>
public enum ProjetoInclusaoTipo
{
    Contrato,
    VinculoCliente,
    Ciclo,
}

/// <summary>
/// Verificação "Projeto aceita inclusão" (dona: PRJ-03): só o Projeto Ativo aceita Contrato, Vínculo de Cliente e ciclo novos. A recusa é
/// "O Projeto {código} está {situação} e não aceita {Contrato|Vínculo de Cliente|ciclo} novo.", a mesma em todas as telas e rotas. Exceção
/// (D-005, Q-021 a): o ciclo da Troca Técnica (e da Troca de Endereço) de equipamento já instalado continua aceito no Projeto Inativo ou Bloqueado.
/// </summary>
public static class ProjetoInclusao
{
    /// <summary>Nulo = aceita; senão, a mensagem da recusa.</summary>
    public static string? Recusa(string codigoProjeto, string status, ProjetoInclusaoTipo tipo, bool trocaDeEquipamentoInstalado = false)
    {
        if (status == ProjetoStatus.Ativo) return null;
        if (trocaDeEquipamentoInstalado && tipo == ProjetoInclusaoTipo.Ciclo && status is ProjetoStatus.Inativo or ProjetoStatus.Bloqueado) return null;
        return $"O Projeto {codigoProjeto} está {ProjetoStatus.Label(status)} e não aceita {Nome(tipo)} novo.";
    }

    public static string Nome(ProjetoInclusaoTipo tipo) => tipo switch
    {
        ProjetoInclusaoTipo.Contrato => "Contrato",
        ProjetoInclusaoTipo.VinculoCliente => "Vínculo de Cliente",
        _ => "ciclo",
    };
}

/// <summary>
/// Regras do projeto no modelo do Novo OE (bloco B03, PRJ-01 a PRJ-04): código até 10 caracteres em maiúsculas e nome até 255, os dois únicos na
/// empresa sem diferenciar maiúsculas entre os não excluídos; descrição até 1000; Segmento opcional em lista; Data de Início obrigatória e Data de Fim
/// maior ou igual a ela; origem definida pela aplicação; situação que muda só pelas ações próprias, com justificativa.
/// </summary>
public partial class Projeto
{
    public const int CodigoMaxLength = 10;
    public const int NomeMaxLength = 255;
    public const int DescricaoMaxLength = 1000;
    public const int JustificativaMaxLength = 1000;

    /// <summary>Novo projeto na empresa: Ativo, com a origem informada (textos já validados e aparados; código em maiúsculas).</summary>
    public static Projeto Create(int businessUnitId, string codigo, string nome, string? descricao, string? segmento, DateTime dataInicio,
        DateTime? dataFim, string origem) => new()
    {
        BusinessUnitId = businessUnitId,
        CodigoProjeto = codigo,
        NomeProjeto = nome,
        Descricao = TextoOuNulo(descricao),
        Segmento = TextoOuNulo(segmento),
        DataInicio = dataInicio,
        DataFim = dataFim,
        Status = ProjetoStatus.Ativo,
        Origem = origem,
    };

    /// <summary>Encerrado ou Cancelado: somente leitura.</summary>
    public bool SomenteLeitura => ProjetoStatus.IsFinal(Status);

    /// <summary>Aplica a ação de situação (PRJ-03). Falso = a ação não cabe na situação atual (nada muda).</summary>
    public bool MudarSituacao(string acao)
    {
        if (!ProjetoAcao.Possiveis(Status).Contains(acao)) return false;
        Status = ProjetoAcao.Destino(acao);
        return true;
    }

    /// <summary>Exclusão lógica (PRJ-04): só <c>deleted_at</c>; a situação continua a mesma.</summary>
    public void Excluir(DateTime now) => this.MarkAsDeleted(now);

    /// <summary>
    /// Chave de comparação de código e nome na empresa: sem diferenciar maiúsculas — e, como o índice único do SQL Server com a collation
    /// <c>_CI_AI</c> do banco, sem acento e sem os espaços à direita. A unicidade e os relatórios das conversões comparam por ela.
    /// </summary>
    public static string Chave(string? valor)
    {
        if (string.IsNullOrEmpty(valor)) return string.Empty;
        var decomposed = valor.TrimEnd(' ').Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) builder.Append(c);
        return builder.ToString().Normalize(NormalizationForm.FormC).ToUpperInvariant();
    }

    /// <summary>O <c>(x || '').trim() || null</c>: texto aparado ou nulo.</summary>
    public static string? TextoOuNulo(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }
}
