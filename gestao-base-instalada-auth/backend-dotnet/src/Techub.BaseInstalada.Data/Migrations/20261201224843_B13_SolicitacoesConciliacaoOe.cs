using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Techub.BaseInstalada.Data.Migrations
{
    /// <summary>
    /// Bloco B13 (Épico 5, ABI.1 — ABI-01 e ABI-02): as Solicitações de Conciliação do Novo OE.
    /// <list type="bullet">
    /// <item><b>Esquema:</b> <c>oe_solicitacoes</c> (uma por empresa e Nº, com a situação, a versão vigente e os dados da fila), <c>oe_solicitacao_versoes</c>
    /// (cada versão com os JSONs e a resposta do primeiro recebimento; índice único da idempotência: empresa, Nº e versão), <c>oe_solicitacao_itens</c>
    /// (Ativos e ciclos de cada versão, sem FK para os identificadores do OE) e <c>oe_solicitacao_dependencias</c>. Tabelas novas e vazias: os CHECKs das
    /// listas fechadas valem para todas as linhas (sem WITH NOCHECK). Sem DDL pela aplicação.</item>
    /// <item><b>Catálogo de permissões:</b> o módulo novo <c>solicitacoes_oe</c> (ABI-02) e o papel Administrador com todas as ações nele (trilha
    /// <c>alteracao_papel_permissao</c>), como o B07 e o B10. Operador e Visualizador não recebem nada.</item>
    /// </list>
    /// A configuração da integração com o OE (ABI-01) fica em <c>system_configs</c> (chaves <c>OE_*</c>, gravadas pela tela do administrador global): sem
    /// tabela nova e sem dado na migration. Caminho da recarga do MySQL inalterado (as tabelas novas não existem no MySQL).
    /// </summary>
    public partial class B13_SolicitacoesConciliacaoOe : Migration
    {
        /// <summary>O módulo <c>solicitacoes_oe</c> no catálogo e o papel Administrador com todas as ações nele (trilha <c>alteracao_papel_permissao</c>).</summary>
        public const string CatalogoSolicitacoesOeSql = """
            IF NOT EXISTS (SELECT 1 FROM [dbo].[permissions] WHERE [module_name] = N'solicitacoes_oe')
                INSERT INTO [dbo].[permissions] ([module_name], [description], [created_at], [updated_at])
                VALUES (N'solicitacoes_oe', N'Permissoes de acesso ao modulo solicitacoes_oe', SYSDATETIME(), SYSDATETIME());
            ELSE
                UPDATE [dbo].[permissions] SET [deleted_at] = NULL, [updated_at] = SYSDATETIME()
                WHERE [module_name] = N'solicitacoes_oe' AND [deleted_at] IS NOT NULL;

            DECLARE @permissao int = (SELECT TOP 1 [id] FROM [dbo].[permissions] WHERE [module_name] = N'solicitacoes_oe' ORDER BY [id]);
            DECLARE @administrador bigint = (SELECT TOP 1 [id] FROM [dbo].[roles] WHERE [name] = N'Administrador' AND [deleted_at] IS NULL ORDER BY [id]);
            IF @administrador IS NOT NULL AND @permissao IS NOT NULL
            BEGIN
                IF EXISTS (SELECT 1 FROM [dbo].[role_permissions]
                           WHERE [role_id] = @administrador AND [permission_id] = @permissao AND [deleted_at] IS NULL)
                    UPDATE [dbo].[role_permissions]
                    SET [can_create] = 1, [can_read] = 1, [can_update] = 1, [can_delete] = 1, [updated_at] = SYSDATETIME()
                    WHERE [role_id] = @administrador AND [permission_id] = @permissao AND [deleted_at] IS NULL;
                ELSE
                    INSERT INTO [dbo].[role_permissions] ([role_id], [permission_id], [can_create], [can_read], [can_update], [can_delete], [created_at], [updated_at])
                    VALUES (@administrador, @permissao, 1, 1, 1, 1, SYSDATETIME(), SYSDATETIME());

                INSERT INTO [dbo].[audit_logs] ([actor_user_id], [business_unit_id], [target_user_id], [action], [entity], [record_id], [result],
                                                [old_values], [new_values], [created_at])
                VALUES (NULL, NULL, NULL, N'alteracao_papel_permissao', N'role_permissions', CAST(@administrador AS int), N'SUCCESS', NULL,
                        N'{"module_name":"solicitacoes_oe","can_create":true,"can_read":true,"can_update":true,"can_delete":true,"origem":"migracao_b13"}',
                        SYSDATETIME());
            END
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "oe_solicitacoes",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    numero_solicitacao = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    tipo_operacao = table.Column<string>(type: "nvarchar(26)", maxLength: 26, nullable: false),
                    situacao = table.Column<string>(type: "nvarchar(22)", maxLength: 22, nullable: false, defaultValue: "AGUARDANDO_ANALISE")
                        .Annotation("Relational:DefaultConstraintName", "DF_oe_solicitacoes_situacao"),
                    versao_vigente = table.Column<int>(type: "int", nullable: false),
                    versao_decidida = table.Column<int>(type: "int", nullable: true),
                    aberta_em = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    responsavel_oe_nome = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    responsavel_oe_login = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    solicitacao_relacionada = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    obsoleta = table.Column<bool>(type: "bit", nullable: false, defaultValue: false)
                        .Annotation("Relational:DefaultConstraintName", "DF_oe_solicitacoes_obsoleta"),
                    projeto_codigo = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    numero_contrato = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    loja_codigo_terceiros = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    loja_nome = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    modelo_part_number = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    numero_serie_proposto = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    numero_serie = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    ciclo_id = table.Column<int>(type: "int", nullable: true),
                    id_ciclo_oe = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    motivo_reanalise = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    solicitacao_recusada_id = table.Column<int>(type: "int", nullable: true),
                    conflito_situacao = table.Column<string>(type: "nvarchar(22)", maxLength: 22, nullable: true),
                    resposta_situacao = table.Column<string>(type: "nvarchar(18)", maxLength: 18, nullable: true),
                    resposta_evento_id = table.Column<string>(type: "nvarchar(36)", maxLength: 36, nullable: true),
                    decidida_por = table.Column<int>(type: "int", nullable: true),
                    decidida_em = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    motivo_decisao = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_oe_solicitacoes_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_oe_solicitacoes_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    version = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                        .Annotation("Relational:DefaultConstraintName", "DF_oe_solicitacoes_version")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_oe_solicitacoes", x => x.id);
                    table.CheckConstraint("CK_oe_solicitacoes_conflito_situacao", "[conflito_situacao] IS NULL OR [conflito_situacao] IN (N'EM_CONCILIACAO', N'CONCILIADO', N'PENDENTE_REGULARIZACAO')");
                    table.CheckConstraint("CK_oe_solicitacoes_resposta_situacao", "[resposta_situacao] IS NULL OR [resposta_situacao] IN (N'AGUARDANDO_ENTREGA', N'ACEITA_MIDDLEWARE', N'ENTREGUE_OE', N'FALHA_ENTREGA')");
                    table.CheckConstraint("CK_oe_solicitacoes_situacao", "[situacao] IN (N'AGUARDANDO_ANALISE', N'EM_REANALISE', N'AGUARDANDO_CORRECAO_OE', N'CONFIRMADA', N'RECUSADA', N'CONFLITO_VERSAO')");
                    table.CheckConstraint("CK_oe_solicitacoes_tipo_operacao", "[tipo_operacao] IN (N'INCLUSAO_CICLO', N'MUDANCA_STATUS', N'DEVOLUCAO', N'ENCERRAMENTO', N'CANCELAMENTO', N'TROCA_TECNICA', N'RETIRADA_COBRANCA', N'CORRECAO_DADOS', N'MUDANCA_VINCULO', N'TROCA_ENDERECO', N'DESISTENCIA_TROCA_ENDERECO')");
                    table.CheckConstraint("CK_oe_solicitacoes_versao", "[versao_vigente] >= 1 AND ([versao_decidida] IS NULL OR [versao_decidida] >= 1)");
                    table.ForeignKey(
                        name: "oe_solicitacoes_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "oe_solicitacoes_decidida_por_foreign",
                        column: x => x.decidida_por,
                        principalTable: "users",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "oe_solicitacoes_solicitacao_recusada_id_foreign",
                        column: x => x.solicitacao_recusada_id,
                        principalTable: "oe_solicitacoes",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "oe_solicitacao_versoes",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    solicitacao_id = table.Column<int>(type: "int", nullable: false),
                    numero_solicitacao = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    versao = table.Column<int>(type: "int", nullable: false),
                    situacao_versao = table.Column<string>(type: "nvarchar(15)", maxLength: 15, nullable: false, defaultValue: "VIGENTE")
                        .Annotation("Relational:DefaultConstraintName", "DF_oe_solicitacao_versoes_situacao_versao"),
                    tipo_operacao = table.Column<string>(type: "nvarchar(26)", maxLength: 26, nullable: false),
                    responsavel_oe_nome = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    responsavel_oe_login = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    versao_registrada_em = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    recebida_em = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    justificativa = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    solicitacao_relacionada = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    dados_propostos_json = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    valores_anteriores_json = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    cadastros_json = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    documentos_json = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    resposta_status = table.Column<int>(type: "int", nullable: false),
                    resposta_json = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_oe_solicitacao_versoes_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_oe_solicitacao_versoes_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_oe_solicitacao_versoes", x => x.id);
                    table.CheckConstraint("CK_oe_solicitacao_versoes_situacao", "[situacao_versao] IN (N'VIGENTE', N'SUBSTITUIDA', N'CONFLITO_VERSAO')");
                    table.CheckConstraint("CK_oe_solicitacao_versoes_tipo_operacao", "[tipo_operacao] IN (N'INCLUSAO_CICLO', N'MUDANCA_STATUS', N'DEVOLUCAO', N'ENCERRAMENTO', N'CANCELAMENTO', N'TROCA_TECNICA', N'RETIRADA_COBRANCA', N'CORRECAO_DADOS', N'MUDANCA_VINCULO', N'TROCA_ENDERECO', N'DESISTENCIA_TROCA_ENDERECO')");
                    table.CheckConstraint("CK_oe_solicitacao_versoes_versao", "[versao] >= 1");
                    table.ForeignKey(
                        name: "oe_solicitacao_versoes_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "oe_solicitacao_versoes_solicitacao_id_foreign",
                        column: x => x.solicitacao_id,
                        principalTable: "oe_solicitacoes",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "oe_solicitacao_dependencias",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    solicitacao_id = table.Column<int>(type: "int", nullable: false),
                    versao_id = table.Column<int>(type: "int", nullable: false),
                    versao = table.Column<int>(type: "int", nullable: false),
                    tipo = table.Column<string>(type: "nvarchar(11)", maxLength: 11, nullable: false),
                    numero_solicitacao = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_oe_solicitacao_dependencias_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_oe_solicitacao_dependencias_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_oe_solicitacao_dependencias", x => x.id);
                    table.CheckConstraint("CK_oe_solicitacao_dependencias_tipo", "[tipo] IN (N'DEPENDENCIA', N'RELACIONADA')");
                    table.ForeignKey(
                        name: "oe_solicitacao_dependencias_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "oe_solicitacao_dependencias_solicitacao_id_foreign",
                        column: x => x.solicitacao_id,
                        principalTable: "oe_solicitacoes",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "oe_solicitacao_dependencias_versao_id_foreign",
                        column: x => x.versao_id,
                        principalTable: "oe_solicitacao_versoes",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "oe_solicitacao_itens",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    solicitacao_id = table.Column<int>(type: "int", nullable: false),
                    versao_id = table.Column<int>(type: "int", nullable: false),
                    versao = table.Column<int>(type: "int", nullable: false),
                    ordem = table.Column<int>(type: "int", nullable: false),
                    papel = table.Column<string>(type: "nvarchar(11)", maxLength: 11, nullable: true),
                    id_ciclo_oe = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    ciclo_id = table.Column<int>(type: "int", nullable: true),
                    numero_serie = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    ativo_id = table.Column<int>(type: "int", nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_oe_solicitacao_itens_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_oe_solicitacao_itens_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_oe_solicitacao_itens", x => x.id);
                    table.CheckConstraint("CK_oe_solicitacao_itens_papel", "[papel] IS NULL OR [papel] IN (N'ORIGEM', N'DESTINO', N'SUBSTITUIDO', N'NOVO')");
                    table.ForeignKey(
                        name: "oe_solicitacao_itens_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "oe_solicitacao_itens_solicitacao_id_foreign",
                        column: x => x.solicitacao_id,
                        principalTable: "oe_solicitacoes",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "oe_solicitacao_itens_versao_id_foreign",
                        column: x => x.versao_id,
                        principalTable: "oe_solicitacao_versoes",
                        principalColumn: "id");
                });

            migrationBuilder.CreateIndex(
                name: "idx_oe_solicitacao_dependencias_bu_numero",
                table: "oe_solicitacao_dependencias",
                columns: new[] { "business_unit_id", "numero_solicitacao" });

            migrationBuilder.CreateIndex(
                name: "idx_oe_solicitacao_dependencias_solicitacao",
                table: "oe_solicitacao_dependencias",
                columns: new[] { "solicitacao_id", "versao" });

            migrationBuilder.CreateIndex(
                name: "oe_solicitacao_dependencias_versao_id_foreign",
                table: "oe_solicitacao_dependencias",
                column: "versao_id");

            migrationBuilder.CreateIndex(
                name: "idx_oe_solicitacao_itens_bu_ciclo",
                table: "oe_solicitacao_itens",
                columns: new[] { "business_unit_id", "ciclo_id" });

            migrationBuilder.CreateIndex(
                name: "idx_oe_solicitacao_itens_bu_serie",
                table: "oe_solicitacao_itens",
                columns: new[] { "business_unit_id", "numero_serie" });

            migrationBuilder.CreateIndex(
                name: "idx_oe_solicitacao_itens_solicitacao",
                table: "oe_solicitacao_itens",
                columns: new[] { "solicitacao_id", "versao" });

            migrationBuilder.CreateIndex(
                name: "oe_solicitacao_itens_versao_id_foreign",
                table: "oe_solicitacao_itens",
                column: "versao_id");

            migrationBuilder.CreateIndex(
                name: "idx_oe_solicitacao_versoes_solicitacao",
                table: "oe_solicitacao_versoes",
                columns: new[] { "solicitacao_id", "versao" });

            migrationBuilder.CreateIndex(
                name: "ux_oe_solicitacao_versoes_chave",
                table: "oe_solicitacao_versoes",
                columns: new[] { "business_unit_id", "numero_solicitacao", "versao" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "idx_oe_solicitacoes_bu_ciclo",
                table: "oe_solicitacoes",
                columns: new[] { "business_unit_id", "ciclo_id" });

            migrationBuilder.CreateIndex(
                name: "idx_oe_solicitacoes_bu_projeto",
                table: "oe_solicitacoes",
                columns: new[] { "business_unit_id", "projeto_codigo" });

            migrationBuilder.CreateIndex(
                name: "idx_oe_solicitacoes_bu_situacao_aberta",
                table: "oe_solicitacoes",
                columns: new[] { "business_unit_id", "situacao", "aberta_em" });

            migrationBuilder.CreateIndex(
                name: "oe_solicitacoes_decidida_por_foreign",
                table: "oe_solicitacoes",
                column: "decidida_por");

            migrationBuilder.CreateIndex(
                name: "oe_solicitacoes_solicitacao_recusada_id_foreign",
                table: "oe_solicitacoes",
                column: "solicitacao_recusada_id");

            migrationBuilder.CreateIndex(
                name: "ux_oe_solicitacoes_bu_numero",
                table: "oe_solicitacoes",
                columns: new[] { "business_unit_id", "numero_solicitacao" },
                unique: true,
                filter: "[deleted_at] IS NULL");

            migrationBuilder.Sql(CatalogoSolicitacoesOeSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // O módulo solicitacoes_oe continua no catálogo (como os dos blocos anteriores): só as tabelas saem.
            migrationBuilder.DropTable(
                name: "oe_solicitacao_dependencias");

            migrationBuilder.DropTable(
                name: "oe_solicitacao_itens");

            migrationBuilder.DropTable(
                name: "oe_solicitacao_versoes");

            migrationBuilder.DropTable(
                name: "oe_solicitacoes");
        }
    }
}
