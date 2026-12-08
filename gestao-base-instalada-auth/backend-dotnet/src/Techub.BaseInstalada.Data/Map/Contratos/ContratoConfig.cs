// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Contratos;

/// <summary>Mapeamento de <c>contratos</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class ContratoConfig : EntityConfig<Contrato>
{
    protected override void Map(EntityTypeBuilder<Contrato> builder)
    {
        builder.ToTable("contratos", t =>
        {
            t.HasCheckConstraint("CK_contratos_tipo", "[tipo] IN (N'CONTRATO', N'ADITIVO')");
            t.HasCheckConstraint("CK_contratos_status", "[status] IN (N'ATIVO', N'INATIVO', N'ENCERRADO', N'CANCELADO')");
            t.HasCheckConstraint("chk_contratos_data_fim_ge_inicio", "(([data_fim] is null) or ([data_inicio] is null) or ([data_fim] >= [data_inicio]))");
            // Bloco B10 (ABI-12): o número do Contrato até 50 (WITH NOCHECK pela migration, como os CHECKs novos de ativos).
            t.HasCheckConstraint("chk_contratos_numero_tamanho", "LEN([numero_contrato]) <= 50");
            // Bloco B11 (ABI-13): só o Aditivo tem Contrato pai, e não é ele mesmo.
            t.HasCheckConstraint("chk_contratos_pai_do_aditivo", "[contrato_pai_id] IS NULL OR ([tipo] = N'ADITIVO' AND [contrato_pai_id] <> [id])");
        });

        builder.HasKey(x => x.Id).HasName("PK_contratos");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.BusinessUnitId)
            .HasColumnName("business_unit_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.ProjetoId)
            .HasColumnName("projeto_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.NumeroContrato)
            .HasColumnName("numero_contrato")
            .HasColumnType("nvarchar(120)")
            .HasMaxLength(120)
            .IsRequired();

        builder.Property(x => x.Tipo)
            .HasColumnName("tipo")
            .HasColumnType("nvarchar(8)")
            .HasMaxLength(8)
            .IsRequired()
            .HasDefaultValue("CONTRATO")
            .ValueGeneratedNever();

        // Bloco B11 (ABI-13): o Contrato pai do Aditivo.
        builder.Property(x => x.ContratoPaiId)
            .HasColumnName("contrato_pai_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.Descricao)
            .HasColumnName("descricao")
            .HasColumnType("nvarchar(max)")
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

        builder.HasIndex(["BusinessUnitId"], "idx_contratos_bu");

        builder.HasIndex(["BusinessUnitId", "DataFim"], "idx_contratos_bu_data_fim");

        builder.HasIndex(["BusinessUnitId", "DataInicio"], "idx_contratos_bu_data_inicio");

        builder.HasIndex(["BusinessUnitId", "NumeroContrato"], "idx_contratos_bu_numero");

        builder.HasIndex(["BusinessUnitId", "ProjetoId"], "idx_contratos_bu_projeto");

        builder.HasIndex(["BusinessUnitId", "Status"], "idx_contratos_bu_status");

        builder.HasIndex(["BusinessUnitId", "Tipo"], "idx_contratos_bu_tipo");

        builder.HasIndex(["DeletedAt"], "idx_contratos_deleted_at");

        builder.HasIndex(["NumeroContrato"], "idx_contratos_numero");

        builder.HasIndex(["ProjetoId"], "idx_contratos_projeto");

        builder.HasIndex(["Status"], "idx_contratos_status");

        builder.HasIndex(["BusinessUnitId", "ProjetoId", "NumeroContrato"], "ux_contratos_bu_projeto_numero_active")
            .IsUnique()
            .HasFilter("[deleted_at] IS NULL");

        builder.HasOne<BusinessUnit>().WithMany()
            .HasForeignKey(x => x.BusinessUnitId)
            .HasConstraintName("contratos_business_unit_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<Projeto>().WithMany()
            .HasForeignKey(x => x.ProjetoId)
            .HasConstraintName("contratos_projeto_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(["ContratoPaiId"], "idx_contratos_contrato_pai");

        builder.HasOne<Contrato>().WithMany()
            .HasForeignKey(x => x.ContratoPaiId)
            .HasConstraintName("contratos_contrato_pai_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);
    }
}
