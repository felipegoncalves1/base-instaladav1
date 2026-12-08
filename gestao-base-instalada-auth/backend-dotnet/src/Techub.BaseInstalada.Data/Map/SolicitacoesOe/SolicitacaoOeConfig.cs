using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.SolicitacoesOe;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.SolicitacoesOe;

/// <summary>Trechos comuns dos mapeamentos das Solicitações de Conciliação (bloco B13).</summary>
internal static class SolicitacaoOeMap
{
    public static string In(string column, IEnumerable<string> values) =>
        $"[{column}] IN ({string.Join(", ", values.Select(v => $"N'{v}'"))})";

    public static string NullOrIn(string column, IEnumerable<string> values) => $"[{column}] IS NULL OR {In(column, values)}";

    public static void Id<T>(EntityTypeBuilder<T> builder, string table) where T : Techub.Core.Domain.Entities.Entity<int>
    {
        builder.HasKey(x => x.Id).HasName($"PK_{table}");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("int").IsRequired().UseIdentityColumn();
    }

    public static void Timestamps<T>(EntityTypeBuilder<T> builder) where T : class, Techub.Core.Domain.Entities.IAudited, Techub.Core.Domain.Entities.ISoftDelete
    {
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(0)").IsRequired().HasDefaultValueSql("SYSDATETIME()");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnType("datetime2(0)").IsRequired().HasDefaultValueSql("SYSDATETIME()");
        builder.Property(x => x.DeletedAt).HasColumnName("deleted_at").HasColumnType("datetime2(0)").IsRequired(false);
    }

    public static void BusinessUnit<T>(EntityTypeBuilder<T> builder, string table) where T : class, Techub.Core.Domain.Entities.IBusinessUnitScoped
    {
        builder.Property(x => x.BusinessUnitId).HasColumnName("business_unit_id").HasColumnType("int").IsRequired();
        builder.HasOne<BusinessUnit>().WithMany()
            .HasForeignKey(x => x.BusinessUnitId)
            .HasConstraintName($"{table}_business_unit_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);
    }
}

/// <summary>
/// Mapeamento de <c>oe_solicitacoes</c> (bloco B13 — ABI-01/ABI-02, migration <c>B13_SolicitacoesConciliacaoOe</c>): uma linha por empresa e Nº da
/// solicitação (índice único filtrado pelos não excluídos), com a situação, a versão vigente e os dados da fila copiados da versão vigente. CHECKs das
/// listas fechadas (situação, tipo, conflito e resposta). O ciclo do item principal não tem FK (o identificador vem do OE e é conferido na análise).
/// </summary>
public sealed class SolicitacaoOeConfig : EntityConfig<SolicitacaoOe>
{
    public const string Table = "oe_solicitacoes";

    protected override void Map(EntityTypeBuilder<SolicitacaoOe> builder)
    {
        builder.ToTable(Table, t =>
        {
            t.HasCheckConstraint("CK_oe_solicitacoes_situacao", SolicitacaoOeMap.In("situacao", SolicitacaoOeSituacao.Todas));
            t.HasCheckConstraint("CK_oe_solicitacoes_tipo_operacao", SolicitacaoOeMap.In("tipo_operacao", SolicitacaoOeTipo.Todos));
            t.HasCheckConstraint("CK_oe_solicitacoes_conflito_situacao", SolicitacaoOeMap.NullOrIn("conflito_situacao", SolicitacaoOeConflito.Todos));
            t.HasCheckConstraint("CK_oe_solicitacoes_resposta_situacao", SolicitacaoOeMap.NullOrIn("resposta_situacao", SolicitacaoOeResposta.Todas));
            t.HasCheckConstraint("CK_oe_solicitacoes_versao", "[versao_vigente] >= 1 AND ([versao_decidida] IS NULL OR [versao_decidida] >= 1)");
            // Bloco B14 (ABI-04): a decisão gravada.
            t.HasCheckConstraint("CK_oe_solicitacoes_decisao", SolicitacaoOeMap.NullOrIn("decisao", SolicitacaoOeDecisao.Todas));
        });

        SolicitacaoOeMap.Id(builder, Table);
        SolicitacaoOeMap.BusinessUnit(builder, Table);

        builder.Property(x => x.NumeroSolicitacao).HasColumnName("numero_solicitacao").HasColumnType("nvarchar(60)").HasMaxLength(60).IsRequired();
        builder.Property(x => x.TipoOperacao).HasColumnName("tipo_operacao").HasColumnType("nvarchar(26)").HasMaxLength(26).IsRequired();
        builder.Property(x => x.Situacao).HasColumnName("situacao").HasColumnType("nvarchar(22)").HasMaxLength(22).IsRequired()
            .HasDefaultValue(SolicitacaoOeSituacao.AguardandoAnalise).ValueGeneratedNever();
        builder.Property(x => x.VersaoVigente).HasColumnName("versao_vigente").HasColumnType("int").IsRequired();
        builder.Property(x => x.VersaoDecidida).HasColumnName("versao_decidida").HasColumnType("int").IsRequired(false);
        builder.Property(x => x.AbertaEm).HasColumnName("aberta_em").HasColumnType("datetime2(0)").IsRequired();
        builder.Property(x => x.ResponsavelOeNome).HasColumnName("responsavel_oe_nome").HasColumnType("nvarchar(200)").HasMaxLength(200).IsRequired();
        builder.Property(x => x.ResponsavelOeLogin).HasColumnName("responsavel_oe_login").HasColumnType("nvarchar(120)").HasMaxLength(120).IsRequired();
        builder.Property(x => x.SolicitacaoRelacionada).HasColumnName("solicitacao_relacionada").HasColumnType("nvarchar(60)").HasMaxLength(60).IsRequired(false);
        builder.Property(x => x.Obsoleta).HasColumnName("obsoleta").HasColumnType("bit").IsRequired().HasDefaultValue(false).ValueGeneratedNever();
        builder.Property(x => x.ProjetoCodigo).HasColumnName("projeto_codigo").HasColumnType("nvarchar(30)").HasMaxLength(30).IsRequired(false);
        builder.Property(x => x.NumeroContrato).HasColumnName("numero_contrato").HasColumnType("nvarchar(120)").HasMaxLength(120).IsRequired(false);
        builder.Property(x => x.LojaCodigoTerceiros).HasColumnName("loja_codigo_terceiros").HasColumnType("nvarchar(30)").HasMaxLength(30).IsRequired(false);
        builder.Property(x => x.LojaNome).HasColumnName("loja_nome").HasColumnType("nvarchar(200)").HasMaxLength(200).IsRequired(false);
        builder.Property(x => x.ModeloPartNumber).HasColumnName("modelo_part_number").HasColumnType("nvarchar(120)").HasMaxLength(120).IsRequired(false);
        builder.Property(x => x.NumeroSerieProposto).HasColumnName("numero_serie_proposto").HasColumnType("nvarchar(120)").HasMaxLength(120).IsRequired(false);
        builder.Property(x => x.NumeroSerie).HasColumnName("numero_serie").HasColumnType("nvarchar(120)").HasMaxLength(120).IsRequired(false);
        builder.Property(x => x.CicloId).HasColumnName("ciclo_id").HasColumnType("int").IsRequired(false);
        builder.Property(x => x.IdCicloOe).HasColumnName("id_ciclo_oe").HasColumnType("nvarchar(60)").HasMaxLength(60).IsRequired(false);
        builder.Property(x => x.MotivoReanalise).HasColumnName("motivo_reanalise").HasColumnType("nvarchar(1000)").HasMaxLength(1000).IsRequired(false);
        builder.Property(x => x.SolicitacaoRecusadaId).HasColumnName("solicitacao_recusada_id").HasColumnType("int").IsRequired(false);
        builder.Property(x => x.ConflitoSituacao).HasColumnName("conflito_situacao").HasColumnType("nvarchar(22)").HasMaxLength(22).IsRequired(false);
        builder.Property(x => x.RespostaSituacao).HasColumnName("resposta_situacao").HasColumnType("nvarchar(18)").HasMaxLength(18).IsRequired(false);
        builder.Property(x => x.RespostaEventoId).HasColumnName("resposta_evento_id").HasColumnType("nvarchar(36)").HasMaxLength(36).IsRequired(false);
        builder.Property(x => x.DecididaPor).HasColumnName("decidida_por").HasColumnType("int").IsRequired(false);
        builder.Property(x => x.DecididaEm).HasColumnName("decidida_em").HasColumnType("datetime2(0)").IsRequired(false);
        builder.Property(x => x.MotivoDecisao).HasColumnName("motivo_decisao").HasColumnType("nvarchar(1000)").HasMaxLength(1000).IsRequired(false);
        // Bloco B14 (ABI-03/ABI-04): a decisão, a entrega da resposta ao OE, o resultado da conciliação e a regularização.
        builder.Property(x => x.Decisao).HasColumnName("decisao").HasColumnType("nvarchar(10)").HasMaxLength(10).IsRequired(false);
        builder.Property(x => x.DecisaoEstadoJson).HasColumnName("decisao_estado_json").HasColumnType("nvarchar(max)").IsRequired(false);
        builder.Property(x => x.RespostaEntregueEm).HasColumnName("resposta_entregue_em").HasColumnType("datetime2(0)").IsRequired(false);
        builder.Property(x => x.ConflitoVersaoOe).HasColumnName("conflito_versao_oe").HasColumnType("int").IsRequired(false);
        builder.Property(x => x.ConflitoDivergenciasJson).HasColumnName("conflito_divergencias_json").HasColumnType("nvarchar(max)").IsRequired(false);
        builder.Property(x => x.ConflitoResultadoJson).HasColumnName("conflito_resultado_json").HasColumnType("nvarchar(max)").IsRequired(false);
        builder.Property(x => x.ConflitoAtualizadoEm).HasColumnName("conflito_atualizado_em").HasColumnType("datetime2(0)").IsRequired(false);
        builder.Property(x => x.RegularizadaPor).HasColumnName("regularizada_por").HasColumnType("int").IsRequired(false);
        builder.Property(x => x.RegularizadaEm).HasColumnName("regularizada_em").HasColumnType("datetime2(0)").IsRequired(false);
        builder.Property(x => x.RegularizacaoJustificativa).HasColumnName("regularizacao_justificativa").HasColumnType("nvarchar(1000)").HasMaxLength(1000)
            .IsRequired(false);
        // Bloco B15 (ABI-05): o pedido de correção ao OE e o indicador da versão que chegou depois dele.
        builder.Property(x => x.CorrecaoInconsistencia).HasColumnName("correcao_inconsistencia").HasColumnType("nvarchar(1000)").HasMaxLength(1000)
            .IsRequired(false);
        builder.Property(x => x.CorrecaoOQueCorrigir).HasColumnName("correcao_o_que_corrigir").HasColumnType("nvarchar(1000)").HasMaxLength(1000)
            .IsRequired(false);
        builder.Property(x => x.CorrecaoCamposJson).HasColumnName("correcao_campos_json").HasColumnType("nvarchar(max)").IsRequired(false);
        builder.Property(x => x.CorrecaoSolicitadaPor).HasColumnName("correcao_solicitada_por").HasColumnType("int").IsRequired(false);
        builder.Property(x => x.CorrecaoSolicitadaEm).HasColumnName("correcao_solicitada_em").HasColumnType("datetime2(0)").IsRequired(false);
        builder.Property(x => x.NovaVersaoAposCorrecao).HasColumnName("nova_versao_apos_correcao").HasColumnType("bit").IsRequired().HasDefaultValue(false)
            .ValueGeneratedNever();
        SolicitacaoOeMap.Timestamps(builder);
        builder.Property(x => x.Version).HasColumnName("version").HasColumnType("int").IsRequired().HasDefaultValue(0).ValueGeneratedNever()
            .IsConcurrencyToken();

        builder.HasIndex(["BusinessUnitId", "NumeroSolicitacao"], "ux_oe_solicitacoes_bu_numero").IsUnique().HasFilter("[deleted_at] IS NULL");
        builder.HasIndex(["BusinessUnitId", "Situacao", "AbertaEm"], "idx_oe_solicitacoes_bu_situacao_aberta");
        builder.HasIndex(["BusinessUnitId", "ProjetoCodigo"], "idx_oe_solicitacoes_bu_projeto");
        builder.HasIndex(["BusinessUnitId", "CicloId"], "idx_oe_solicitacoes_bu_ciclo");
        builder.HasIndex(["SolicitacaoRecusadaId"], "oe_solicitacoes_solicitacao_recusada_id_foreign");
        builder.HasIndex(["DecididaPor"], "oe_solicitacoes_decidida_por_foreign");
        builder.HasIndex(["RegularizadaPor"], "oe_solicitacoes_regularizada_por_foreign");
        // Bloco B14: a confirmação de entrega do middleware procura a resposta pelo evento.
        builder.HasIndex(["RespostaEventoId"], "idx_oe_solicitacoes_resposta_evento");
        builder.HasIndex(["CorrecaoSolicitadaPor"], "oe_solicitacoes_correcao_solicitada_por_foreign");

        builder.HasOne<User>().WithMany()
            .HasForeignKey(x => x.CorrecaoSolicitadaPor)
            .HasConstraintName("oe_solicitacoes_correcao_solicitada_por_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<User>().WithMany()
            .HasForeignKey(x => x.RegularizadaPor)
            .HasConstraintName("oe_solicitacoes_regularizada_por_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<SolicitacaoOe>().WithMany()
            .HasForeignKey(x => x.SolicitacaoRecusadaId)
            .HasConstraintName("oe_solicitacoes_solicitacao_recusada_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<User>().WithMany()
            .HasForeignKey(x => x.DecididaPor)
            .HasConstraintName("oe_solicitacoes_decidida_por_foreign")
            .OnDelete(DeleteBehavior.NoAction);
    }
}

/// <summary>
/// Mapeamento de <c>oe_solicitacao_versoes</c> (bloco B13 — ABI-01): cada versão recebida, com os JSONs como chegaram e a resposta do primeiro
/// recebimento. Índice único da chave de idempotência (empresa, Nº e versão) — duas chegadas simultâneas da mesma versão não gravam duas linhas.
/// </summary>
public sealed class SolicitacaoOeVersaoConfig : EntityConfig<SolicitacaoOeVersao>
{
    public const string Table = "oe_solicitacao_versoes";

    protected override void Map(EntityTypeBuilder<SolicitacaoOeVersao> builder)
    {
        builder.ToTable(Table, t =>
        {
            t.HasCheckConstraint("CK_oe_solicitacao_versoes_situacao", SolicitacaoOeMap.In("situacao_versao", SolicitacaoOeVersaoSituacao.Todas));
            t.HasCheckConstraint("CK_oe_solicitacao_versoes_tipo_operacao", SolicitacaoOeMap.In("tipo_operacao", SolicitacaoOeTipo.Todos));
            t.HasCheckConstraint("CK_oe_solicitacao_versoes_versao", "[versao] >= 1");
        });

        SolicitacaoOeMap.Id(builder, Table);
        SolicitacaoOeMap.BusinessUnit(builder, Table);

        builder.Property(x => x.SolicitacaoId).HasColumnName("solicitacao_id").HasColumnType("int").IsRequired();
        builder.Property(x => x.NumeroSolicitacao).HasColumnName("numero_solicitacao").HasColumnType("nvarchar(60)").HasMaxLength(60).IsRequired();
        builder.Property(x => x.Versao).HasColumnName("versao").HasColumnType("int").IsRequired();
        builder.Property(x => x.SituacaoVersao).HasColumnName("situacao_versao").HasColumnType("nvarchar(15)").HasMaxLength(15).IsRequired()
            .HasDefaultValue(SolicitacaoOeVersaoSituacao.Vigente).ValueGeneratedNever();
        builder.Property(x => x.TipoOperacao).HasColumnName("tipo_operacao").HasColumnType("nvarchar(26)").HasMaxLength(26).IsRequired();
        builder.Property(x => x.ResponsavelOeNome).HasColumnName("responsavel_oe_nome").HasColumnType("nvarchar(200)").HasMaxLength(200).IsRequired();
        builder.Property(x => x.ResponsavelOeLogin).HasColumnName("responsavel_oe_login").HasColumnType("nvarchar(120)").HasMaxLength(120).IsRequired();
        builder.Property(x => x.VersaoRegistradaEm).HasColumnName("versao_registrada_em").HasColumnType("datetime2(0)").IsRequired();
        builder.Property(x => x.RecebidaEm).HasColumnName("recebida_em").HasColumnType("datetime2(0)").IsRequired();
        builder.Property(x => x.Justificativa).HasColumnName("justificativa").HasColumnType("nvarchar(2000)").HasMaxLength(2000).IsRequired(false);
        builder.Property(x => x.SolicitacaoRelacionada).HasColumnName("solicitacao_relacionada").HasColumnType("nvarchar(60)").HasMaxLength(60).IsRequired(false);
        builder.Property(x => x.DadosPropostosJson).HasColumnName("dados_propostos_json").HasColumnType("nvarchar(max)").IsRequired();
        builder.Property(x => x.ValoresAnterioresJson).HasColumnName("valores_anteriores_json").HasColumnType("nvarchar(max)").IsRequired(false);
        builder.Property(x => x.CadastrosJson).HasColumnName("cadastros_json").HasColumnType("nvarchar(max)").IsRequired();
        builder.Property(x => x.DocumentosJson).HasColumnName("documentos_json").HasColumnType("nvarchar(max)").IsRequired(false);
        builder.Property(x => x.RespostaStatus).HasColumnName("resposta_status").HasColumnType("int").IsRequired();
        builder.Property(x => x.RespostaJson).HasColumnName("resposta_json").HasColumnType("nvarchar(max)").IsRequired();
        SolicitacaoOeMap.Timestamps(builder);

        builder.HasIndex(["BusinessUnitId", "NumeroSolicitacao", "Versao"], "ux_oe_solicitacao_versoes_chave").IsUnique();
        builder.HasIndex(["SolicitacaoId", "Versao"], "idx_oe_solicitacao_versoes_solicitacao");

        builder.HasOne<SolicitacaoOe>().WithMany()
            .HasForeignKey(x => x.SolicitacaoId)
            .HasConstraintName("oe_solicitacao_versoes_solicitacao_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);
    }
}

/// <summary>Mapeamento de <c>oe_solicitacao_itens</c> (bloco B13 — ABI-01): os Ativos e ciclos de cada versão, sem FK para os identificadores do OE.</summary>
public sealed class SolicitacaoOeItemConfig : EntityConfig<SolicitacaoOeItem>
{
    public const string Table = "oe_solicitacao_itens";

    protected override void Map(EntityTypeBuilder<SolicitacaoOeItem> builder)
    {
        builder.ToTable(Table, t => t.HasCheckConstraint("CK_oe_solicitacao_itens_papel", SolicitacaoOeMap.NullOrIn("papel", SolicitacaoOeItemPapel.Todos)));

        SolicitacaoOeMap.Id(builder, Table);
        SolicitacaoOeMap.BusinessUnit(builder, Table);

        builder.Property(x => x.SolicitacaoId).HasColumnName("solicitacao_id").HasColumnType("int").IsRequired();
        builder.Property(x => x.VersaoId).HasColumnName("versao_id").HasColumnType("int").IsRequired();
        builder.Property(x => x.Versao).HasColumnName("versao").HasColumnType("int").IsRequired();
        builder.Property(x => x.Ordem).HasColumnName("ordem").HasColumnType("int").IsRequired();
        builder.Property(x => x.Papel).HasColumnName("papel").HasColumnType("nvarchar(11)").HasMaxLength(11).IsRequired(false);
        builder.Property(x => x.IdCicloOe).HasColumnName("id_ciclo_oe").HasColumnType("nvarchar(60)").HasMaxLength(60).IsRequired();
        builder.Property(x => x.CicloId).HasColumnName("ciclo_id").HasColumnType("int").IsRequired(false);
        builder.Property(x => x.NumeroSerie).HasColumnName("numero_serie").HasColumnType("nvarchar(120)").HasMaxLength(120).IsRequired();
        builder.Property(x => x.AtivoId).HasColumnName("ativo_id").HasColumnType("int").IsRequired(false);
        SolicitacaoOeMap.Timestamps(builder);

        builder.HasIndex(["SolicitacaoId", "Versao"], "idx_oe_solicitacao_itens_solicitacao");
        builder.HasIndex(["BusinessUnitId", "CicloId"], "idx_oe_solicitacao_itens_bu_ciclo");
        builder.HasIndex(["BusinessUnitId", "NumeroSerie"], "idx_oe_solicitacao_itens_bu_serie");
        builder.HasIndex(["VersaoId"], "oe_solicitacao_itens_versao_id_foreign");

        builder.HasOne<SolicitacaoOe>().WithMany()
            .HasForeignKey(x => x.SolicitacaoId)
            .HasConstraintName("oe_solicitacao_itens_solicitacao_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<SolicitacaoOeVersao>().WithMany()
            .HasForeignKey(x => x.VersaoId)
            .HasConstraintName("oe_solicitacao_itens_versao_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);
    }
}

/// <summary>Mapeamento de <c>oe_solicitacao_dependencias</c> (bloco B13 — ABI-01): o Nº de que a versão depende (a outra pode ainda não ter chegado).</summary>
public sealed class SolicitacaoOeDependenciaConfig : EntityConfig<SolicitacaoOeDependencia>
{
    public const string Table = "oe_solicitacao_dependencias";

    protected override void Map(EntityTypeBuilder<SolicitacaoOeDependencia> builder)
    {
        builder.ToTable(Table, t => t.HasCheckConstraint("CK_oe_solicitacao_dependencias_tipo", SolicitacaoOeMap.In("tipo", SolicitacaoOeDependenciaTipo.Todos)));

        SolicitacaoOeMap.Id(builder, Table);
        SolicitacaoOeMap.BusinessUnit(builder, Table);

        builder.Property(x => x.SolicitacaoId).HasColumnName("solicitacao_id").HasColumnType("int").IsRequired();
        builder.Property(x => x.VersaoId).HasColumnName("versao_id").HasColumnType("int").IsRequired();
        builder.Property(x => x.Versao).HasColumnName("versao").HasColumnType("int").IsRequired();
        builder.Property(x => x.Tipo).HasColumnName("tipo").HasColumnType("nvarchar(11)").HasMaxLength(11).IsRequired();
        builder.Property(x => x.NumeroSolicitacao).HasColumnName("numero_solicitacao").HasColumnType("nvarchar(60)").HasMaxLength(60).IsRequired();
        SolicitacaoOeMap.Timestamps(builder);

        builder.HasIndex(["SolicitacaoId", "Versao"], "idx_oe_solicitacao_dependencias_solicitacao");
        builder.HasIndex(["BusinessUnitId", "NumeroSolicitacao"], "idx_oe_solicitacao_dependencias_bu_numero");
        builder.HasIndex(["VersaoId"], "oe_solicitacao_dependencias_versao_id_foreign");

        builder.HasOne<SolicitacaoOe>().WithMany()
            .HasForeignKey(x => x.SolicitacaoId)
            .HasConstraintName("oe_solicitacao_dependencias_solicitacao_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<SolicitacaoOeVersao>().WithMany()
            .HasForeignKey(x => x.VersaoId)
            .HasConstraintName("oe_solicitacao_dependencias_versao_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);
    }
}
