// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Clientes;

/// <summary>Mapeamento de <c>cliente_projetos</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class ClienteProjetoConfig : EntityConfig<ClienteProjeto>
{
    protected override void Map(EntityTypeBuilder<ClienteProjeto> builder)
    {
        builder.ToTable("cliente_projetos");

        builder.HasKey(x => x.Id).HasName("PK_cliente_projetos");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.BusinessUnitId)
            .HasColumnName("business_unit_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.ClienteId)
            .HasColumnName("cliente_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.ProjetoId)
            .HasColumnName("projeto_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.Ativo)
            .HasColumnName("ativo")
            .HasColumnType("bit")
            .IsRequired()
            .HasDefaultValue(true)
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

        builder.Property<short?>("active_link_key")
            .HasColumnName("active_link_key")
            .HasColumnType("smallint")
            .HasComputedColumnSql("CASE WHEN [deleted_at] IS NULL AND [ativo] = 1 THEN CAST(1 AS smallint) ELSE NULL END", stored: true);

        builder.HasIndex(["BusinessUnitId"], "idx_cliente_projetos_bu");

        builder.HasIndex(["ClienteId"], "idx_cliente_projetos_cliente");

        builder.HasIndex(["DeletedAt"], "idx_cliente_projetos_deleted_at");

        builder.HasIndex(["ProjetoId"], "idx_cliente_projetos_projeto");

        builder.HasIndex(["BusinessUnitId", "Ativo"], "idx_cp_bu_ativo");

        builder.HasIndex(["BusinessUnitId", "ClienteId"], "idx_cp_bu_cliente");

        builder.HasIndex(["BusinessUnitId", "ProjetoId"], "idx_cp_bu_projeto");

        builder.HasIndex(["BusinessUnitId", "ClienteId", "ProjetoId"], "ux_cliente_projetos_active")
            .IsUnique()
            .HasFilter("[deleted_at] IS NULL AND [ativo] = 1");

        builder.HasOne<BusinessUnit>().WithMany()
            .HasForeignKey(x => x.BusinessUnitId)
            .HasConstraintName("cliente_projetos_business_unit_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<Cliente>().WithMany()
            .HasForeignKey(x => x.ClienteId)
            .HasConstraintName("cliente_projetos_cliente_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<Projeto>().WithMany()
            .HasForeignKey(x => x.ProjetoId)
            .HasConstraintName("cliente_projetos_projeto_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);
    }
}
