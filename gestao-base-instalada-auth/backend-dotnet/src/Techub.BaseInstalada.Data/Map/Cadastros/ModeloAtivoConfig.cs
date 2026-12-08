// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Cadastros;

/// <summary>Mapeamento de <c>modelos_ativo</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class ModeloAtivoConfig : EntityConfig<ModeloAtivo>
{
    protected override void Map(EntityTypeBuilder<ModeloAtivo> builder)
    {
        builder.ToTable("modelos_ativo", t =>
        {
            t.HasCheckConstraint("CK_modelos_ativo_status", "[status] IN (N'ATIVO', N'INATIVO')");
            // CAT-02: Part Number e Código do Produto obrigatórios nos não excluídos (pela conversão da CAT-05).
            t.HasCheckConstraint("chk_modelos_ativo_pn_codigo_obrigatorios", CatalogoMap.ModeloObrigatoriosSql);
        });

        builder.HasKey(x => x.Id).HasName("PK_modelos_ativo");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.BusinessUnitId)
            .HasColumnName("business_unit_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.FabricanteId)
            .HasColumnName("fabricante_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.TecnologiaId)
            .HasColumnName("tecnologia_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.TipoAtivoId)
            .HasColumnName("tipo_ativo_id")
            .HasColumnType("int")
            .IsRequired();

        // CAT-02: nome até 120, Part Number até 60 e Código do Produto (a coluna codigo_terceiros) até 40 — tamanhos aplicados pela conversão
        // da CAT-05 (o modelo descreve o estado convertido).
        builder.Property(x => x.Nome)
            .HasColumnName("nome")
            .HasColumnType("nvarchar(120)")
            .HasMaxLength(120)
            .IsRequired();

        builder.Property(x => x.PartNumber)
            .HasColumnName("part_number")
            .HasColumnType("nvarchar(60)")
            .HasMaxLength(60)
            .IsRequired(false);

        builder.Property(x => x.CodigoTerceiros)
            .HasColumnName("codigo_terceiros")
            .HasColumnType("nvarchar(40)")
            .HasMaxLength(40)
            .IsRequired(false);

        builder.Property(x => x.Descricao)
            .HasColumnName("descricao")
            .HasColumnType("nvarchar(max)")
            .IsRequired(false);

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnType("nvarchar(7)")
            .HasMaxLength(7)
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

        builder.HasIndex(["BusinessUnitId"], "idx_modelos_ativo_bu");

        builder.HasIndex(["CodigoTerceiros"], "idx_modelos_ativo_codigo_terceiros");

        builder.HasIndex(["DeletedAt"], "idx_modelos_ativo_deleted_at");

        builder.HasIndex(["FabricanteId"], "idx_modelos_ativo_fabricante");

        builder.HasIndex(["PartNumber"], "idx_modelos_ativo_part_number");

        builder.HasIndex(["Status"], "idx_modelos_ativo_status");

        builder.HasIndex(["TecnologiaId"], "idx_modelos_ativo_tecnologia");

        builder.HasIndex(["TipoAtivoId"], "idx_modelos_ativo_tipo");

        builder.HasIndex(["BusinessUnitId", "CodigoTerceiros"], "idx_modelos_bu_codigo_terceiros");

        builder.HasIndex(["BusinessUnitId", "FabricanteId"], "idx_modelos_bu_fabricante");

        builder.HasIndex(["BusinessUnitId", "Nome"], "idx_modelos_bu_nome");

        builder.HasIndex(["BusinessUnitId", "PartNumber"], "idx_modelos_bu_part_number");

        builder.HasIndex(["BusinessUnitId", "TecnologiaId"], "idx_modelos_bu_tecnologia");

        builder.HasIndex(["BusinessUnitId", "TipoAtivoId"], "idx_modelos_bu_tipo");

        // CAT-02: o nome do Modelo pode repetir (saiu o ux_modelos_ativo_bu_nome_active); Part Number e Código do Produto únicos na empresa, inclusive
        // entre os Inativos (o excluído que continua excluído pela CAT-05 fica fora). Criados pela conversão da CAT-05.
        builder.HasIndex(["BusinessUnitId", "PartNumber"], "ux_modelos_ativo_bu_part_number")
            .IsUnique()
            .HasFilter("[deleted_at] IS NULL");

        builder.HasIndex(["BusinessUnitId", "CodigoTerceiros"], "ux_modelos_ativo_bu_codigo_produto")
            .IsUnique()
            .HasFilter("[deleted_at] IS NULL");

        builder.HasOne<BusinessUnit>().WithMany()
            .HasForeignKey(x => x.BusinessUnitId)
            .HasConstraintName("modelos_ativo_business_unit_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<Fabricante>().WithMany()
            .HasForeignKey(x => x.FabricanteId)
            .HasConstraintName("modelos_ativo_fabricante_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<Tecnologia>().WithMany()
            .HasForeignKey(x => x.TecnologiaId)
            .HasConstraintName("modelos_ativo_tecnologia_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<TipoAtivo>().WithMany()
            .HasForeignKey(x => x.TipoAtivoId)
            .HasConstraintName("modelos_ativo_tipo_ativo_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);
    }
}
