// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Ativos;

/// <summary>Mapeamento de <c>ativos</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class AtivoConfig : EntityConfig<Ativo>
{
    protected override void Map(EntityTypeBuilder<Ativo> builder)
    {
        builder.ToTable("ativos", t =>
        {
            // Bloco B10 (ABI-12): só Ativo e Baixado e o número de série até 100 — criados pela migration WITH NOCHECK (as linhas antigas, ainda não
            // convertidas, não são conferidas; as gravações novas são) e conferidos de novo pela própria migration quando a conversão roda.
            t.HasCheckConstraint("CK_ativos_status", "[status] IN (N'ATIVO', N'BAIXADO')");
            t.HasCheckConstraint("chk_ativos_numero_serie_tamanho", "[numero_serie] IS NULL OR LEN([numero_serie]) <= 100");
        });

        builder.HasKey(x => x.Id).HasName("PK_ativos");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.BusinessUnitId)
            .HasColumnName("business_unit_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.CodigoTerceiros)
            .HasColumnName("codigo_terceiros")
            .HasColumnType("nvarchar(120)")
            .HasMaxLength(120)
            .IsRequired(false);

        builder.Property(x => x.Descricao)
            .HasColumnName("descricao")
            .HasColumnType("nvarchar(255)")
            .HasMaxLength(255)
            .IsRequired();

        builder.Property(x => x.NumeroSerie)
            .HasColumnName("numero_serie")
            .HasColumnType("nvarchar(120)")
            .HasMaxLength(120)
            .IsRequired(false);

        builder.Property(x => x.NumeroSerieLogico)
            .HasColumnName("numero_serie_logico")
            .HasColumnType("nvarchar(120)")
            .HasMaxLength(120)
            .IsRequired(false);

        builder.Property(x => x.Patrimonio)
            .HasColumnName("patrimonio")
            .HasColumnType("nvarchar(120)")
            .HasMaxLength(120)
            .IsRequired(false);

        builder.Property(x => x.FabricanteId)
            .HasColumnName("fabricante_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.TecnologiaId)
            .HasColumnName("tecnologia_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.ModeloId)
            .HasColumnName("modelo_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.TipoAtivoId)
            .HasColumnName("tipo_ativo_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnType("nvarchar(13)")
            .HasMaxLength(13)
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

        builder.Property(x => x.EscopoContratadoItemId)
            .HasColumnName("escopo_contratado_item_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.IntegrationImportId)
            .HasColumnName("integration_import_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.OrigemIntegracao)
            .HasColumnName("origem_integracao")
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50)
            .IsRequired(false);

        builder.Property(x => x.Version)
            .HasColumnName("version")
            .HasColumnType("int")
            .IsRequired()
            .HasDefaultValue(0)
            .ValueGeneratedNever()
            .IsConcurrencyToken();

        builder.HasIndex(["FabricanteId"], "ativos_fabricante_id_foreign");

        builder.HasIndex(["ModeloId"], "ativos_modelo_id_foreign");

        builder.HasIndex(["TecnologiaId"], "ativos_tecnologia_id_foreign");

        builder.HasIndex(["TipoAtivoId"], "ativos_tipo_ativo_id_foreign");

        builder.HasIndex(["BusinessUnitId"], "idx_ativos_bu");

        builder.HasIndex(["BusinessUnitId", "CodigoTerceiros"], "idx_ativos_bu_codigo_terceiros");

        builder.HasIndex(["BusinessUnitId", "CreatedAt"], "idx_ativos_bu_created_at");

        builder.HasIndex(["BusinessUnitId", "ModeloId"], "idx_ativos_bu_modelo");

        builder.HasIndex(["BusinessUnitId", "NumeroSerie"], "idx_ativos_bu_numero_serie");

        builder.HasIndex(["BusinessUnitId", "NumeroSerieLogico"], "idx_ativos_bu_numero_serie_logico");

        builder.HasIndex(["BusinessUnitId", "Patrimonio"], "idx_ativos_bu_patrimonio");

        builder.HasIndex(["BusinessUnitId", "Status"], "idx_ativos_bu_status");

        builder.HasIndex(["DeletedAt"], "idx_ativos_deleted_at");

        builder.HasIndex(["Descricao"], "idx_ativos_descricao");

        builder.HasIndex(["BusinessUnitId", "EscopoContratadoItemId"], "idx_ativos_escopo_item");

        builder.HasIndex(["NumeroSerie"], "idx_ativos_numero_serie");

        builder.HasIndex(["NumeroSerieLogico"], "idx_ativos_numero_serie_logico");

        builder.HasIndex(["Patrimonio"], "idx_ativos_patrimonio");

        builder.HasIndex(["Status"], "idx_ativos_status");

        builder.HasIndex(["BusinessUnitId", "NumeroSerie"], "ux_ativos_bu_numero_serie_active")
            .IsUnique()
            .HasFilter("[numero_serie] IS NOT NULL AND [deleted_at] IS NULL");

        builder.HasIndex(["BusinessUnitId", "Patrimonio"], "ux_ativos_bu_patrimonio_active")
            .IsUnique()
            .HasFilter("[patrimonio] IS NOT NULL AND [deleted_at] IS NULL");

        builder.HasOne<BusinessUnit>().WithMany()
            .HasForeignKey(x => x.BusinessUnitId)
            .HasConstraintName("ativos_business_unit_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<Fabricante>().WithMany()
            .HasForeignKey(x => x.FabricanteId)
            .HasConstraintName("ativos_fabricante_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<ModeloAtivo>().WithMany()
            .HasForeignKey(x => x.ModeloId)
            .HasConstraintName("ativos_modelo_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<Tecnologia>().WithMany()
            .HasForeignKey(x => x.TecnologiaId)
            .HasConstraintName("ativos_tecnologia_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<TipoAtivo>().WithMany()
            .HasForeignKey(x => x.TipoAtivoId)
            .HasConstraintName("ativos_tipo_ativo_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);
    }
}
