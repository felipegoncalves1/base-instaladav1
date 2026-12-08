using Microsoft.EntityFrameworkCore;
using Techub.Core.Application.Abstractions;
using Techub.Core.Data;

namespace Techub.BaseInstalada.Data;

/// <summary>
/// Contexto do banco da Base Instalada (as 39 tabelas do MySQL atual, com os mesmos nomes de tabelas, colunas, índices e
/// FKs). Os mapeamentos ficam em <c>Map/</c> (um por entidade); os filtros globais de BU e de exclusão lógica vêm do
/// <see cref="TechubDbContext"/>.
/// </summary>
public partial class BaseInstaladaDbContext(DbContextOptions<BaseInstaladaDbContext> options, ICurrentBusinessUnit currentBusinessUnit)
    : TechubDbContext(options, currentBusinessUnit)
{
    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        // Constraints de default nomeadas DF_<tabela>_<coluna>, como no generated/mssql.sql do Node.
        modelBuilder.UseNamedDefaultConstraints();

        // Número do código do ciclo (BI-AAAA-NNNNNN), sem reiniciar por ano (ADR-014 / ADR-019). Na carga dos dados do MySQL,
        // reinicie a SEQUENCE com o maior sufixo existente + 1 (docs/carga-ciclo-codigo.sql).
        modelBuilder.HasSequence<long>(CicloCodigoSequence.Name, CicloCodigoSequence.Schema).StartsAt(1).IncrementsBy(1);
    }
}
