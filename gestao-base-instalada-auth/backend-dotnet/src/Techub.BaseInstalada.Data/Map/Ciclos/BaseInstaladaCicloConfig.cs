// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Filiais;
using Techub.BaseInstalada.Domain.Localidades;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Ciclos;

/// <summary>Mapeamento de <c>base_instalada_ciclos</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class BaseInstaladaCicloConfig : EntityConfig<BaseInstaladaCiclo>
{
    protected override void Map(EntityTypeBuilder<BaseInstaladaCiclo> builder)
    {
        builder.ToTable("base_instalada_ciclos", t =>
        {
            // Bloco B11 (ABI-07): os status do OE — Em movimentação entra; o legado Inativo sai (a migration cria o CHECK WITH NOCHECK e o confere de novo
            // quando nenhuma linha o viola: o ciclo Inativo com exclusão lógica não é convertido).
            t.HasCheckConstraint("CK_base_instalada_ciclos_status", "[status] IN (N'PENDENTE', N'EM_IMPLANTACAO', N'ATIVO', N'EM_MOVIMENTACAO', N'EM_PROCESSO_DEVOLUCAO', N'DEVOLVIDO', N'ENCERRADO', N'CANCELADO')");
            t.HasCheckConstraint("CK_base_instalada_ciclos_status_operacional", "[status_operacional] IN (N'BACKUP', N'EM_MANUTENCAO', N'ALOCADO')");
            t.HasCheckConstraint("CK_base_instalada_ciclos_situacao", "[situacao] IN (N'ATIVO', N'ENCERRADO')");
            t.HasCheckConstraint("chk_base_instalada_data_fim_ge_inicio", "(([data_fim] is null) or ([data_fim] >= [data_inicio]))");
            // Bloco B12 (ABI-08/ABI-09): o motivo da movimentação do ciclo novo (coluna nova, nasce vazia — o CHECK vale para todas as linhas).
            t.HasCheckConstraint("CK_base_instalada_ciclos_motivo_movimentacao",
                "[motivo_movimentacao] IN (N'TROCA_ENDERECO', N'DEVOLUCAO_CICLO_NOVO', N'MUDANCA_CONTRATO', N'MUDANCA_PROJETO')");
        });

        builder.HasKey(x => x.Id).HasName("PK_base_instalada_ciclos");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.BusinessUnitId)
            .HasColumnName("business_unit_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.CicloCodigo)
            .HasColumnName("ciclo_codigo")
            .HasColumnType("nvarchar(120)")
            .HasMaxLength(120)
            .IsRequired();

        builder.Property(x => x.AtivoId)
            .HasColumnName("ativo_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.ClienteId)
            .HasColumnName("cliente_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.ProjetoId)
            .HasColumnName("projeto_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.ContratoId)
            .HasColumnName("contrato_id")
            .HasColumnType("int")
            .IsRequired(false);

        // Bloco B11 (ABI-13): o Aditivo (opcional) do Contrato de origem.
        builder.Property(x => x.AditivoId)
            .HasColumnName("aditivo_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.LocalidadeId)
            .HasColumnName("localidade_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.IdPricing)
            .HasColumnName("id_pricing")
            .HasColumnType("nvarchar(120)")
            .HasMaxLength(120)
            .IsRequired(false);

        builder.Property(x => x.NumeroSerialLogico)
            .HasColumnName("numero_serial_logico")
            .HasColumnType("nvarchar(120)")
            .HasMaxLength(120)
            .IsRequired(false);

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnType("nvarchar(21)")
            .HasMaxLength(21)
            .IsRequired()
            .HasDefaultValue("PENDENTE")
            .ValueGeneratedNever();

        builder.Property(x => x.StatusOperacional)
            .HasColumnName("status_operacional")
            .HasColumnType("nvarchar(13)")
            .HasMaxLength(13)
            .IsRequired(false);

        builder.Property(x => x.Monitoramento)
            .HasColumnName("monitoramento")
            .HasColumnType("bit")
            .IsRequired()
            .HasDefaultValue(false)
            .ValueGeneratedNever();

        builder.Property(x => x.MotivoMonitoramento)
            .HasColumnName("motivo_monitoramento")
            .HasColumnType("nvarchar(255)")
            .HasMaxLength(255)
            .IsRequired(false);

        builder.Property(x => x.NfSaida)
            .HasColumnName("nf_saida")
            .HasColumnType("nvarchar(120)")
            .HasMaxLength(120)
            .IsRequired(false);

        builder.Property(x => x.NfSaidaSerie)
            .HasColumnName("nf_saida_serie")
            .HasColumnType("nvarchar(20)")
            .HasMaxLength(20)
            .IsRequired(false);

        builder.Property(x => x.FilialSaidaId)
            .HasColumnName("filial_saida_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.DataNfSaida)
            .HasColumnName("data_nf_saida")
            .HasColumnType("date")
            .IsRequired(false);

        builder.Property(x => x.ChaveAcessoNfSaida)
            .HasColumnName("chave_acesso_nf_saida")
            .HasColumnType("nvarchar(44)")
            .HasMaxLength(44)
            .IsRequired(false);

        builder.Property(x => x.ObservacaoFiscal)
            .HasColumnName("observacao_fiscal")
            .HasColumnType("nvarchar(max)")
            .IsRequired(false);

        builder.Property(x => x.XmlNf)
            .HasColumnName("xml_nf")
            .HasColumnType("nvarchar(max)")
            .IsRequired(false);

        builder.Property(x => x.NfDevolucao)
            .HasColumnName("nf_devolucao")
            .HasColumnType("nvarchar(120)")
            .HasMaxLength(120)
            .IsRequired(false);

        builder.Property(x => x.NfDevolucaoNumero)
            .HasColumnName("nf_devolucao_numero")
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50)
            .IsRequired(false);

        builder.Property(x => x.NfDevolucaoSerie)
            .HasColumnName("nf_devolucao_serie")
            .HasColumnType("nvarchar(10)")
            .HasMaxLength(10)
            .IsRequired(false);

        builder.Property(x => x.NfDevolucaoDataEmissao)
            .HasColumnName("nf_devolucao_data_emissao")
            .HasColumnType("date")
            .IsRequired(false);

        builder.Property(x => x.NfDevolucaoChaveAcesso)
            .HasColumnName("nf_devolucao_chave_acesso")
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50)
            .IsRequired(false);

        builder.Property(x => x.NfDevolucaoXml)
            .HasColumnName("nf_devolucao_xml")
            .HasColumnType("nvarchar(max)")
            .IsRequired(false);

        builder.Property(x => x.NfDevolucaoFilialEntradaId)
            .HasColumnName("nf_devolucao_filial_entrada_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.NfDevolucaoObservacao)
            .HasColumnName("nf_devolucao_observacao")
            .HasColumnType("nvarchar(max)")
            .IsRequired(false);

        builder.Property(x => x.TrocaTecnica)
            .HasColumnName("troca_tecnica")
            .HasColumnType("bit")
            .IsRequired()
            .HasDefaultValue(false)
            .ValueGeneratedNever();

        builder.Property(x => x.CicloSubstitutoId)
            .HasColumnName("ciclo_substituto_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.Observacao)
            .HasColumnName("observacao")
            .HasColumnType("nvarchar(max)")
            .IsRequired(false);

        builder.Property(x => x.Localizacao)
            .HasColumnName("localizacao")
            .HasColumnType("nvarchar(255)")
            .HasMaxLength(255)
            .IsRequired(false);

        builder.Property(x => x.ValorAmortizacao)
            .HasColumnName("valor_amortizacao")
            .HasColumnType("decimal(14,2)")
            .HasPrecision(14, 2)
            .IsRequired(false);

        builder.Property(x => x.ParcelaTotal)
            .HasColumnName("parcela_total")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.ParcelaAtual)
            .HasColumnName("parcela_atual")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.SaldoResidual)
            .HasColumnName("saldo_residual")
            .HasColumnType("decimal(14,2)")
            .HasPrecision(14, 2)
            .IsRequired(false);

        builder.Property(x => x.DataInicio)
            .HasColumnName("data_inicio")
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.DataAtivacao)
            .HasColumnName("data_ativacao")
            .HasColumnType("date")
            .IsRequired(false);

        builder.Property(x => x.DataPrevistaImplantacao)
            .HasColumnName("data_prevista_implantacao")
            .HasColumnType("date")
            .IsRequired(false);

        builder.Property(x => x.DataSolicitacaoDevolucao)
            .HasColumnName("data_solicitacao_devolucao")
            .HasColumnType("date")
            .IsRequired(false);

        builder.Property(x => x.DataDevolucao)
            .HasColumnName("data_devolucao")
            .HasColumnType("date")
            .IsRequired(false);

        builder.Property(x => x.DataCancelamento)
            .HasColumnName("data_cancelamento")
            .HasColumnType("date")
            .IsRequired(false);

        builder.Property(x => x.DataEncerramento)
            .HasColumnName("data_encerramento")
            .HasColumnType("date")
            .IsRequired(false);

        builder.Property(x => x.MotivoDevolucao)
            .HasColumnName("motivo_devolucao")
            .HasColumnType("nvarchar(500)")
            .HasMaxLength(500)
            .IsRequired(false);

        builder.Property(x => x.MotivoCancelamento)
            .HasColumnName("motivo_cancelamento")
            .HasColumnType("nvarchar(500)")
            .HasMaxLength(500)
            .IsRequired(false);

        builder.Property(x => x.MotivoEncerramento)
            .HasColumnName("motivo_encerramento")
            .HasColumnType("nvarchar(500)")
            .HasMaxLength(500)
            .IsRequired(false);

        builder.Property(x => x.JustificativaTransicao)
            .HasColumnName("justificativa_transicao")
            .HasColumnType("nvarchar(max)")
            .IsRequired(false);

        builder.Property(x => x.UltimoStatusEm)
            .HasColumnName("ultimo_status_em")
            .HasColumnType("datetime2(0)")
            .IsRequired(false);

        builder.Property(x => x.UltimoStatusPor)
            .HasColumnName("ultimo_status_por")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.DataFim)
            .HasColumnName("data_fim")
            .HasColumnType("date")
            .IsRequired(false);

        builder.Property(x => x.Situacao)
            .HasColumnName("situacao")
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

        // Bloco B12 (ABI-08/ABI-09): ciclo de origem, motivo da movimentação e Data de Saída da Localidade de Origem.
        builder.Property(x => x.CicloOrigemId)
            .HasColumnName("ciclo_origem_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.MotivoMovimentacao)
            .HasColumnName("motivo_movimentacao")
            .HasColumnType("nvarchar(20)")
            .HasMaxLength(20)
            .IsRequired(false);

        builder.Property(x => x.DataSaidaLocalidadeOrigem)
            .HasColumnName("data_saida_localidade_origem")
            .HasColumnType("date")
            .IsRequired(false);

        builder.Property<short?>("single_active_cycle_key")
            .HasColumnName("single_active_cycle_key")
            .HasColumnType("smallint")
            // Bloco B11 (ABI-07): o ciclo vigente pelo status (Pendente, Em implantação ou Ativo), como o índice único abaixo.
            .HasComputedColumnSql("CASE WHEN [deleted_at] IS NULL AND [situacao] = N'ATIVO' AND [status] IN (N'PENDENTE', N'EM_IMPLANTACAO', N'ATIVO') THEN CAST(1 AS smallint) ELSE NULL END", stored: true);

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

        // Bloco B10 (ABI-14): a versão do ciclo começa em 1 (a migration soma 1 nas existentes).
        builder.Property(x => x.Version)
            .HasColumnName("version")
            .HasColumnType("int")
            .IsRequired()
            .HasDefaultValue(1)
            .ValueGeneratedNever()
            .IsConcurrencyToken();

        builder.HasIndex(["CicloCodigo"], "base_instalada_ciclos_ciclo_codigo_unique")
            .IsUnique()
            .HasFilter(null);

        builder.HasIndex(["CicloSubstitutoId"], "base_instalada_ciclos_ciclo_substituto_id_foreign");

        builder.HasIndex(["AtivoId"], "idx_base_instalada_ciclos_ativo");

        builder.HasIndex(["BusinessUnitId"], "idx_base_instalada_ciclos_bu");

        builder.HasIndex(["ClienteId"], "idx_base_instalada_ciclos_cliente");

        builder.HasIndex(["ContratoId"], "idx_base_instalada_ciclos_contrato");

        builder.HasIndex(["DeletedAt"], "idx_base_instalada_ciclos_deleted_at");

        builder.HasIndex(["ProjetoId"], "idx_base_instalada_ciclos_projeto");

        builder.HasIndex(["Situacao"], "idx_base_instalada_ciclos_situacao");

        builder.HasIndex(["Status"], "idx_base_instalada_ciclos_status");

        builder.HasIndex(["StatusOperacional"], "idx_base_instalada_ciclos_status_operacional");

        builder.HasIndex(["ChaveAcessoNfSaida"], "idx_bic_chave_acesso");

        builder.HasIndex(["CicloCodigo"], "idx_bic_ciclo_codigo");

        builder.HasIndex(["DataInicio"], "idx_bic_data_inicio");

        builder.HasIndex(["DataNfSaida"], "idx_bic_data_nf_saida");

        builder.HasIndex(["FilialSaidaId"], "idx_bic_filial_saida_id");

        builder.HasIndex(["NfSaida"], "idx_bic_nf_saida");

        builder.HasIndex(["NfSaidaSerie"], "idx_bic_nf_saida_serie");

        builder.HasIndex(["BusinessUnitId", "AtivoId"], "idx_ciclos_bu_ativo");

        builder.HasIndex(["BusinessUnitId", "AtivoId", "Status"], "idx_ciclos_bu_ativo_status");

        builder.HasIndex(["BusinessUnitId", "ClienteId"], "idx_ciclos_bu_cliente");

        builder.HasIndex(["BusinessUnitId", "ClienteId", "Status"], "idx_ciclos_bu_cliente_status");

        builder.HasIndex(["BusinessUnitId", "ContratoId"], "idx_ciclos_bu_contrato");

        builder.HasIndex(["BusinessUnitId", "ContratoId", "Status"], "idx_ciclos_bu_contrato_status");

        builder.HasIndex(["BusinessUnitId", "CreatedAt"], "idx_ciclos_bu_created_at");

        builder.HasIndex(["BusinessUnitId", "DataFim"], "idx_ciclos_bu_data_fim");

        builder.HasIndex(["BusinessUnitId", "DataInicio"], "idx_ciclos_bu_data_inicio");

        builder.HasIndex(["BusinessUnitId", "IntegrationImportId"], "idx_ciclos_bu_integration_import");

        builder.HasIndex(["BusinessUnitId", "LocalidadeId"], "idx_ciclos_bu_localidade");

        builder.HasIndex(["BusinessUnitId", "ProjetoId"], "idx_ciclos_bu_projeto");

        builder.HasIndex(["BusinessUnitId", "ProjetoId", "Status"], "idx_ciclos_bu_projeto_status");

        builder.HasIndex(["BusinessUnitId", "Status"], "idx_ciclos_bu_status");

        builder.HasIndex(["BusinessUnitId", "EscopoContratadoItemId"], "idx_ciclos_escopo_item");

        builder.HasIndex(["LocalidadeId"], "idx_ciclos_localidade");

        // Bloco B11 (ABI-07, RN-BI-02 do OE): um ciclo vigente (Pendente, Em implantação ou Ativo) por Ativo — o ciclo Em movimentação, Em processo de
        // devolução, Devolvido, Encerrado ou Cancelado deixa nascer outro. O termo da situação (redundante: a aplicação grava a situação Ativo em todo
        // status não final) garante que o índice nasce na migration mesmo com dado antigo incoerente; o painel da ABI-10 mostra esse dado.
        builder.HasIndex(["AtivoId"], "ux_base_instalada_single_active_cycle")
            .IsUnique()
            .HasFilter("[deleted_at] IS NULL AND [situacao] = N'ATIVO' AND [status] IN (N'PENDENTE', N'EM_IMPLANTACAO', N'ATIVO')");

        builder.HasIndex(["AditivoId"], "idx_base_instalada_ciclos_aditivo");

        builder.HasIndex(["CicloOrigemId"], "idx_base_instalada_ciclos_ciclo_origem");

        builder.HasOne<Ativo>().WithMany()
            .HasForeignKey(x => x.AtivoId)
            .HasConstraintName("base_instalada_ciclos_ativo_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<BusinessUnit>().WithMany()
            .HasForeignKey(x => x.BusinessUnitId)
            .HasConstraintName("base_instalada_ciclos_business_unit_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<BaseInstaladaCiclo>().WithMany()
            .HasForeignKey(x => x.CicloSubstitutoId)
            .HasConstraintName("base_instalada_ciclos_ciclo_substituto_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<BaseInstaladaCiclo>().WithMany()
            .HasForeignKey(x => x.CicloOrigemId)
            .HasConstraintName("base_instalada_ciclos_ciclo_origem_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<Cliente>().WithMany()
            .HasForeignKey(x => x.ClienteId)
            .HasConstraintName("base_instalada_ciclos_cliente_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<Contrato>().WithMany()
            .HasForeignKey(x => x.ContratoId)
            .HasConstraintName("base_instalada_ciclos_contrato_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<Contrato>().WithMany()
            .HasForeignKey(x => x.AditivoId)
            .HasConstraintName("base_instalada_ciclos_aditivo_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<Filial>().WithMany()
            .HasForeignKey(x => x.FilialSaidaId)
            .HasConstraintName("base_instalada_ciclos_filial_saida_id_foreign")
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne<Localidade>().WithMany()
            .HasForeignKey(x => x.LocalidadeId)
            .HasConstraintName("base_instalada_ciclos_localidade_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<Projeto>().WithMany()
            .HasForeignKey(x => x.ProjetoId)
            .HasConstraintName("base_instalada_ciclos_projeto_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);
    }
}
