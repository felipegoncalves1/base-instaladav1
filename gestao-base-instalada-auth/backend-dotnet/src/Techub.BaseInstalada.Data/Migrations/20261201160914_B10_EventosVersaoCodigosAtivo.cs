using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Techub.BaseInstalada.Data.Migrations
{
    /// <summary>
    /// Bloco B10 (Épico 5, primeiro bloco — ABI-14, AJ-ABI-01, ABI-12):
    /// <list type="bullet">
    /// <item><b>Versão do ciclo (ABI-14):</b> <c>base_instalada_ciclos.version</c> passa a começar em 1 (padrão da coluna) e as versões atuais somam 1 —
    /// a versão de cada ciclo continua sendo 1 + o número de alterações gravadas.</item>
    /// <item><b>CHECKs da ABI-12 sem DDL pela aplicação:</b> <c>CK_ativos_status</c> só com ATIVO e BAIXADO, <c>chk_ativos_numero_serie_tamanho</c>
    /// (até 100) e <c>chk_contratos_numero_tamanho</c> (até 50), criados <b>WITH NOCHECK</b>: as gravações novas são conferidas pelo banco; as linhas
    /// antigas ainda não convertidas não (nenhum valor é truncado e a migration não falha). No fim, cada CHECK é conferido de novo (<c>WITH CHECK
    /// CHECK CONSTRAINT</c>) quando nenhuma linha o viola. As colunas continuam com 120 (a regra de 50/100 também é da aplicação).</item>
    /// <item><b>Catálogo de permissões:</b> o módulo novo <c>ativos_reversao_baixa</c> (ABI-12 [proposta], só alterar) e o papel Administrador com
    /// todas as ações nele (trilha <c>alteracao_papel_permissao</c>), como o B07.</item>
    /// <item><b>Conversão da ABI-12:</b> o relatório de verificação (número do Contrato acima de 50 ou repetido no Projeto; número de série acima de 100
    /// ou repetido na empresa depois da normalização — as mesmas regras do <c>AtivoConversaoRelatorio</c>); só sem pendência: o número do Contrato sem
    /// os espaços das pontas, o número de série normalizado, INATIVO/DESCARTADO → BAIXADO, EM_MANUTENCAO → ATIVO com o status operacional
    /// EM_MANUTENCAO no ciclo vigente, a trilha por registro e a marca <c>ATIVOS_CONVERSAO_ABI12</c>. Com pendência, nada é convertido (a migration não
    /// falha): o administrador global corrige pelas telas e aciona <c>POST /api/v1/ativos/conversao</c>.</item>
    /// </list>
    /// Caminho da recarga do MySQL: migrations até <c>20261129195149_AddCicloCodigoSequence</c> → ferramenta de carga → B01 … B08 → esta migration (a
    /// conversão roda depois da carga, se o relatório estiver vazio).
    /// </summary>
    public partial class B10_EventosVersaoCodigosAtivo : Migration
    {
        /// <summary>ABI-14: a versão de todo ciclo existente soma 1 (a versão passa a começar em 1).</summary>
        public const string VersaoDoCicloSql = """
            UPDATE [dbo].[base_instalada_ciclos] SET [version] = [version] + 1;
            """;

        /// <summary>ABI-12: os CHECKs novos sem conferir as linhas antigas (as gravações novas são conferidas).</summary>
        public const string ChecksSql = """
            ALTER TABLE [dbo].[ativos] DROP CONSTRAINT [CK_ativos_status];
            ALTER TABLE [dbo].[ativos] WITH NOCHECK ADD CONSTRAINT [CK_ativos_status] CHECK ([status] IN (N'ATIVO', N'BAIXADO'));
            ALTER TABLE [dbo].[ativos] WITH NOCHECK ADD CONSTRAINT [chk_ativos_numero_serie_tamanho] CHECK ([numero_serie] IS NULL OR LEN([numero_serie]) <= 100);
            ALTER TABLE [dbo].[contratos] WITH NOCHECK ADD CONSTRAINT [chk_contratos_numero_tamanho] CHECK (LEN([numero_contrato]) <= 50);
            """;

        /// <summary>ABI-12: os CHECKs conferidos de novo quando nenhuma linha os viola (ficam confiáveis para o otimizador). Idempotente.</summary>
        public const string ConferirChecksSql = """
            IF NOT EXISTS (SELECT 1 FROM [dbo].[ativos] WHERE [status] NOT IN (N'ATIVO', N'BAIXADO'))
                ALTER TABLE [dbo].[ativos] WITH CHECK CHECK CONSTRAINT [CK_ativos_status];
            IF NOT EXISTS (SELECT 1 FROM [dbo].[ativos] WHERE [numero_serie] IS NOT NULL AND LEN([numero_serie]) > 100)
                ALTER TABLE [dbo].[ativos] WITH CHECK CHECK CONSTRAINT [chk_ativos_numero_serie_tamanho];
            IF NOT EXISTS (SELECT 1 FROM [dbo].[contratos] WHERE LEN([numero_contrato]) > 50)
                ALTER TABLE [dbo].[contratos] WITH CHECK CHECK CONSTRAINT [chk_contratos_numero_tamanho];
            """;

        /// <summary>O módulo <c>ativos_reversao_baixa</c> no catálogo e o papel Administrador com todas as ações nele (trilha <c>alteracao_papel_permissao</c>).</summary>
        public const string CatalogoReversaoSql = """
            IF NOT EXISTS (SELECT 1 FROM [dbo].[permissions] WHERE [module_name] = N'ativos_reversao_baixa')
                INSERT INTO [dbo].[permissions] ([module_name], [description], [created_at], [updated_at])
                VALUES (N'ativos_reversao_baixa', N'Permissoes de acesso ao modulo ativos_reversao_baixa', SYSDATETIME(), SYSDATETIME());
            ELSE
                UPDATE [dbo].[permissions] SET [deleted_at] = NULL, [updated_at] = SYSDATETIME()
                WHERE [module_name] = N'ativos_reversao_baixa' AND [deleted_at] IS NOT NULL;

            DECLARE @permissao int = (SELECT TOP 1 [id] FROM [dbo].[permissions] WHERE [module_name] = N'ativos_reversao_baixa' ORDER BY [id]);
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
                        N'{"module_name":"ativos_reversao_baixa","can_create":true,"can_read":true,"can_update":true,"can_delete":true,"origem":"migracao_b10"}',
                        SYSDATETIME());
            END
            """;

        /// <summary>
        /// ABI-12: o relatório de verificação e, só sem pendência, a conversão (as mesmas regras do <c>AtivoConversaoRelatorio</c>/<c>AtivoConversaoService</c>
        /// da aplicação). Número de série normalizado = <c>UPPER</c> do valor sem os espaços das pontas e com os espaços repetidos reduzidos a um (só o
        /// caractere espaço). Comparações de repetição pela collation do banco (sem caixa e sem acento); a mudança de valor por comparação binária e pelo
        /// tamanho em bytes (os espaços à direita contam). Idempotente pela marca.
        /// </summary>
        public const string ConversaoSql = """
            IF NOT EXISTS (SELECT 1 FROM [dbo].[system_configs] WHERE [config_key] = N'ATIVOS_CONVERSAO_ABI12')
            BEGIN
                DECLARE @series TABLE ([id] int PRIMARY KEY, [business_unit_id] int, [serie] nvarchar(400) COLLATE DATABASE_DEFAULT);
                INSERT INTO @series ([id], [business_unit_id], [serie])
                SELECT [id], [business_unit_id],
                       UPPER(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(LTRIM(RTRIM([numero_serie])),
                           N'  ', N' '), N'  ', N' '), N'  ', N' '), N'  ', N' '), N'  ', N' '), N'  ', N' '), N'  ', N' '), N'  ', N' '))
                FROM [dbo].[ativos]
                WHERE [deleted_at] IS NULL AND [numero_serie] IS NOT NULL AND LTRIM(RTRIM([numero_serie])) <> N'';

                DECLARE @pendencia bit = 0;
                IF EXISTS (SELECT 1 FROM [dbo].[contratos] WHERE [deleted_at] IS NULL AND LEN(LTRIM(RTRIM([numero_contrato]))) > 50) SET @pendencia = 1;
                IF EXISTS (SELECT 1 FROM [dbo].[contratos] WHERE [deleted_at] IS NULL
                           GROUP BY [projeto_id], LTRIM(RTRIM([numero_contrato])) HAVING COUNT(*) > 1) SET @pendencia = 1;
                IF EXISTS (SELECT 1 FROM @series WHERE LEN([serie]) > 100) SET @pendencia = 1;
                IF EXISTS (SELECT 1 FROM @series GROUP BY [business_unit_id], [serie] HAVING COUNT(*) > 1) SET @pendencia = 1;

                IF @pendencia = 0
                BEGIN
                    DECLARE @agora datetime2(0) = SYSDATETIME();

                    -- Contratos: o número sem os espaços das pontas.
                    INSERT INTO [dbo].[audit_logs] ([actor_user_id], [business_unit_id], [target_user_id], [action], [entity], [record_id], [result],
                                                    [old_values], [new_values], [created_at])
                    SELECT NULL, c.[business_unit_id], NULL, N'conversao_contrato', N'contratos', c.[id], N'SUCCESS',
                           (SELECT c.[numero_contrato] AS [numero_contrato] FOR JSON PATH, WITHOUT_ARRAY_WRAPPER),
                           (SELECT LTRIM(RTRIM(c.[numero_contrato])) AS [numero_contrato] FOR JSON PATH, WITHOUT_ARRAY_WRAPPER),
                           @agora
                    FROM [dbo].[contratos] c
                    WHERE c.[deleted_at] IS NULL AND DATALENGTH(c.[numero_contrato]) <> DATALENGTH(LTRIM(RTRIM(c.[numero_contrato])));
                    UPDATE [dbo].[contratos]
                    SET [numero_contrato] = LTRIM(RTRIM([numero_contrato])), [version] = [version] + 1, [updated_at] = @agora
                    WHERE [deleted_at] IS NULL AND DATALENGTH([numero_contrato]) <> DATALENGTH(LTRIM(RTRIM([numero_contrato])));

                    -- Ativos: o número de série normalizado (não excluídos) e a situação (todos).
                    DECLARE @manutencao TABLE ([id] int PRIMARY KEY);
                    INSERT INTO @manutencao ([id]) SELECT [id] FROM [dbo].[ativos] WHERE [status] = N'EM_MANUTENCAO';

                    DECLARE @ativos TABLE ([id] int PRIMARY KEY, [business_unit_id] int, [serie_antes] nvarchar(400) COLLATE DATABASE_DEFAULT,
                                           [serie_depois] nvarchar(400) COLLATE DATABASE_DEFAULT, [status_antes] nvarchar(13) COLLATE DATABASE_DEFAULT,
                                           [status_depois] nvarchar(13) COLLATE DATABASE_DEFAULT);
                    INSERT INTO @ativos ([id], [business_unit_id], [serie_antes], [serie_depois], [status_antes], [status_depois])
                    SELECT a.[id], a.[business_unit_id],
                           CASE WHEN s.[id] IS NOT NULL AND (a.[numero_serie] COLLATE Latin1_General_BIN2 <> s.[serie] COLLATE Latin1_General_BIN2
                                                              OR DATALENGTH(a.[numero_serie]) <> DATALENGTH(s.[serie])) THEN a.[numero_serie] END,
                           CASE WHEN s.[id] IS NOT NULL AND (a.[numero_serie] COLLATE Latin1_General_BIN2 <> s.[serie] COLLATE Latin1_General_BIN2
                                                              OR DATALENGTH(a.[numero_serie]) <> DATALENGTH(s.[serie])) THEN s.[serie] END,
                           CASE WHEN a.[status] IN (N'INATIVO', N'DESCARTADO', N'EM_MANUTENCAO') THEN a.[status] END,
                           CASE a.[status] WHEN N'INATIVO' THEN N'BAIXADO' WHEN N'DESCARTADO' THEN N'BAIXADO' WHEN N'EM_MANUTENCAO' THEN N'ATIVO' END
                    FROM [dbo].[ativos] a
                    LEFT JOIN @series s ON s.[id] = a.[id];
                    DELETE FROM @ativos WHERE [serie_depois] IS NULL AND [status_depois] IS NULL;

                    INSERT INTO [dbo].[audit_logs] ([actor_user_id], [business_unit_id], [target_user_id], [action], [entity], [record_id], [result],
                                                    [old_values], [new_values], [created_at])
                    SELECT NULL, x.[business_unit_id], NULL, N'conversao_ativo', N'ativos', x.[id], N'SUCCESS',
                           (SELECT x.[serie_antes] AS [numero_serie], x.[status_antes] AS [status] FOR JSON PATH, WITHOUT_ARRAY_WRAPPER),
                           (SELECT x.[serie_depois] AS [numero_serie], x.[status_depois] AS [status] FOR JSON PATH, WITHOUT_ARRAY_WRAPPER),
                           @agora
                    FROM @ativos x;
                    UPDATE a
                    SET [numero_serie] = COALESCE(x.[serie_depois], a.[numero_serie]), [status] = COALESCE(x.[status_depois], a.[status]),
                        [version] = a.[version] + 1, [updated_at] = @agora
                    FROM [dbo].[ativos] a
                    JOIN @ativos x ON x.[id] = a.[id];

                    -- A manutenção passa ao status operacional do ciclo vigente do Ativo (Pendente, Em implantação ou Ativo, não excluído).
                    INSERT INTO [dbo].[audit_logs] ([actor_user_id], [business_unit_id], [target_user_id], [action], [entity], [record_id], [result],
                                                    [old_values], [new_values], [created_at])
                    SELECT NULL, c.[business_unit_id], NULL, N'conversao_ciclo', N'base_instalada_ciclos', c.[id], N'SUCCESS',
                           (SELECT c.[status_operacional] AS [status_operacional] FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
                           (SELECT N'EM_MANUTENCAO' AS [status_operacional], N'Ativo EM_MANUTENCAO convertido em Ativo (ABI-12)' AS [motivo]
                            FOR JSON PATH, WITHOUT_ARRAY_WRAPPER),
                           @agora
                    FROM [dbo].[base_instalada_ciclos] c
                    JOIN @manutencao m ON m.[id] = c.[ativo_id]
                    WHERE c.[deleted_at] IS NULL AND c.[status] IN (N'PENDENTE', N'EM_IMPLANTACAO', N'ATIVO')
                      AND (c.[status_operacional] IS NULL OR c.[status_operacional] <> N'EM_MANUTENCAO');
                    UPDATE c
                    SET [status_operacional] = N'EM_MANUTENCAO', [version] = c.[version] + 1, [updated_at] = @agora
                    FROM [dbo].[base_instalada_ciclos] c
                    JOIN @manutencao m ON m.[id] = c.[ativo_id]
                    WHERE c.[deleted_at] IS NULL AND c.[status] IN (N'PENDENTE', N'EM_IMPLANTACAO', N'ATIVO')
                      AND (c.[status_operacional] IS NULL OR c.[status_operacional] <> N'EM_MANUTENCAO');

                    INSERT INTO [dbo].[system_configs] ([config_key], [config_value], [created_at], [updated_at])
                    VALUES (N'ATIVOS_CONVERSAO_ABI12', CONVERT(nvarchar(19), @agora, 126), @agora, @agora);
                END
            END
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "version",
                table: "base_instalada_ciclos",
                type: "int",
                nullable: false,
                defaultValue: 1,
                oldClrType: typeof(int),
                oldType: "int",
                oldDefaultValue: 0)
                .Annotation("Relational:DefaultConstraintName", "DF_base_instalada_ciclos_version")
                .OldAnnotation("Relational:DefaultConstraintName", "DF_base_instalada_ciclos_version");

            migrationBuilder.Sql(VersaoDoCicloSql);
            migrationBuilder.Sql(ChecksSql);
            migrationBuilder.Sql(CatalogoReversaoSql);
            migrationBuilder.Sql(ConversaoSql);
            migrationBuilder.Sql(ConferirChecksSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM [dbo].[system_configs] WHERE [config_key] = N'ATIVOS_CONVERSAO_ABI12';");
            migrationBuilder.DropCheckConstraint(
                name: "chk_contratos_numero_tamanho",
                table: "contratos");

            migrationBuilder.DropCheckConstraint(
                name: "chk_ativos_numero_serie_tamanho",
                table: "ativos");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ativos_status",
                table: "ativos");

            migrationBuilder.AlterColumn<int>(
                name: "version",
                table: "base_instalada_ciclos",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldDefaultValue: 1)
                .Annotation("Relational:DefaultConstraintName", "DF_base_instalada_ciclos_version")
                .OldAnnotation("Relational:DefaultConstraintName", "DF_base_instalada_ciclos_version");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ativos_status",
                table: "ativos",
                sql: "[status] IN (N'ATIVO', N'BAIXADO', N'INATIVO', N'EM_MANUTENCAO', N'DESCARTADO')");
        }
    }
}
