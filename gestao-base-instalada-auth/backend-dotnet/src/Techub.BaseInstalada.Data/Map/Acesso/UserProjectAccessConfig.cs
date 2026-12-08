// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Acesso;

/// <summary>Mapeamento de <c>user_project_access</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class UserProjectAccessConfig : EntityConfig<UserProjectAccess>
{
    protected override void Map(EntityTypeBuilder<UserProjectAccess> builder)
    {
        builder.ToTable("user_project_access", t =>
        {
            t.HasCheckConstraint("CK_user_project_access_access_type", "[access_type] IN (N'GLOBAL_BU', N'PROJECT_RESTRICTED')");
            t.HasCheckConstraint("chk_user_project_access_scope", "((([access_type] = N'GLOBAL_BU') and ([projeto_id] is null)) or (([access_type] = N'PROJECT_RESTRICTED') and ([projeto_id] is not null)))");
        });

        builder.HasKey(x => x.Id).HasName("PK_user_project_access");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.UserId)
            .HasColumnName("user_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.BusinessUnitId)
            .HasColumnName("business_unit_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.ProjetoId)
            .HasColumnName("projeto_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.AccessType)
            .HasColumnName("access_type")
            .HasColumnType("nvarchar(18)")
            .HasMaxLength(18)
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

        builder.HasIndex(["AccessType"], "idx_user_project_access_access_type");

        builder.HasIndex(["BusinessUnitId"], "idx_user_project_access_bu");

        builder.HasIndex(["DeletedAt"], "idx_user_project_access_deleted_at");

        builder.HasIndex(["ProjetoId"], "idx_user_project_access_projeto");

        builder.HasIndex(["UserId"], "idx_user_project_access_user");

        builder.HasIndex(["UserId", "BusinessUnitId", "ProjetoId", "AccessType"], "ux_user_project_access_active")
            .IsUnique()
            .HasFilter("[projeto_id] IS NOT NULL AND [deleted_at] IS NULL AND [ativo] = 1");

        builder.HasOne<BusinessUnit>().WithMany()
            .HasForeignKey(x => x.BusinessUnitId)
            .HasConstraintName("user_project_access_business_unit_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<Projeto>().WithMany()
            .HasForeignKey(x => x.ProjetoId)
            .HasConstraintName("user_project_access_projeto_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<User>().WithMany()
            .HasForeignKey(x => x.UserId)
            .HasConstraintName("user_project_access_user_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);
    }
}
