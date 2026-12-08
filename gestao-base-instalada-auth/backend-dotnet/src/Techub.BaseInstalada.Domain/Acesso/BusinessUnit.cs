// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Acesso;

/// <summary>
/// Tabela <c>business_units</c>: a Empresa (Tenant do Novo OE) desde o bloco B01. O nome técnico continua <c>business_units</c>
/// (Anexo A, item 10); as telas dizem "Empresa". Regras em <c>BusinessUnit.Rules.cs</c>.
/// </summary>
public partial class BusinessUnit : Entity<int>, IAudited, ISoftDelete, IVersioned
{
    /// <summary>Nome da Empresa (até 255; pode repetir).</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Código da Empresa (até 10 alfanuméricos em maiúsculas nas empresas novas; a coluna continua com 20 por causa das BUs antigas).</summary>
    public string Code { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }

    /// <summary>Razão Social (vazia nas empresas convertidas até o administrador global completar — EMP-05).</summary>
    public string? RazaoSocial { get; set; }

    /// <summary>CNPJ sem máscara, letras em maiúsculas (numérico ou alfanumérico). Vazio só nas convertidas; depois de gravado não muda.</summary>
    public string? Cnpj { get; set; }

    public string? Descricao { get; set; }

    /// <summary>
    /// Data de Início de Vigência (coluna DATE). Obrigatória no cadastro e na edição; vazia só na BU antiga ainda não convertida — a conversão
    /// (EMP-05) grava a data de cadastro da BU.
    /// </summary>
    public DateTime? DataInicioVigencia { get; set; }

    /// <summary>Data de Fim de Vigência (vazia = indeterminada; só informativa).</summary>
    public DateTime? DataFimVigencia { get; set; }

    /// <summary>Administrador da Empresa (só informativo: não concede permissão).</summary>
    public int? AdministradorUserId { get; set; }

    /// <summary>Situação: <see cref="EmpresaStatus"/> (Ativa, Bloqueada, Inativa ou Encerrada).</summary>
    public string Status { get; set; } = EmpresaStatus.Ativa;

    public int Version { get; set; } = 0;
}
