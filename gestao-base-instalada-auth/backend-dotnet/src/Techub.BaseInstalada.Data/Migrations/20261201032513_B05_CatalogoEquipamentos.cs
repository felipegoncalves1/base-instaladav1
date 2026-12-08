using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Techub.BaseInstalada.Data.Migrations
{
    /// <summary>
    /// Bloco B05 (Épico 3) — Catálogo de Equipamentos e réplica entre empresas (CAT-01, CAT-02, CAT-05, CAT-03, CAT-04):
    /// <list type="bullet">
    /// <item><b>Esquema (sempre):</b> sai o índice único do nome do Modelo (<c>ux_modelos_ativo_bu_nome_active</c>, CAT-02: o nome pode repetir); a
    /// coluna computada <c>nome_normalizado</c> (forma normalizada do nome, CAT-01) em <c>fabricantes</c>, <c>tecnologias</c> e <c>tipos_ativo</c>.</item>
    /// <item><b>Catálogo de permissões:</b> os módulos <c>fabricantes</c>, <c>tecnologias</c>, <c>tipos_ativo</c> e <c>modelos_ativo</c> (incluir,
    /// consultar, alterar e excluir) garantidos — já existem; nenhum perfil recebe permissão nova.</item>
    /// <item><b>Conversão do catálogo (CAT-05):</b> só sem pendência no relatório de verificação (<see cref="ConversaoSql"/>, as mesmas regras do
    /// <c>CatalogoConversaoRelatorio</c>): o excluído logicamente vira Inativo (trilha <c>conversao_&lt;tabela&gt;</c>), salvo o que continua excluído
    /// (sem uso e repetindo outro, ou que voltaria fora das regras); o Código de Terceiros do Modelo passa a ser o Código do Produto (mesma coluna,
    /// mesmo valor); marca <c>CATALOGO_CONVERSAO_CAT05</c> e, depois, as regras no banco (<see cref="RegrasNoBancoSql"/>: tamanhos 120/60/40, índice
    /// único do nome normalizado, do Part Number e do Código do Produto, Part Number e Código do Produto obrigatórios nos não excluídos).</item>
    /// </list>
    /// Com pendência, nada é convertido (a migration não falha): os registros são corrigidos na tela e o administrador global aciona
    /// <c>POST /api/v1/cadastros/conversao</c>. O modelo do EF descreve o estado convertido (como no B03). Caminho da recarga do MySQL: migrations até
    /// <c>20261129195149_AddCicloCodigoSequence</c> → ferramenta de carga → B01 → B02 → B03 → B04 → esta migration.
    /// </summary>
    public partial class B05_CatalogoEquipamentos : Migration
    {
        /// <summary>Chave de <c>system_configs</c> gravada quando a conversão roda (a mesma do <c>CatalogoConversaoService</c>).</summary>
        public const string ConversaoConfigKey = "CATALOGO_CONVERSAO_CAT05";

        /// <summary>Forma normalizada do nome (sem os espaços das pontas, internos reduzidos a um; caixa e acento pela collation do banco).</summary>
        private const string NomeNormalizadoTemplate =
            "REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(LTRIM(RTRIM({0})), N'  ', N' '), N'  ', N' '), N'  ', N' '), "
            + "N'  ', N' '), N'  ', N' '), N'  ', N' '), N'  ', N' '), N'  ', N' ')";

        private static readonly string[] Simples = ["fabricantes", "tecnologias", "tipos_ativo"];

        private static string Chave(string coluna) => string.Format(System.Globalization.CultureInfo.InvariantCulture, NomeNormalizadoTemplate, coluna);

        /// <summary>A coluna computada <c>nome_normalizado</c> (a mesma expressão do mapeamento).</summary>
        private static string ColunaNomeNormalizado(string tabela) =>
            $"ALTER TABLE [dbo].[{tabela}] ADD [nome_normalizado] AS CAST({Chave("[nome]")} AS nvarchar(120)) PERSISTED";

        /// <summary>Os quatro módulos no catálogo de permissões (já existem: garantidos e não excluídos), sem conceder a nenhum perfil.</summary>
        public static readonly string CatalogoPermissoesSql = string.Concat(new[] { "fabricantes", "tecnologias", "tipos_ativo", "modelos_ativo" }.Select(m => $"""
            IF NOT EXISTS (SELECT 1 FROM [dbo].[permissions] WHERE [module_name] = N'{m}')
                INSERT INTO [dbo].[permissions] ([module_name], [description], [created_at], [updated_at])
                VALUES (N'{m}', N'Permissoes de acesso ao modulo {m}', SYSDATETIME(), SYSDATETIME());
            ELSE
                UPDATE [dbo].[permissions] SET [deleted_at] = NULL, [updated_at] = SYSDATETIME()
                WHERE [module_name] = N'{m}' AND [deleted_at] IS NOT NULL;

            """));

        /// <summary>
        /// Relatório de verificação e conversão (CAT-05), sem as regras no banco. Comparação de nome e de código pela collation do banco
        /// (<c>_CI_AI</c>: sem caixa, sem acento, sem os espaços à direita). "Uso" = Modelo, Ativo ou item de integração que referencia o cadastro
        /// (inclusive excluído). Já convertida (marca presente) ou com pendência → nada.
        /// </summary>
        public static readonly string ConversaoSql = $"""
            IF NOT EXISTS (SELECT 1 FROM [dbo].[system_configs] WHERE [config_key] = N'{ConversaoConfigKey}')
            BEGIN
                DECLARE @cad TABLE ([tabela] nvarchar(20) COLLATE DATABASE_DEFAULT NOT NULL, [id] int NOT NULL, [bu] int NOT NULL,
                                    [chave] nvarchar(400) COLLATE DATABASE_DEFAULT NOT NULL, [tam] int NOT NULL, [excluido] bit NOT NULL,
                                    [usado] bit NOT NULL, [fica] bit NOT NULL DEFAULT 0);
                INSERT INTO @cad ([tabela], [id], [bu], [chave], [tam], [excluido], [usado])
                SELECT N'fabricantes', f.[id], f.[business_unit_id], {Chave("f.[nome]")}, DATALENGTH(f.[nome]) / 2,
                       CASE WHEN f.[deleted_at] IS NULL THEN 0 ELSE 1 END,
                       CASE WHEN EXISTS (SELECT 1 FROM [dbo].[modelos_ativo] u WHERE u.[fabricante_id] = f.[id])
                              OR EXISTS (SELECT 1 FROM [dbo].[ativos] u WHERE u.[fabricante_id] = f.[id])
                              OR EXISTS (SELECT 1 FROM [dbo].[escopo_contratado_itens] u WHERE u.[fabricante_id] = f.[id]) THEN 1 ELSE 0 END
                FROM [dbo].[fabricantes] f;
                INSERT INTO @cad ([tabela], [id], [bu], [chave], [tam], [excluido], [usado])
                SELECT N'tecnologias', t.[id], t.[business_unit_id], {Chave("t.[nome]")}, DATALENGTH(t.[nome]) / 2,
                       CASE WHEN t.[deleted_at] IS NULL THEN 0 ELSE 1 END,
                       CASE WHEN EXISTS (SELECT 1 FROM [dbo].[modelos_ativo] u WHERE u.[tecnologia_id] = t.[id])
                              OR EXISTS (SELECT 1 FROM [dbo].[ativos] u WHERE u.[tecnologia_id] = t.[id])
                              OR EXISTS (SELECT 1 FROM [dbo].[escopo_contratado_itens] u WHERE u.[tecnologia_id] = t.[id]) THEN 1 ELSE 0 END
                FROM [dbo].[tecnologias] t;
                INSERT INTO @cad ([tabela], [id], [bu], [chave], [tam], [excluido], [usado])
                SELECT N'tipos_ativo', t.[id], t.[business_unit_id], {Chave("t.[nome]")}, DATALENGTH(t.[nome]) / 2,
                       CASE WHEN t.[deleted_at] IS NULL THEN 0 ELSE 1 END,
                       CASE WHEN EXISTS (SELECT 1 FROM [dbo].[modelos_ativo] u WHERE u.[tipo_ativo_id] = t.[id])
                              OR EXISTS (SELECT 1 FROM [dbo].[ativos] u WHERE u.[tipo_ativo_id] = t.[id])
                              OR EXISTS (SELECT 1 FROM [dbo].[escopo_contratado_itens] u WHERE u.[tipo_ativo_id] = t.[id]) THEN 1 ELSE 0 END
                FROM [dbo].[tipos_ativo] t;

                -- O excluído sem uso que repete outro, ou que voltaria acima de 120, continua excluído.
                UPDATE c SET [fica] = 1 FROM @cad c
                WHERE c.[excluido] = 1 AND c.[usado] = 0
                  AND (c.[tam] > 120
                       OR EXISTS (SELECT 1 FROM @cad o WHERE o.[tabela] = c.[tabela] AND o.[bu] = c.[bu] AND o.[chave] = c.[chave] AND o.[id] <> c.[id]));

                DECLARE @mod TABLE ([id] int NOT NULL, [bu] int NOT NULL, [pn] nvarchar(400) COLLATE DATABASE_DEFAULT NULL,
                                    [cod] nvarchar(400) COLLATE DATABASE_DEFAULT NULL, [pn_tam] int NOT NULL, [cod_tam] int NOT NULL, [nome_tam] int NOT NULL,
                                    [excluido] bit NOT NULL, [usado] bit NOT NULL, [fica] bit NOT NULL DEFAULT 0);
                INSERT INTO @mod ([id], [bu], [pn], [cod], [pn_tam], [cod_tam], [nome_tam], [excluido], [usado])
                SELECT m.[id], m.[business_unit_id], NULLIF(LTRIM(RTRIM(m.[part_number])), N''), NULLIF(LTRIM(RTRIM(m.[codigo_terceiros])), N''),
                       ISNULL(DATALENGTH(m.[part_number]) / 2, 0), ISNULL(DATALENGTH(m.[codigo_terceiros]) / 2, 0), DATALENGTH(m.[nome]) / 2,
                       CASE WHEN m.[deleted_at] IS NULL THEN 0 ELSE 1 END,
                       CASE WHEN EXISTS (SELECT 1 FROM [dbo].[ativos] u WHERE u.[modelo_id] = m.[id])
                              OR EXISTS (SELECT 1 FROM [dbo].[escopo_contratado_itens] u WHERE u.[modelo_ativo_id] = m.[id]) THEN 1 ELSE 0 END
                FROM [dbo].[modelos_ativo] m;

                -- O Modelo excluído sem uso que repete o Part Number/Código de outro, ou que voltaria fora das regras, continua excluído.
                UPDATE m SET [fica] = 1 FROM @mod m
                WHERE m.[excluido] = 1 AND m.[usado] = 0
                  AND (m.[pn] IS NULL OR m.[cod] IS NULL OR m.[pn_tam] > 60 OR m.[cod_tam] > 40 OR m.[nome_tam] > 120
                       OR EXISTS (SELECT 1 FROM @mod o WHERE o.[bu] = m.[bu] AND o.[id] <> m.[id] AND (o.[pn] = m.[pn] OR o.[cod] = m.[cod])));

                IF NOT EXISTS (SELECT 1 FROM @cad c
                               WHERE c.[fica] = 0
                                 AND (c.[tam] > 120
                                      OR EXISTS (SELECT 1 FROM @cad o WHERE o.[fica] = 0 AND o.[tabela] = c.[tabela] AND o.[bu] = c.[bu]
                                                                        AND o.[chave] = c.[chave] AND o.[id] <> c.[id])))
                   AND NOT EXISTS (SELECT 1 FROM @mod m
                                   WHERE m.[fica] = 0
                                     AND (m.[pn] IS NULL OR m.[cod] IS NULL OR m.[pn_tam] > 60 OR m.[cod_tam] > 40 OR m.[nome_tam] > 120
                                          OR EXISTS (SELECT 1 FROM @mod o WHERE o.[fica] = 0 AND o.[bu] = m.[bu] AND o.[id] <> m.[id]
                                                                            AND (o.[pn] = m.[pn] OR o.[cod] = m.[cod]))))
                BEGIN
                    DECLARE @agora datetime2(0) = SYSDATETIME();
            {string.Concat(Simples.Select(t => $"""
                    INSERT INTO [dbo].[audit_logs] ([actor_user_id], [business_unit_id], [target_user_id], [action], [entity], [record_id], [result],
                                                    [old_values], [new_values], [created_at])
                    SELECT NULL, x.[business_unit_id], NULL, N'conversao_{t}', N'{t}', x.[id], N'SUCCESS',
                           (SELECT x.[status] AS [status], CONVERT(nvarchar(19), x.[deleted_at], 126) AS [deleted_at]
                            FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
                           (SELECT N'INATIVO' AS [status], NULL AS [deleted_at], N'Conversão CAT-05: cadastro excluído logicamente passa a Inativo.' AS [justificativa]
                            FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
                           @agora
                    FROM [dbo].[{t}] x JOIN @cad c ON c.[tabela] = N'{t}' AND c.[id] = x.[id]
                    WHERE c.[excluido] = 1 AND c.[fica] = 0;
                    UPDATE x SET x.[status] = N'INATIVO', x.[deleted_at] = NULL, x.[updated_at] = @agora
                    FROM [dbo].[{t}] x JOIN @cad c ON c.[tabela] = N'{t}' AND c.[id] = x.[id]
                    WHERE c.[excluido] = 1 AND c.[fica] = 0;

            """))}
                    INSERT INTO [dbo].[audit_logs] ([actor_user_id], [business_unit_id], [target_user_id], [action], [entity], [record_id], [result],
                                                    [old_values], [new_values], [created_at])
                    SELECT NULL, x.[business_unit_id], NULL, N'conversao_modelos_ativo', N'modelos_ativo', x.[id], N'SUCCESS',
                           (SELECT x.[status] AS [status], CONVERT(nvarchar(19), x.[deleted_at], 126) AS [deleted_at]
                            FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
                           (SELECT N'INATIVO' AS [status], NULL AS [deleted_at], N'Conversão CAT-05: cadastro excluído logicamente passa a Inativo.' AS [justificativa]
                            FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
                           @agora
                    FROM [dbo].[modelos_ativo] x JOIN @mod m ON m.[id] = x.[id]
                    WHERE m.[excluido] = 1 AND m.[fica] = 0;
                    UPDATE x SET x.[status] = N'INATIVO', x.[deleted_at] = NULL, x.[updated_at] = @agora
                    FROM [dbo].[modelos_ativo] x JOIN @mod m ON m.[id] = x.[id]
                    WHERE m.[excluido] = 1 AND m.[fica] = 0;

                    INSERT INTO [dbo].[system_configs] ([config_key], [config_value], [created_at], [updated_at])
                    VALUES (N'{ConversaoConfigKey}', CONVERT(nvarchar(19), @agora, 126), @agora, @agora);
                END;
            END;
            """;

        /// <summary>
        /// As regras da CAT-01/CAT-02 no banco, depois da conversão (marca presente) e uma vez só: nome com 120 (os três cadastros e o Modelo), Part
        /// Number com 60 e Código do Produto com 40 (os índices das colunas refeitos), o índice único do nome normalizado por empresa (a coluna
        /// computada refeita sobre o nome novo), os índices únicos do Part Number e do Código do Produto e o CHECK dos dois obrigatórios nos não
        /// excluídos. O excluído que continua excluído fica fora (filtro <c>[deleted_at] IS NULL</c>). Usado pela migration e pela conversão acionada
        /// pela Api (<c>CatalogoConversaoRepository</c>), na mesma transação da conversão. DDL por <c>EXEC</c> (as colunas refeitas são resolvidas na
        /// execução).
        /// </summary>
        public static readonly string RegrasNoBancoSql = $"""
            IF EXISTS (SELECT 1 FROM [dbo].[system_configs] WHERE [config_key] = N'{ConversaoConfigKey}')
               AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE [name] = N'ux_fabricantes_bu_nome_normalizado' AND [object_id] = OBJECT_ID(N'[dbo].[fabricantes]'))
            BEGIN
            {string.Concat(Simples.Select(t => $"""
                {DropIndex(t, $"ux_{t}_bu_nome_active")}
                {DropIndex(t, $"idx_{t}_bu_nome")}
                {Exec($"ALTER TABLE [dbo].[{t}] DROP COLUMN [nome_normalizado]")}
                {Exec($"ALTER TABLE [dbo].[{t}] ALTER COLUMN [nome] nvarchar(120) NOT NULL")}
                {Exec(ColunaNomeNormalizado(t))}
                {Exec($"CREATE INDEX [idx_{t}_bu_nome] ON [dbo].[{t}] ([business_unit_id], [nome])")}
                {Exec($"CREATE UNIQUE INDEX [ux_{t}_bu_nome_normalizado] ON [dbo].[{t}] ([business_unit_id], [nome_normalizado]) WHERE [deleted_at] IS NULL")}

            """))}
                {DropIndex("modelos_ativo", "idx_modelos_bu_nome")}
                {DropIndex("modelos_ativo", "idx_modelos_ativo_part_number")}
                {DropIndex("modelos_ativo", "idx_modelos_bu_part_number")}
                {DropIndex("modelos_ativo", "idx_modelos_ativo_codigo_terceiros")}
                {DropIndex("modelos_ativo", "idx_modelos_bu_codigo_terceiros")}
                {Exec("ALTER TABLE [dbo].[modelos_ativo] ALTER COLUMN [nome] nvarchar(120) NOT NULL")}
                {Exec("ALTER TABLE [dbo].[modelos_ativo] ALTER COLUMN [part_number] nvarchar(60) NULL")}
                {Exec("ALTER TABLE [dbo].[modelos_ativo] ALTER COLUMN [codigo_terceiros] nvarchar(40) NULL")}
                {Exec("CREATE INDEX [idx_modelos_bu_nome] ON [dbo].[modelos_ativo] ([business_unit_id], [nome])")}
                {Exec("CREATE INDEX [idx_modelos_ativo_part_number] ON [dbo].[modelos_ativo] ([part_number])")}
                {Exec("CREATE INDEX [idx_modelos_bu_part_number] ON [dbo].[modelos_ativo] ([business_unit_id], [part_number])")}
                {Exec("CREATE INDEX [idx_modelos_ativo_codigo_terceiros] ON [dbo].[modelos_ativo] ([codigo_terceiros])")}
                {Exec("CREATE INDEX [idx_modelos_bu_codigo_terceiros] ON [dbo].[modelos_ativo] ([business_unit_id], [codigo_terceiros])")}
                {Exec("CREATE UNIQUE INDEX [ux_modelos_ativo_bu_part_number] ON [dbo].[modelos_ativo] ([business_unit_id], [part_number]) WHERE [deleted_at] IS NULL")}
                {Exec("CREATE UNIQUE INDEX [ux_modelos_ativo_bu_codigo_produto] ON [dbo].[modelos_ativo] ([business_unit_id], [codigo_terceiros]) WHERE [deleted_at] IS NULL")}
                {Exec("ALTER TABLE [dbo].[modelos_ativo] ADD CONSTRAINT [chk_modelos_ativo_pn_codigo_obrigatorios] CHECK ([deleted_at] IS NOT NULL OR ([part_number] IS NOT NULL AND LTRIM(RTRIM([part_number])) <> N'' AND [codigo_terceiros] IS NOT NULL AND LTRIM(RTRIM([codigo_terceiros])) <> N''))")}
            END;
            """;

        private static string Exec(string ddl) => $"EXEC(N'{ddl.Replace("'", "''", StringComparison.Ordinal)}');";

        private static string DropIndex(string tabela, string indice) =>
            $"IF EXISTS (SELECT 1 FROM sys.indexes WHERE [name] = N'{indice}' AND [object_id] = OBJECT_ID(N'[dbo].[{tabela}]')) "
            + Exec($"DROP INDEX [{indice}] ON [dbo].[{tabela}]");

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ── Esquema (sempre): o nome do Modelo pode repetir (CAT-02) e a forma normalizada do nome (CAT-01) ──
            migrationBuilder.DropIndex(
                name: "ux_modelos_ativo_bu_nome_active",
                table: "modelos_ativo");

            // A coluna computada já com o tamanho final: antes da conversão (nome ainda com 160) o valor é cortado em 120, sem uso (o índice único só
            // nasce depois do relatório sem pendência, sobre a coluna refeita).
            foreach (var tabela in Simples)
                migrationBuilder.Sql(ColunaNomeNormalizado(tabela) + ";");

            // ── Dados: catálogo de permissões e a conversão (só sem pendência no relatório), depois as regras no banco ──
            migrationBuilder.Sql(CatalogoPermissoesSql);
            migrationBuilder.Sql(ConversaoSql);
            migrationBuilder.Sql(RegrasNoBancoSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Os dados da conversão (situações, trilha) e os módulos no catálogo não são desfeitos; a marca e as regras saem e os tamanhos voltam.
            migrationBuilder.Sql($"""
                {DropIndex("modelos_ativo", "ux_modelos_ativo_bu_part_number")}
                {DropIndex("modelos_ativo", "ux_modelos_ativo_bu_codigo_produto")}
                IF OBJECT_ID(N'[dbo].[chk_modelos_ativo_pn_codigo_obrigatorios]', N'C') IS NOT NULL
                    {Exec("ALTER TABLE [dbo].[modelos_ativo] DROP CONSTRAINT [chk_modelos_ativo_pn_codigo_obrigatorios]")}
                {Exec("ALTER TABLE [dbo].[modelos_ativo] ALTER COLUMN [nome] nvarchar(160) NOT NULL")}
                {Exec("ALTER TABLE [dbo].[modelos_ativo] ALTER COLUMN [part_number] nvarchar(120) NULL")}
                {Exec("ALTER TABLE [dbo].[modelos_ativo] ALTER COLUMN [codigo_terceiros] nvarchar(120) NULL")}
                IF NOT EXISTS (SELECT 1 FROM [dbo].[modelos_ativo] a JOIN [dbo].[modelos_ativo] b
                               ON a.[business_unit_id] = b.[business_unit_id] AND a.[nome] = b.[nome] AND a.[id] < b.[id]
                               WHERE a.[deleted_at] IS NULL AND b.[deleted_at] IS NULL)
                    {Exec("CREATE UNIQUE INDEX [ux_modelos_ativo_bu_nome_active] ON [dbo].[modelos_ativo] ([business_unit_id], [nome]) WHERE [deleted_at] IS NULL")}
                {string.Concat(Simples.Select(t => $"""
                    {DropIndex(t, $"ux_{t}_bu_nome_normalizado")}
                    {Exec($"ALTER TABLE [dbo].[{t}] DROP COLUMN [nome_normalizado]")}
                    {Exec($"ALTER TABLE [dbo].[{t}] ALTER COLUMN [nome] nvarchar(160) NOT NULL")}
                    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE [name] = N'ux_{t}_bu_nome_active' AND [object_id] = OBJECT_ID(N'[dbo].[{t}]'))
                        {Exec($"CREATE UNIQUE INDEX [ux_{t}_bu_nome_active] ON [dbo].[{t}] ([business_unit_id], [nome]) WHERE [deleted_at] IS NULL")}

                """))}
                DELETE FROM [dbo].[system_configs] WHERE [config_key] = N'{ConversaoConfigKey}';
                """);
        }
    }
}
