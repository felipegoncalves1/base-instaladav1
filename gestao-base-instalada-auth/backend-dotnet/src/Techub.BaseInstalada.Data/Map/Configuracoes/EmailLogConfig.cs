// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Configuracoes;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Configuracoes;

/// <summary>Mapeamento de <c>email_logs</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class EmailLogConfig : EntityConfig<EmailLog>
{
    protected override void Map(EntityTypeBuilder<EmailLog> builder)
    {
        builder.ToTable("email_logs", t =>
        {
            t.HasCheckConstraint("CK_email_logs_sent_status", "[sent_status] IN (N'SUCCESS', N'FAILED')");
        });

        builder.HasKey(x => x.Id).HasName("PK_email_logs");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.Recipient)
            .HasColumnName("recipient")
            .HasColumnType("nvarchar(150)")
            .HasMaxLength(150)
            .IsRequired();

        builder.Property(x => x.Subject)
            .HasColumnName("subject")
            .HasColumnType("nvarchar(150)")
            .HasMaxLength(150)
            .IsRequired();

        builder.Property(x => x.TemplateName)
            .HasColumnName("template_name")
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.SentStatus)
            .HasColumnName("sent_status")
            .HasColumnType("nvarchar(7)")
            .HasMaxLength(7)
            .IsRequired();

        builder.Property(x => x.ErrorMessage)
            .HasColumnName("error_message")
            .HasColumnType("nvarchar(max)")
            .IsRequired(false);

        builder.Property(x => x.SentAt)
            .HasColumnName("sent_at")
            .HasColumnType("datetime2(0)")
            .IsRequired(false)
            .HasDefaultValueSql("SYSDATETIME()");
    }
}
