// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Projetos;

/// <summary>
/// Mapeamento de <c>projetos</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>) e, desde a migration
/// <c>B03_Projetos</c> (bloco B03, Épico 2): nome com 255, a origem (INTERNO/INTEGRACAO), as cinco situações do Novo OE e as regras da PRJ-01 no
/// banco para os não excluídos — código até 10, Data de Início obrigatória e nome único na empresa. Estas três e o CHECK final das situações são
/// aplicados pela conversão da PRJ-03, depois do relatório sem pendência (antes dela o banco aceita também as situações antigas); o modelo
/// descreve o estado depois da conversão.
/// </summary>
public sealed class ProjetoConfig : EntityConfig<Projeto>
{
    protected override void Map(EntityTypeBuilder<Projeto> builder)
    {
        builder.ToTable("projetos", t =>
        {
            t.HasCheckConstraint("CK_projetos_status", "[status] IN (N'ATIVO', N'INATIVO', N'BLOQUEADO', N'ENCERRADO', N'CANCELADO')");
            t.HasCheckConstraint("CK_projetos_origem", "[origem] IN (N'INTERNO', N'INTEGRACAO')");
            t.HasCheckConstraint("chk_projetos_data_fim_ge_inicio", "(([data_fim] is null) or ([data_inicio] is null) or ([data_fim] >= [data_inicio]))");
            t.HasCheckConstraint("chk_projetos_codigo_tamanho", "([deleted_at] IS NOT NULL OR DATALENGTH([codigo_projeto]) <= 20)");
            t.HasCheckConstraint("chk_projetos_data_inicio_obrigatoria", "([deleted_at] IS NOT NULL OR [data_inicio] IS NOT NULL)");
        });

        builder.HasKey(x => x.Id).HasName("PK_projetos");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.BusinessUnitId)
            .HasColumnName("business_unit_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.CodigoProjeto)
            .HasColumnName("codigo_projeto")
            .HasColumnType("nvarchar(80)")
            .HasMaxLength(80)
            .IsRequired();

        builder.Property(x => x.NomeProjeto)
            .HasColumnName("nome_projeto")
            .HasColumnType("nvarchar(255)")
            .HasMaxLength(255)
            .IsRequired();

        builder.Property(x => x.Descricao)
            .HasColumnName("descricao")
            .HasColumnType("nvarchar(max)")
            .IsRequired(false);

        builder.Property(x => x.Segmento)
            .HasColumnName("segmento")
            .HasColumnType("nvarchar(120)")
            .HasMaxLength(120)
            .IsRequired(false);

        builder.Property(x => x.DataInicio)
            .HasColumnName("data_inicio")
            .HasColumnType("date")
            .IsRequired(false);

        builder.Property(x => x.DataFim)
            .HasColumnName("data_fim")
            .HasColumnType("date")
            .IsRequired(false);

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnType("nvarchar(9)")
            .HasMaxLength(9)
            .IsRequired()
            .HasDefaultValue("ATIVO")
            .ValueGeneratedNever();

        builder.Property(x => x.Origem)
            .HasColumnName("origem")
            .HasColumnType("nvarchar(10)")
            .HasMaxLength(10)
            .IsRequired()
            .HasDefaultValue("INTERNO")
            .ValueGeneratedNever();

        builder.Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("datetime2(0)")
            .IsRequired()
            .HasDefaultValueSql("SYSDATETIME()");

        builder.Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("datetime2(0)")
            .IsRequired()
            .HasDefaultValueSql("SYSDATETIME()");

        builder.Property(x => x.DeletedAt)
            .HasColumnName("deleted_at")
            .HasColumnType("datetime2(0)")
            .IsRequired(false);

        builder.Property<short?>("active_unique_key")
            .HasColumnName("active_unique_key")
            .HasColumnType("smallint")
            .HasComputedColumnSql("CASE WHEN [deleted_at] IS NULL THEN CAST(1 AS smallint) ELSE NULL END", stored: true);

        builder.Property(x => x.Version)
            .HasColumnName("version")
            .HasColumnType("int")
            .IsRequired()
            .HasDefaultValue(0)
            .ValueGeneratedNever()
            .IsConcurrencyToken();

        builder.HasIndex(["BusinessUnitId"], "idx_projetos_bu");

        builder.HasIndex(["BusinessUnitId", "CodigoProjeto"], "idx_projetos_bu_codigo_projeto");

        builder.HasIndex(["BusinessUnitId", "DataInicio"], "idx_projetos_bu_data_inicio");

        builder.HasIndex(["BusinessUnitId", "NomeProjeto"], "idx_projetos_bu_nome");

        builder.HasIndex(["BusinessUnitId", "Status"], "idx_projetos_bu_status");

        builder.HasIndex(["CodigoProjeto"], "idx_projetos_codigo");

        builder.HasIndex(["DeletedAt"], "idx_projetos_deleted_at");

        builder.HasIndex(["NomeProjeto"], "idx_projetos_nome");

        builder.HasIndex(["Status"], "idx_projetos_status");

        builder.HasIndex(["BusinessUnitId", "CodigoProjeto"], "ux_projetos_bu_codigo_active")
            .IsUnique()
            .HasFilter("[deleted_at] IS NULL");

        // Nome único na empresa entre os não excluídos (sem caixa nem acento, pela collation): criado pela conversão da PRJ-03.
        builder.HasIndex(["BusinessUnitId", "NomeProjeto"], "ux_projetos_bu_nome_active")
            .IsUnique()
            .HasFilter("[deleted_at] IS NULL");

        builder.HasOne<BusinessUnit>().WithMany()
            .HasForeignKey(x => x.BusinessUnitId)
            .HasConstraintName("projetos_business_unit_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);
    }
}
