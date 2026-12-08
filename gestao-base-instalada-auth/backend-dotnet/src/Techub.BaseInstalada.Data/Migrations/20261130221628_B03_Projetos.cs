using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Techub.BaseInstalada.Data.Migrations
{
    /// <summary>
    /// Bloco B03 (Épico 2) — Gestão de Projetos no modelo do Novo OE (PRJ-01 a PRJ-05):
    /// <list type="bullet">
    /// <item><b>Esquema (sempre):</b> <c>nome_projeto</c> com 255; a coluna <c>origem</c> (INTERNO/INTEGRACAO, padrão INTERNO — os Projetos atuais
    /// ficam Interno); o CHECK das situações passa a aceitar as cinco do Novo OE (Ativo, Inativo, Bloqueado, Encerrado, Cancelado) e, até a
    /// conversão da PRJ-03, também as antigas (CONCLUIDO, PAUSADO).</item>
    /// <item><b>Catálogo:</b> o módulo <c>projetos</c> (incluir, consultar, alterar e excluir) garantido no catálogo de permissões — já existe;
    /// nenhum perfil recebe permissão nova.</item>
    /// <item><b>Conversão do Segmento (PRJ-01):</b> só sem pendência no relatório (Projeto não excluído com Segmento diferente de Corporativo e de
    /// Governo, sem diferenciar maiúsculas e acentos): o valor igual a um da lista vai para a forma da lista, com a trilha
    /// <c>conversao_segmento_projeto</c>; marca <c>PROJETOS_SEGMENTO_PRJ01</c>.</item>
    /// <item><b>Conversão das situações (PRJ-03):</b> só sem pendência no relatório (entre os não excluídos: nome repetido, código acima de 10, código
    /// repetido, sem Data de Início): CONCLUIDO → ENCERRADO, PAUSADO → BLOQUEADO, o excluído com CANCELADO → INATIVO sem <c>deleted_at</c> (salvo o
    /// que repete código ou nome de outro, ou voltaria fora das regras do banco: continua excluído), códigos em maiúsculas, trilha
    /// <c>conversao_projeto</c>, marca <c>PROJETOS_CONVERSAO_PRJ03</c> e, depois, as regras no banco (<see cref="RegrasNoBancoSql"/>).</item>
    /// </list>
    /// Com pendência, nada é convertido (a migration não falha): o administrador global corrige na tela e aciona
    /// <c>POST /api/v1/projetos/conversao/segmento</c> e <c>/situacoes</c>. As mesmas regras dos relatórios da Application
    /// (<c>ProjetoSegmentoRelatorio</c>, <c>ProjetoSituacoesRelatorio</c>). Caminho da recarga do MySQL: migrations até
    /// <c>20261129195149_AddCicloCodigoSequence</c> → ferramenta de carga → B01 → B02 → esta migration.
    /// </summary>
    public partial class B03_Projetos : Migration
    {
        /// <summary>Chave de <c>system_configs</c> gravada quando a conversão do Segmento roda (a mesma do <c>ProjetoConversaoService</c>).</summary>
        public const string SegmentoConfigKey = "PROJETOS_SEGMENTO_PRJ01";

        /// <summary>Chave de <c>system_configs</c> gravada quando a conversão das situações roda (a mesma do <c>ProjetoConversaoService</c>).</summary>
        public const string SituacoesConfigKey = "PROJETOS_CONVERSAO_PRJ03";

        /// <summary>Nome do Projeto com 255 (PRJ-01).</summary>
        public const string NomeComTamanho255Sql = "ALTER TABLE [dbo].[projetos] ALTER COLUMN [nome_projeto] nvarchar(255) NOT NULL;";

        /// <summary>CHECK das situações até a conversão da PRJ-03: as cinco do Novo OE e as antigas, que só a conversão troca.</summary>
        public const string StatusTransicaoSql = """
            ALTER TABLE [dbo].[projetos] DROP CONSTRAINT [CK_projetos_status];
            ALTER TABLE [dbo].[projetos] ADD CONSTRAINT [CK_projetos_status]
                CHECK ([status] IN (N'ATIVO', N'INATIVO', N'BLOQUEADO', N'ENCERRADO', N'CANCELADO', N'CONCLUIDO', N'PAUSADO'));
            """;

        /// <summary>O módulo <c>projetos</c> no catálogo de permissões (já existe: garantido e não excluído), sem conceder a nenhum perfil.</summary>
        public const string CatalogoProjetosSql = """
            IF NOT EXISTS (SELECT 1 FROM [dbo].[permissions] WHERE [module_name] = N'projetos')
                INSERT INTO [dbo].[permissions] ([module_name], [description], [created_at], [updated_at])
                VALUES (N'projetos', N'Permissoes de acesso ao modulo projetos', SYSDATETIME(), SYSDATETIME());
            ELSE
                UPDATE [dbo].[permissions] SET [deleted_at] = NULL, [updated_at] = SYSDATETIME()
                WHERE [module_name] = N'projetos' AND [deleted_at] IS NOT NULL;
            """;

        /// <summary>
        /// Conversão do Segmento (PRJ-01). A comparação com a lista usa a collation do banco (<c>_CI_AI</c>: sem caixa e sem acento); a forma exata,
        /// <c>Latin1_General_BIN</c>. O vazio vira nulo. Já convertida (marca presente) ou com pendência → nada.
        /// </summary>
        public const string SegmentoConversaoSql = """
            IF NOT EXISTS (SELECT 1 FROM [dbo].[system_configs] WHERE [config_key] = N'PROJETOS_SEGMENTO_PRJ01')
               AND NOT EXISTS (
                   SELECT 1 FROM [dbo].[projetos] p
                   WHERE p.[deleted_at] IS NULL AND p.[segmento] IS NOT NULL AND LTRIM(RTRIM(p.[segmento])) <> N''
                     AND LTRIM(RTRIM(p.[segmento])) NOT IN (N'Corporativo', N'Governo'))
            BEGIN
                DECLARE @agora datetime2(0) = SYSDATETIME();
                DECLARE @alvo TABLE ([id] int NOT NULL PRIMARY KEY);
                INSERT INTO @alvo ([id])
                SELECT p.[id] FROM [dbo].[projetos] p
                WHERE p.[segmento] IS NOT NULL
                  AND (LTRIM(RTRIM(p.[segmento])) = N''
                       OR (LTRIM(RTRIM(p.[segmento])) IN (N'Corporativo', N'Governo')
                           AND p.[segmento] COLLATE Latin1_General_BIN NOT IN (N'Corporativo', N'Governo')));

                INSERT INTO [dbo].[audit_logs] ([actor_user_id], [business_unit_id], [target_user_id], [action], [entity], [record_id], [result],
                                                [old_values], [new_values], [created_at])
                SELECT NULL, p.[business_unit_id], NULL, N'conversao_segmento_projeto', N'projetos', p.[id], N'SUCCESS',
                       (SELECT p.[segmento] AS [segmento] FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
                       (SELECT CASE WHEN LTRIM(RTRIM(p.[segmento])) = N'Corporativo' THEN N'Corporativo'
                                    WHEN LTRIM(RTRIM(p.[segmento])) = N'Governo' THEN N'Governo' ELSE NULL END AS [segmento],
                               N'Conversão PRJ-01: Segmento na forma da lista.' AS [justificativa]
                        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
                       @agora
                FROM [dbo].[projetos] p JOIN @alvo a ON a.[id] = p.[id];

                UPDATE p SET
                    p.[segmento] = CASE WHEN LTRIM(RTRIM(p.[segmento])) = N'Corporativo' THEN N'Corporativo'
                                        WHEN LTRIM(RTRIM(p.[segmento])) = N'Governo' THEN N'Governo' ELSE NULL END,
                    p.[version] = p.[version] + 1,
                    p.[updated_at] = @agora
                FROM [dbo].[projetos] p JOIN @alvo a ON a.[id] = p.[id];

                INSERT INTO [dbo].[system_configs] ([config_key], [config_value], [created_at], [updated_at])
                VALUES (N'PROJETOS_SEGMENTO_PRJ01', CONVERT(nvarchar(19), @agora, 126), @agora, @agora);
            END;
            """;

        /// <summary>
        /// Conversão das situações (PRJ-03), sem as regras no banco (<see cref="RegrasNoBancoSql"/>, aplicadas depois). A comparação de código e nome
        /// usa a collation do banco (<c>_CI_AI</c>: sem caixa, sem acento e sem os espaços à direita), a mesma dos índices únicos. Já convertida (marca
        /// presente) ou com pendência → nada.
        /// </summary>
        public const string SituacoesConversaoSql = """
            IF NOT EXISTS (SELECT 1 FROM [dbo].[system_configs] WHERE [config_key] = N'PROJETOS_CONVERSAO_PRJ03')
               AND NOT EXISTS (
                   SELECT 1 FROM [dbo].[projetos] p
                   WHERE p.[deleted_at] IS NULL
                     AND (DATALENGTH(p.[codigo_projeto]) / 2 > 10
                          OR p.[data_inicio] IS NULL
                          OR EXISTS (SELECT 1 FROM [dbo].[projetos] o
                                     WHERE o.[deleted_at] IS NULL AND o.[id] <> p.[id] AND o.[business_unit_id] = p.[business_unit_id]
                                       AND (o.[codigo_projeto] = p.[codigo_projeto] OR o.[nome_projeto] = p.[nome_projeto]))))
            BEGIN
                DECLARE @agora datetime2(0) = SYSDATETIME();
                DECLARE @restaurar TABLE ([id] int NOT NULL PRIMARY KEY);
                INSERT INTO @restaurar ([id])
                SELECT c.[id] FROM [dbo].[projetos] c
                WHERE c.[deleted_at] IS NOT NULL AND c.[status] = N'CANCELADO'
                  AND DATALENGTH(c.[codigo_projeto]) / 2 <= 10 AND c.[data_inicio] IS NOT NULL
                  AND NOT EXISTS (SELECT 1 FROM [dbo].[projetos] o
                                  WHERE o.[id] <> c.[id] AND o.[business_unit_id] = c.[business_unit_id]
                                    AND (o.[deleted_at] IS NULL OR o.[status] = N'CANCELADO')
                                    AND (o.[codigo_projeto] = c.[codigo_projeto] OR o.[nome_projeto] = c.[nome_projeto]));

                DECLARE @alvo TABLE ([id] int NOT NULL PRIMARY KEY, [restaurar] bit NOT NULL);
                INSERT INTO @alvo ([id], [restaurar])
                SELECT p.[id], CASE WHEN r.[id] IS NULL THEN 0 ELSE 1 END
                FROM [dbo].[projetos] p LEFT JOIN @restaurar r ON r.[id] = p.[id]
                WHERE r.[id] IS NOT NULL
                   OR p.[status] IN (N'CONCLUIDO', N'PAUSADO')
                   OR (p.[deleted_at] IS NULL AND p.[codigo_projeto] COLLATE Latin1_General_BIN <> UPPER(p.[codigo_projeto]) COLLATE Latin1_General_BIN);

                INSERT INTO [dbo].[audit_logs] ([actor_user_id], [business_unit_id], [target_user_id], [action], [entity], [record_id], [result],
                                                [old_values], [new_values], [created_at])
                SELECT NULL, p.[business_unit_id], NULL, N'conversao_projeto', N'projetos', p.[id], N'SUCCESS',
                       (SELECT p.[status] AS [status], p.[codigo_projeto] AS [codigo_projeto], CONVERT(nvarchar(19), p.[deleted_at], 126) AS [deleted_at]
                        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
                       (SELECT CASE WHEN a.[restaurar] = 1 THEN N'INATIVO' WHEN p.[status] = N'CONCLUIDO' THEN N'ENCERRADO'
                                    WHEN p.[status] = N'PAUSADO' THEN N'BLOQUEADO' ELSE p.[status] END AS [status],
                               CASE WHEN p.[deleted_at] IS NULL OR a.[restaurar] = 1 THEN UPPER(p.[codigo_projeto]) ELSE p.[codigo_projeto] END AS [codigo_projeto],
                               CASE WHEN a.[restaurar] = 1 THEN NULL ELSE CONVERT(nvarchar(19), p.[deleted_at], 126) END AS [deleted_at],
                               N'Conversão PRJ-03: situações do Novo OE.' AS [justificativa]
                        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
                       @agora
                FROM [dbo].[projetos] p JOIN @alvo a ON a.[id] = p.[id];

                UPDATE p SET
                    p.[status] = CASE WHEN a.[restaurar] = 1 THEN N'INATIVO' WHEN p.[status] = N'CONCLUIDO' THEN N'ENCERRADO'
                                      WHEN p.[status] = N'PAUSADO' THEN N'BLOQUEADO' ELSE p.[status] END,
                    p.[codigo_projeto] = CASE WHEN p.[deleted_at] IS NULL OR a.[restaurar] = 1 THEN UPPER(p.[codigo_projeto]) ELSE p.[codigo_projeto] END,
                    p.[deleted_at] = CASE WHEN a.[restaurar] = 1 THEN NULL ELSE p.[deleted_at] END,
                    p.[version] = p.[version] + 1,
                    p.[updated_at] = @agora
                FROM [dbo].[projetos] p JOIN @alvo a ON a.[id] = p.[id];

                INSERT INTO [dbo].[system_configs] ([config_key], [config_value], [created_at], [updated_at])
                VALUES (N'PROJETOS_CONVERSAO_PRJ03', CONVERT(nvarchar(19), @agora, 126), @agora, @agora);
            END;
            """;

        /// <summary>
        /// As regras da PRJ-01 no banco, depois da conversão das situações (marca presente) e uma vez só: o CHECK das cinco situações, código até 10 e
        /// Data de Início obrigatória para os não excluídos e o nome único na empresa entre os não excluídos (índice filtrado, sem caixa nem acento pela
        /// collation). Usado pela migration e pela conversão acionada pela Api (<c>ProjetoConversaoRepository</c>), na mesma transação da conversão.
        /// </summary>
        public const string RegrasNoBancoSql = """
            IF EXISTS (SELECT 1 FROM [dbo].[system_configs] WHERE [config_key] = N'PROJETOS_CONVERSAO_PRJ03')
               AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE [name] = N'ux_projetos_bu_nome_active' AND [object_id] = OBJECT_ID(N'[dbo].[projetos]'))
            BEGIN
                ALTER TABLE [dbo].[projetos] DROP CONSTRAINT [CK_projetos_status];
                ALTER TABLE [dbo].[projetos] ADD CONSTRAINT [CK_projetos_status]
                    CHECK ([status] IN (N'ATIVO', N'INATIVO', N'BLOQUEADO', N'ENCERRADO', N'CANCELADO'));
                ALTER TABLE [dbo].[projetos] ADD CONSTRAINT [chk_projetos_codigo_tamanho]
                    CHECK ([deleted_at] IS NOT NULL OR DATALENGTH([codigo_projeto]) <= 20);
                ALTER TABLE [dbo].[projetos] ADD CONSTRAINT [chk_projetos_data_inicio_obrigatoria]
                    CHECK ([deleted_at] IS NOT NULL OR [data_inicio] IS NOT NULL);
                CREATE UNIQUE INDEX [ux_projetos_bu_nome_active] ON [dbo].[projetos] ([business_unit_id], [nome_projeto]) WHERE [deleted_at] IS NULL;
            END;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ── Esquema: nome com 255, origem e as situações do Novo OE (mais as antigas, até a conversão) ──
            // Aumentar um nvarchar indexado (fora de PK) é aceito sem refazer os índices. Por SQL, não pelo AlterColumn: o gerador do EF refaria os
            // índices da coluna pelo modelo de destino — que já tem o ux_projetos_bu_nome_active, criado só pela conversão.
            migrationBuilder.Sql(NomeComTamanho255Sql);

            migrationBuilder.AddColumn<string>(
                name: "origem",
                table: "projetos",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "INTERNO")
                .Annotation("Relational:DefaultConstraintName", "DF_projetos_origem");

            migrationBuilder.AddCheckConstraint(
                name: "CK_projetos_origem",
                table: "projetos",
                sql: "[origem] IN (N'INTERNO', N'INTEGRACAO')");

            migrationBuilder.Sql(StatusTransicaoSql);

            // ── Dados: catálogo e as conversões (cada uma só sem pendência no seu relatório) ──
            migrationBuilder.Sql(CatalogoProjetosSql);
            migrationBuilder.Sql(SegmentoConversaoSql);
            migrationBuilder.Sql(SituacoesConversaoSql);
            migrationBuilder.Sql(RegrasNoBancoSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Os dados das conversões (situações, códigos, segmentos, trilha) e o módulo no catálogo não são desfeitos; as marcas e as regras saem.
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM sys.indexes WHERE [name] = N'ux_projetos_bu_nome_active' AND [object_id] = OBJECT_ID(N'[dbo].[projetos]'))
                    DROP INDEX [ux_projetos_bu_nome_active] ON [dbo].[projetos];
                IF OBJECT_ID(N'[dbo].[chk_projetos_codigo_tamanho]', N'C') IS NOT NULL
                    ALTER TABLE [dbo].[projetos] DROP CONSTRAINT [chk_projetos_codigo_tamanho];
                IF OBJECT_ID(N'[dbo].[chk_projetos_data_inicio_obrigatoria]', N'C') IS NOT NULL
                    ALTER TABLE [dbo].[projetos] DROP CONSTRAINT [chk_projetos_data_inicio_obrigatoria];
                ALTER TABLE [dbo].[projetos] DROP CONSTRAINT [CK_projetos_status];
                ALTER TABLE [dbo].[projetos] WITH NOCHECK ADD CONSTRAINT [CK_projetos_status]
                    CHECK ([status] IN (N'ATIVO', N'INATIVO', N'CONCLUIDO', N'CANCELADO'));
                DELETE FROM [dbo].[system_configs] WHERE [config_key] IN (N'PROJETOS_SEGMENTO_PRJ01', N'PROJETOS_CONVERSAO_PRJ03');
                """);

            migrationBuilder.DropCheckConstraint(
                name: "CK_projetos_origem",
                table: "projetos");

            migrationBuilder.DropColumn(
                name: "origem",
                table: "projetos")
                .Annotation("Relational:DefaultConstraintName", "DF_projetos_origem");

            migrationBuilder.AlterColumn<string>(
                name: "nome_projeto",
                table: "projetos",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(255)",
                oldMaxLength: 255);
        }
    }
}
