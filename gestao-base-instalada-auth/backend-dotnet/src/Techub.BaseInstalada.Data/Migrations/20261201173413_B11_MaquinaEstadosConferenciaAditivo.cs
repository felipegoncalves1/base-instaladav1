using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Techub.BaseInstalada.Data.Migrations
{
    /// <summary>
    /// Bloco B11 (Épico 5 — ABI-07, ABI-10, ABI-13):
    /// <list type="bullet">
    /// <item><b>Status do ciclo (ABI-07):</b> <c>CK_base_instalada_ciclos_status</c> com Em movimentação e sem o legado Inativo, criado <b>WITH NOCHECK</b> (o
    /// ciclo Inativo com exclusão lógica não é convertido e fica como está) e conferido de novo no fim quando nenhuma linha o viola.</item>
    /// <item><b>Um ciclo vigente por Ativo (ABI-07):</b> o índice único <c>ux_base_instalada_single_active_cycle</c> (e a coluna gerada
    /// <c>single_active_cycle_key</c>) passam a considerar o status (Pendente, Em implantação ou Ativo). O termo da situação continua no filtro: ele é
    /// redundante para os dados gravados pela aplicação e garante que o índice nasce sem falhar com dado antigo incoerente (o filtro novo é um
    /// subconjunto do antigo, que já era único).</item>
    /// <item><b>Conversão do status legado Inativo (ABI-07, D-005 Q-018 e):</b> todo ciclo Inativo não excluído passa a Encerrado, com o motivo "Inativo
    /// na Base Instalada" e a data de encerramento = a data registrada da inativação (<c>data_fim</c>, gravada pela rota de encerramento; sem ela, fica
    /// sem data — nada inventado); o histórico de status registra a passagem (Inativo como anterior, com o status original, a data e o motivo anterior no
    /// <c>metadata_json</c>) e a trilha <c>conversao_ciclo_inativo</c> guarda os valores de antes. Não há pendência que impeça: a conversão roda sempre;
    /// o relatório (<c>GET /api/v1/base-instalada/conversao/relatorio</c>) lista os convertidos sem data e os excluídos fora de Cancelado.</item>
    /// <item><b>Exclusão lógica descontinuada (ABI-07):</b> os ciclos Cancelados com <c>deleted_at</c> voltam a aparecer (<c>deleted_at</c> = nulo), com a
    /// trilha "Exclusão lógica descontinuada: ciclo mantido como Cancelado". O ciclo excluído em outro status não é alterado (vai no relatório).</item>
    /// <item><b>Contrato pai e Aditivo do ciclo (ABI-13):</b> <c>contratos.contrato_pai_id</c> (FK para <c>contratos</c>, CHECK: só no Aditivo e nunca ele
    /// mesmo) e <c>base_instalada_ciclos.aditivo_id</c> (FK para <c>contratos</c>). A conversão dos ciclos que apontam para um Aditivo com Contrato pai
    /// (Contrato = o pai; Aditivo = ele) roda aqui (nesta migration nada converte: a coluna nasce vazia) e roda de novo, pela aplicação, quando o
    /// Contrato pai do Aditivo antigo é informado pela primeira vez.</item>
    /// </list>
    /// Marca <c>CICLOS_CONVERSAO_ABI07</c> (data e hora). Sem permissão nova no catálogo (as ações das telas que já existem). Caminho da recarga do MySQL:
    /// migrations até <c>20261129195149_AddCicloCodigoSequence</c> → carga → B01 … B10 → esta (a conversão roda depois da carga).
    /// </summary>
    public partial class B11_MaquinaEstadosConferenciaAditivo : Migration
    {
        /// <summary>ABI-07: o CHECK do status sem conferir as linhas antigas (o Inativo com exclusão lógica fica como está).</summary>
        public const string CheckStatusSql = """
            ALTER TABLE [dbo].[base_instalada_ciclos] WITH NOCHECK ADD CONSTRAINT [CK_base_instalada_ciclos_status]
                CHECK ([status] IN (N'PENDENTE', N'EM_IMPLANTACAO', N'ATIVO', N'EM_MOVIMENTACAO', N'EM_PROCESSO_DEVOLUCAO', N'DEVOLVIDO', N'ENCERRADO', N'CANCELADO'));
            """;

        /// <summary>ABI-07: o CHECK do status conferido de novo quando nenhuma linha o viola (fica confiável). Idempotente.</summary>
        public const string ConferirCheckStatusSql = """
            IF NOT EXISTS (SELECT 1 FROM [dbo].[base_instalada_ciclos]
                           WHERE [status] NOT IN (N'PENDENTE', N'EM_IMPLANTACAO', N'ATIVO', N'EM_MOVIMENTACAO', N'EM_PROCESSO_DEVOLUCAO', N'DEVOLVIDO', N'ENCERRADO', N'CANCELADO'))
                ALTER TABLE [dbo].[base_instalada_ciclos] WITH CHECK CHECK CONSTRAINT [CK_base_instalada_ciclos_status];
            """;

        /// <summary>
        /// ABI-07: a conversão do Inativo em Encerrado e a volta dos Cancelados com exclusão lógica (as mesmas regras de
        /// <c>CicloConversaoInativo</c>). Idempotente: não sobra Inativo não excluído nem Cancelado excluído; a marca registra quando rodou.
        /// </summary>
        public const string ConversaoInativoSql = """
            DECLARE @agora datetime2(0) = SYSDATETIME();

            DECLARE @inativos TABLE ([id] int PRIMARY KEY, [business_unit_id] int, [ciclo_codigo] nvarchar(120) COLLATE DATABASE_DEFAULT, [data_fim] date,
                                     [data_encerramento] date, [motivo] nvarchar(500) COLLATE DATABASE_DEFAULT);
            INSERT INTO @inativos ([id], [business_unit_id], [ciclo_codigo], [data_fim], [data_encerramento], [motivo])
            SELECT [id], [business_unit_id], [ciclo_codigo], [data_fim], [data_encerramento], [motivo_encerramento]
            FROM [dbo].[base_instalada_ciclos]
            WHERE [status] = N'INATIVO' AND [deleted_at] IS NULL;

            -- O histórico de status registra a passagem (Inativo como anterior), com o status original, a data e o motivo anterior.
            INSERT INTO [dbo].[ciclo_status_history] ([ciclo_id], [business_unit_id], [status_anterior], [status_novo], [motivo], [justificativa],
                                                      [changed_by], [changed_at], [metadata_json], [created_at], [updated_at])
            SELECT i.[id], i.[business_unit_id], N'INATIVO', N'ENCERRADO', N'Inativo na Base Instalada', NULL, NULL, @agora,
                   (SELECT i.[ciclo_codigo] AS [cicloCodigo], N'ABI-07' AS [conversao], N'INATIVO' AS [statusOriginal],
                           CONVERT(nvarchar(10), i.[data_fim], 23) AS [dataInativacao], i.[motivo] AS [motivoAnterior]
                    FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
                   @agora, @agora
            FROM @inativos i;

            INSERT INTO [dbo].[audit_logs] ([actor_user_id], [business_unit_id], [target_user_id], [action], [entity], [record_id], [result],
                                            [old_values], [new_values], [created_at])
            SELECT NULL, i.[business_unit_id], NULL, N'conversao_ciclo_inativo', N'base_instalada_ciclos', i.[id], N'SUCCESS',
                   (SELECT N'INATIVO' AS [status], CONVERT(nvarchar(10), i.[data_fim], 23) AS [data_fim],
                           CONVERT(nvarchar(10), i.[data_encerramento], 23) AS [data_encerramento], i.[motivo] AS [motivo_encerramento]
                    FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
                   (SELECT N'ENCERRADO' AS [status], CONVERT(nvarchar(10), i.[data_fim], 23) AS [data_encerramento],
                           N'Inativo na Base Instalada' AS [motivo_encerramento],
                           CASE WHEN i.[data_fim] IS NULL THEN N'sem data registrada da inativação' END AS [observacao]
                    FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
                   @agora
            FROM @inativos i;

            UPDATE c
            SET [status] = N'ENCERRADO', [situacao] = N'ENCERRADO', [data_encerramento] = i.[data_fim],
                [motivo_encerramento] = N'Inativo na Base Instalada', [version] = c.[version] + 1, [updated_at] = @agora
            FROM [dbo].[base_instalada_ciclos] c
            JOIN @inativos i ON i.[id] = c.[id];

            -- Os Cancelados com exclusão lógica voltam a aparecer (a exclusão lógica de ciclo deixou de existir).
            INSERT INTO [dbo].[audit_logs] ([actor_user_id], [business_unit_id], [target_user_id], [action], [entity], [record_id], [result],
                                            [old_values], [new_values], [created_at])
            SELECT NULL, c.[business_unit_id], NULL, N'conversao_ciclo_exclusao_logica', N'base_instalada_ciclos', c.[id], N'SUCCESS',
                   (SELECT CONVERT(nvarchar(19), c.[deleted_at], 126) AS [deleted_at] FOR JSON PATH, WITHOUT_ARRAY_WRAPPER),
                   (SELECT CAST(NULL AS nvarchar(19)) AS [deleted_at], N'Exclusão lógica descontinuada: ciclo mantido como Cancelado' AS [motivo]
                    FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
                   @agora
            FROM [dbo].[base_instalada_ciclos] c
            WHERE c.[status] = N'CANCELADO' AND c.[deleted_at] IS NOT NULL;

            UPDATE [dbo].[base_instalada_ciclos]
            SET [deleted_at] = NULL, [version] = [version] + 1, [updated_at] = @agora
            WHERE [status] = N'CANCELADO' AND [deleted_at] IS NOT NULL;

            IF NOT EXISTS (SELECT 1 FROM [dbo].[system_configs] WHERE [config_key] = N'CICLOS_CONVERSAO_ABI07')
                INSERT INTO [dbo].[system_configs] ([config_key], [config_value], [created_at], [updated_at])
                VALUES (N'CICLOS_CONVERSAO_ABI07', CONVERT(nvarchar(19), @agora, 126), @agora, @agora);
            """;

        /// <summary>
        /// ABI-13: os ciclos que apontam para um Aditivo com Contrato pai passam ao Contrato pai, com o Aditivo no campo novo (trilha
        /// <c>conversao_ciclo_aditivo</c>). Idempotente; o ciclo de Aditivo sem Contrato pai fica como está.
        /// </summary>
        public const string ConversaoAditivoSql = """
            DECLARE @agoraAditivo datetime2(0) = SYSDATETIME();
            DECLARE @ciclos TABLE ([id] int PRIMARY KEY, [business_unit_id] int, [aditivo_id] int, [contrato_pai_id] int);
            INSERT INTO @ciclos ([id], [business_unit_id], [aditivo_id], [contrato_pai_id])
            SELECT c.[id], c.[business_unit_id], a.[id], a.[contrato_pai_id]
            FROM [dbo].[base_instalada_ciclos] c
            JOIN [dbo].[contratos] a ON a.[id] = c.[contrato_id]
            WHERE a.[tipo] = N'ADITIVO' AND a.[contrato_pai_id] IS NOT NULL;

            INSERT INTO [dbo].[audit_logs] ([actor_user_id], [business_unit_id], [target_user_id], [action], [entity], [record_id], [result],
                                            [old_values], [new_values], [created_at])
            SELECT NULL, x.[business_unit_id], NULL, N'conversao_ciclo_aditivo', N'base_instalada_ciclos', x.[id], N'SUCCESS',
                   (SELECT x.[aditivo_id] AS [contrato_id], CAST(NULL AS int) AS [aditivo_id] FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
                   (SELECT x.[contrato_pai_id] AS [contrato_id], x.[aditivo_id] AS [aditivo_id], N'migracao_b11' AS [origem] FOR JSON PATH, WITHOUT_ARRAY_WRAPPER),
                   @agoraAditivo
            FROM @ciclos x;

            UPDATE c
            SET [contrato_id] = x.[contrato_pai_id], [aditivo_id] = x.[aditivo_id], [version] = c.[version] + 1, [updated_at] = @agoraAditivo
            FROM [dbo].[base_instalada_ciclos] c
            JOIN @ciclos x ON x.[id] = c.[id];
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_base_instalada_single_active_cycle",
                table: "base_instalada_ciclos");

            migrationBuilder.DropCheckConstraint(
                name: "CK_base_instalada_ciclos_status",
                table: "base_instalada_ciclos");

            migrationBuilder.AddColumn<int>(
                name: "contrato_pai_id",
                table: "contratos",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "aditivo_id",
                table: "base_instalada_ciclos",
                type: "int",
                nullable: true);

            migrationBuilder.AlterColumn<short>(
                name: "single_active_cycle_key",
                table: "base_instalada_ciclos",
                type: "smallint",
                nullable: true,
                computedColumnSql: "CASE WHEN [deleted_at] IS NULL AND [situacao] = N'ATIVO' AND [status] IN (N'PENDENTE', N'EM_IMPLANTACAO', N'ATIVO') THEN CAST(1 AS smallint) ELSE NULL END",
                stored: true,
                oldClrType: typeof(short),
                oldType: "smallint",
                oldNullable: true,
                oldComputedColumnSql: "CASE WHEN [deleted_at] IS NULL AND [situacao] = N'ATIVO' THEN CAST(1 AS smallint) ELSE NULL END",
                oldStored: true);

            migrationBuilder.CreateIndex(
                name: "idx_contratos_contrato_pai",
                table: "contratos",
                column: "contrato_pai_id");

            migrationBuilder.AddCheckConstraint(
                name: "chk_contratos_pai_do_aditivo",
                table: "contratos",
                sql: "[contrato_pai_id] IS NULL OR ([tipo] = N'ADITIVO' AND [contrato_pai_id] <> [id])");

            migrationBuilder.CreateIndex(
                name: "idx_base_instalada_ciclos_aditivo",
                table: "base_instalada_ciclos",
                column: "aditivo_id");

            // ABI-07: a conversão do Inativo e dos Cancelados com exclusão lógica (antes do índice e do CHECK novos).
            migrationBuilder.Sql(ConversaoInativoSql);

            migrationBuilder.CreateIndex(
                name: "ux_base_instalada_single_active_cycle",
                table: "base_instalada_ciclos",
                column: "ativo_id",
                unique: true,
                filter: "[deleted_at] IS NULL AND [situacao] = N'ATIVO' AND [status] IN (N'PENDENTE', N'EM_IMPLANTACAO', N'ATIVO')");

            // ABI-07: o CHECK do status WITH NOCHECK (o Inativo com exclusão lógica fica como está); conferido de novo no fim.
            migrationBuilder.Sql(CheckStatusSql);

            migrationBuilder.AddForeignKey(
                name: "base_instalada_ciclos_aditivo_id_foreign",
                table: "base_instalada_ciclos",
                column: "aditivo_id",
                principalTable: "contratos",
                principalColumn: "id");

            migrationBuilder.AddForeignKey(
                name: "contratos_contrato_pai_id_foreign",
                table: "contratos",
                column: "contrato_pai_id",
                principalTable: "contratos",
                principalColumn: "id");

            // ABI-13: os ciclos de Aditivo com Contrato pai passam ao Contrato pai (nada nesta migration: a coluna nasce vazia).
            migrationBuilder.Sql(ConversaoAditivoSql);
            migrationBuilder.Sql(ConferirCheckStatusSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM [dbo].[system_configs] WHERE [config_key] = N'CICLOS_CONVERSAO_ABI07';");
            migrationBuilder.DropForeignKey(
                name: "base_instalada_ciclos_aditivo_id_foreign",
                table: "base_instalada_ciclos");

            migrationBuilder.DropForeignKey(
                name: "contratos_contrato_pai_id_foreign",
                table: "contratos");

            migrationBuilder.DropIndex(
                name: "idx_contratos_contrato_pai",
                table: "contratos");

            migrationBuilder.DropCheckConstraint(
                name: "chk_contratos_pai_do_aditivo",
                table: "contratos");

            migrationBuilder.DropIndex(
                name: "idx_base_instalada_ciclos_aditivo",
                table: "base_instalada_ciclos");

            migrationBuilder.DropIndex(
                name: "ux_base_instalada_single_active_cycle",
                table: "base_instalada_ciclos");

            migrationBuilder.DropCheckConstraint(
                name: "CK_base_instalada_ciclos_status",
                table: "base_instalada_ciclos");

            migrationBuilder.DropColumn(
                name: "contrato_pai_id",
                table: "contratos");

            migrationBuilder.DropColumn(
                name: "aditivo_id",
                table: "base_instalada_ciclos");

            migrationBuilder.AlterColumn<short>(
                name: "single_active_cycle_key",
                table: "base_instalada_ciclos",
                type: "smallint",
                nullable: true,
                computedColumnSql: "CASE WHEN [deleted_at] IS NULL AND [situacao] = N'ATIVO' THEN CAST(1 AS smallint) ELSE NULL END",
                stored: true,
                oldClrType: typeof(short),
                oldType: "smallint",
                oldNullable: true,
                oldComputedColumnSql: "CASE WHEN [deleted_at] IS NULL AND [situacao] = N'ATIVO' AND [status] IN (N'PENDENTE', N'EM_IMPLANTACAO', N'ATIVO') THEN CAST(1 AS smallint) ELSE NULL END",
                oldStored: true);

            migrationBuilder.CreateIndex(
                name: "ux_base_instalada_single_active_cycle",
                table: "base_instalada_ciclos",
                column: "ativo_id",
                unique: true,
                filter: "[deleted_at] IS NULL AND [situacao] = N'ATIVO'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_base_instalada_ciclos_status",
                table: "base_instalada_ciclos",
                sql: "[status] IN (N'PENDENTE', N'EM_IMPLANTACAO', N'ATIVO', N'EM_PROCESSO_DEVOLUCAO', N'DEVOLVIDO', N'INATIVO', N'CANCELADO', N'ENCERRADO')");
        }
    }
}
