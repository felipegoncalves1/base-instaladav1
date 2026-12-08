using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Acesso;

/// <summary>
/// Mapeamento de <c>user_sessions</c> (bloco B04, CTX-02): a sessão do servidor com o contexto (empresa e Projeto ativos). Não é
/// <c>IBusinessUnitScoped</c>: é ela que diz a empresa da requisição (lida antes de existir a empresa ativa). As FKs são NO ACTION — o SQL Server
/// recusa dois caminhos de cascata até <c>refresh_tokens</c> (por <c>users</c> e pela sessão), e usuários/empresas/projetos só são excluídos
/// logicamente.
/// </summary>
public sealed class UserSessionConfig : EntityConfig<UserSession>
{
    protected override void Map(EntityTypeBuilder<UserSession> builder)
    {
        builder.ToTable("user_sessions");

        builder.HasKey(x => x.Id).HasName("PK_user_sessions");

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
            .IsRequired(false);

        builder.Property(x => x.ProjetoId)
            .HasColumnName("projeto_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.BusinessUnitStatus)
            .HasColumnName("business_unit_status")
            .HasColumnType("nvarchar(20)")
            .HasMaxLength(20)
            .IsRequired(false);

        builder.Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("datetime2(0)")
            .IsRequired();

        builder.Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("datetime2(0)")
            .IsRequired();

        builder.HasIndex(["UserId"], "user_sessions_user_id_foreign");
        builder.HasIndex(["BusinessUnitId"], "user_sessions_business_unit_id_foreign");
        builder.HasIndex(["ProjetoId"], "user_sessions_projeto_id_foreign");

        builder.HasOne<User>().WithMany()
            .HasForeignKey(x => x.UserId)
            .HasConstraintName("user_sessions_user_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<BusinessUnit>().WithMany()
            .HasForeignKey(x => x.BusinessUnitId)
            .HasConstraintName("user_sessions_business_unit_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<Projeto>().WithMany()
            .HasForeignKey(x => x.ProjetoId)
            .HasConstraintName("user_sessions_projeto_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);
    }
}
