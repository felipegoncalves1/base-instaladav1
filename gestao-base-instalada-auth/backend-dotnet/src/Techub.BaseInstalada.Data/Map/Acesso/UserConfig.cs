// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Acesso;

/// <summary>Mapeamento de <c>users</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class UserConfig : EntityConfig<User>
{
    protected override void Map(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users", t =>
        {
            t.HasCheckConstraint("CK_users_auth_type", "[auth_type] IN (N'local', N'ad')");
            t.HasCheckConstraint("CK_users_status", "[status] IN (N'PENDENTE', N'ATIVO', N'BLOQUEADO', N'INATIVO')");
        });

        builder.HasKey(x => x.Id).HasName("PK_users");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.Name)
            .HasColumnName("name")
            .HasColumnType("nvarchar(150)")
            .HasMaxLength(150)
            .IsRequired();

        builder.Property(x => x.Email)
            .HasColumnName("email")
            .HasColumnType("nvarchar(150)")
            .HasMaxLength(150)
            .IsRequired();

        builder.Property(x => x.Login)
            .HasColumnName("login")
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.PasswordHash)
            .HasColumnName("password_hash")
            .HasColumnType("nvarchar(255)")
            .HasMaxLength(255)
            .IsRequired(false);

        builder.Property(x => x.PasswordSalt)
            .HasColumnName("password_salt")
            .HasColumnType("nvarchar(255)")
            .HasMaxLength(255)
            .IsRequired(false);

        builder.Property(x => x.AuthType)
            .HasColumnName("auth_type")
            .HasColumnType("nvarchar(5)")
            .HasMaxLength(5)
            .IsRequired()
            .HasDefaultValue("local")
            .ValueGeneratedNever();

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnType("nvarchar(9)")
            .HasMaxLength(9)
            .IsRequired()
            .HasDefaultValue("PENDENTE")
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

        builder.Property(x => x.Position)
            .HasColumnName("position")
            .HasColumnType("nvarchar(100)")
            .HasMaxLength(100)
            .IsRequired(false);

        builder.Property(x => x.Department)
            .HasColumnName("department")
            .HasColumnType("nvarchar(100)")
            .HasMaxLength(100)
            .IsRequired(false);

        builder.Property(x => x.MustChangePassword)
            .HasColumnName("must_change_password")
            .HasColumnType("bit")
            .IsRequired()
            .HasDefaultValue(false)
            .ValueGeneratedNever();

        // Bloco B01 (AJ-USR-01): privilégio de administrador global.
        builder.Property(x => x.IsGlobalAdmin)
            .HasColumnName("is_global_admin")
            .HasColumnType("bit")
            .IsRequired()
            .HasDefaultValue(false)
            .ValueGeneratedNever();

        builder.HasIndex(["Email"], "users_email_unique")
            .IsUnique()
            .HasFilter(null);

        builder.HasIndex(["Login"], "users_login_unique")
            .IsUnique()
            .HasFilter(null);
    }
}
