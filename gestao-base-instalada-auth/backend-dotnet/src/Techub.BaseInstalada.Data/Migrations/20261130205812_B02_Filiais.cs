using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Techub.BaseInstalada.Data.Migrations
{
    /// <summary>
    /// Bloco B02 (Épico 1, EMP.3) — Filial no modelo do Novo OE (FIL-01) e filial nas NFs do ciclo (AJ-BI-03). Sem mudança de esquema: os
    /// nomes e os tamanhos das colunas de <c>filiais</c> continuam (<c>codigo</c> 50 = Código da Filial no ERP, regra de 30 na aplicação;
    /// <c>nome</c> 200 = Descrição, regra de 120 na aplicação), o índice único <c>ux_filiais_bu_codigo</c> (empresa + código, só não excluídas,
    /// sem caixa nem acento pela collation do banco) já vale entre as Ativas e as Inativas. Só dados:
    /// <list type="bullet">
    /// <item><b>Catálogo:</b> o módulo <c>filiais</c> (incluir, consultar, alterar e excluir) garantido no catálogo de permissões — já existe;
    /// nenhum perfil recebe permissão nova.</item>
    /// <item><b>Conversão das filiais atuais:</b> só se o relatório estiver sem pendência (código com mais de 30, código repetido na empresa sem
    /// diferenciar maiúsculas, descrição com mais de 120 — sobre as não excluídas e as excluídas que viram Inativas): a filial excluída
    /// logicamente vira Inativa, com a trilha <c>conversao_filial</c>, salvo a que repete o código de outra e não tem uso (ciclo ou NF), que
    /// continua excluída, fora da conversão e da unicidade; marca <c>FILIAIS_CONVERSAO_FIL01</c> em <c>system_configs</c>. Com pendência, nada
    /// é convertido (a migration não falha): o administrador global corrige na edição e aciona <c>POST /api/v1/filiais/conversao</c>. As mesmas
    /// regras do <c>FilialConversaoRelatorio</c> (Application).</item>
    /// </list>
    /// Caminho da recarga do MySQL: migrations até <c>20261129195149_AddCicloCodigoSequence</c> → ferramenta de carga → B01 → esta migration.
    /// </summary>
    public partial class B02_Filiais : Migration
    {
        /// <summary>Chave de <c>system_configs</c> gravada quando a conversão das filiais roda (a mesma do <c>FilialConversaoService</c>).</summary>
        public const string ConversaoConfigKey = "FILIAIS_CONVERSAO_FIL01";

        /// <summary>O módulo <c>filiais</c> no catálogo de permissões (já existe: garantido e não excluído), sem conceder a nenhum perfil.</summary>
        public const string CatalogoFiliaisSql = """
            IF NOT EXISTS (SELECT 1 FROM [dbo].[permissions] WHERE [module_name] = N'filiais')
                INSERT INTO [dbo].[permissions] ([module_name], [description], [created_at], [updated_at])
                VALUES (N'filiais', N'Permissoes de acesso ao modulo filiais', SYSDATETIME(), SYSDATETIME());
            ELSE
                UPDATE [dbo].[permissions] SET [deleted_at] = NULL, [updated_at] = SYSDATETIME()
                WHERE [module_name] = N'filiais' AND [deleted_at] IS NOT NULL;
            """;

        /// <summary>
        /// Conversão das filiais (FIL-01). A comparação do código usa a collation do banco (<c>_CI_AI</c>: sem caixa, sem acento e sem os espaços à
        /// direita), a mesma do índice único. "Uso" = algum ciclo (mesmo excluído) com a filial como de saída ou de entrada. Já convertida (marca
        /// presente) → nada.
        /// </summary>
        public const string ConversaoSql = """
            IF NOT EXISTS (SELECT 1 FROM [dbo].[system_configs] WHERE [config_key] = N'FILIAIS_CONVERSAO_FIL01')
            BEGIN
                DECLARE @permanecem TABLE ([id] int NOT NULL PRIMARY KEY);
                INSERT INTO @permanecem ([id])
                SELECT f.[id] FROM [dbo].[filiais] f
                WHERE f.[deleted_at] IS NOT NULL
                  AND NOT EXISTS (SELECT 1 FROM [dbo].[base_instalada_ciclos] c
                                  WHERE c.[filial_saida_id] = f.[id] OR c.[nf_devolucao_filial_entrada_id] = f.[id])
                  AND EXISTS (SELECT 1 FROM [dbo].[filiais] o
                              WHERE o.[business_unit_id] = f.[business_unit_id] AND o.[id] <> f.[id] AND o.[codigo] = f.[codigo]);

                IF NOT EXISTS (
                    SELECT 1 FROM [dbo].[filiais] f
                    WHERE NOT EXISTS (SELECT 1 FROM @permanecem p WHERE p.[id] = f.[id])
                      AND (DATALENGTH(f.[codigo]) / 2 > 30
                           OR DATALENGTH(f.[nome]) / 2 > 120
                           OR EXISTS (SELECT 1 FROM [dbo].[filiais] o
                                      WHERE o.[business_unit_id] = f.[business_unit_id] AND o.[id] <> f.[id] AND o.[codigo] = f.[codigo]
                                        AND NOT EXISTS (SELECT 1 FROM @permanecem p2 WHERE p2.[id] = o.[id]))))
                BEGIN
                    DECLARE @agora datetime2(0) = SYSDATETIME();
                    INSERT INTO [dbo].[audit_logs] ([actor_user_id], [business_unit_id], [target_user_id], [action], [entity], [record_id], [result],
                                                    [old_values], [new_values], [created_at])
                    SELECT NULL, f.[business_unit_id], NULL, N'conversao_filial', N'filiais', f.[id], N'SUCCESS',
                           (SELECT f.[status] AS [status], CONVERT(nvarchar(19), f.[deleted_at], 126) AS [deleted_at]
                            FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
                           (SELECT N'INATIVO' AS [status], NULL AS [deleted_at],
                                   N'Conversão FIL-01: filial excluída logicamente passa a Inativa.' AS [justificativa]
                            FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
                           @agora
                    FROM [dbo].[filiais] f
                    WHERE f.[deleted_at] IS NOT NULL AND NOT EXISTS (SELECT 1 FROM @permanecem p WHERE p.[id] = f.[id]);

                    UPDATE f SET f.[status] = N'INATIVO', f.[deleted_at] = NULL, f.[version] = f.[version] + 1, f.[updated_at] = @agora
                    FROM [dbo].[filiais] f
                    WHERE f.[deleted_at] IS NOT NULL AND NOT EXISTS (SELECT 1 FROM @permanecem p WHERE p.[id] = f.[id]);

                    INSERT INTO [dbo].[system_configs] ([config_key], [config_value], [created_at], [updated_at])
                    VALUES (N'FILIAIS_CONVERSAO_FIL01', CONVERT(nvarchar(19), @agora, 126), @agora, @agora);
                END;
            END;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(CatalogoFiliaisSql);
            migrationBuilder.Sql(ConversaoSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Os dados da conversão (filiais Inativas, trilha) e o módulo no catálogo não são desfeitos; a marca sai.
            migrationBuilder.Sql("DELETE FROM [dbo].[system_configs] WHERE [config_key] = N'FILIAIS_CONVERSAO_FIL01';");
        }
    }
}
