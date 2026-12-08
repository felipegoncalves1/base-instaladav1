using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Techub.BaseInstalada.Data.Migrations
{
    /// <summary>
    /// Bloco B08 (Épico 4, CLI.3) — Conversão das Localidades e dos vínculos atuais (CLI-07) e os ajustes de Base Instalada, Projeto, Contrato e
    /// Importação (AJ-BI-01, AJ-PRJ-01, AJ-CTR-01, AJ-API-01):
    /// <list type="bullet">
    /// <item><b>Esquema:</b> em <c>clientes</c>, o "Código da loja na planilha" (<c>codigo_loja_planilha</c>, 50 — o <c>codigo_localidade</c>), a
    /// Localidade de origem (<c>localidade_origem_id</c>) e a observação da conversão (<c>observacao</c>, 255 — "Convertido em lojas"), todos somente
    /// leitura; a tabela <c>vinculos_clientes_origens</c> (a ligação antiga — <c>cliente_projetos</c> ou <c>cliente_contratos</c> — que deu origem a
    /// cada Vínculo de Cliente convertido; o vínculo da junção de sobrepostos idênticos guarda todas). Nenhum DDL pela aplicação depois.</item>
    /// <item><b>Conversão (CLI-07):</b> só sem impedimento no relatório de verificação (<see cref="ConversaoSql"/>, as mesmas regras do
    /// <c>LocalidadeConversaoRelatorio</c>), numa só transação; com impedimento, nada é convertido (a migration não falha): a origem é corrigida na tela
    /// (a tela de Localidades continua até a conversão) e o administrador global aciona <c>POST /api/v1/clientes/conversao-localidades</c>. A conversão
    /// tira o módulo <c>localidades</c> do catálogo e grava a marca <c>CLIENTES_CONVERSAO_CLI07</c> (a partir dela, <c>/api/v1/localidades</c> responde
    /// 404). As tabelas <c>localidades</c>, <c>cliente_projetos</c> e <c>cliente_contratos</c> ficam preservadas, sem uso pela aplicação.</item>
    /// </list>
    /// Caminho da recarga do MySQL: migrations até <c>20261129195149_AddCicloCodigoSequence</c> → ferramenta de carga → B01 … B07 → esta migration
    /// (a conversão roda aqui se o relatório da base carregada estiver sem impedimento).
    /// </summary>
    public partial class B08_ConversaoLocalidades : Migration
    {
        /// <summary>Chave de <c>system_configs</c> gravada quando a conversão roda (a mesma do <c>LocalidadeConversaoService</c>).</summary>
        public const string ConversaoConfigKey = "CLIENTES_CONVERSAO_CLI07";

        /// <summary>Texto sem os espaços das pontas e com os internos reduzidos a um (o <c>Cliente.NormalizarTexto</c>); vazio = nulo.</summary>
        private static string Norm(string coluna) =>
            $"NULLIF(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(LTRIM(RTRIM({coluna})), N'  ', N' '), N'  ', N' '), N'  ', N' '), "
            + "N'  ', N' '), N'  ', N' '), N'  ', N' '), N'  ', N' '), N'  ', N' '), N'')";

        /// <summary>Texto aparado; vazio = nulo (o <c>Cliente.EmptyToNull</c>).</summary>
        private static string Trim(string coluna) => $"NULLIF(LTRIM(RTRIM({coluna})), N'')";

        /// <summary>CNPJ sem a pontuação (. - / e espaços), em maiúsculas (o <c>Cnpj.Normalize</c>).</summary>
        private static string Cnpj(string coluna) =>
            $"UPPER(REPLACE(REPLACE(REPLACE(REPLACE(ISNULL({coluna}, N''), N'.', N''), N'-', N''), N'/', N''), N' ', N''))";

        /// <summary>
        /// Chave da unicidade de CNPJ e endereço (o <c>Cliente.ChaveEndereco</c>: logradouro, número, complemento e CEP sem os espaços extras; caixa e
        /// acento pela collation do banco; o CEP pelos dígitos).
        /// </summary>
        private static string Chave(string logradouro, string numero, string complemento, string cep) =>
            $"ISNULL({Norm(logradouro)}, N'') + N'|' + ISNULL({Norm(numero)}, N'') + N'|' + ISNULL({Norm(complemento)}, N'') + N'|' "
            + $"+ REPLACE(REPLACE(REPLACE(ISNULL({cep}, N''), N'-', N''), N'.', N''), N' ', N'')";

        /// <summary>
        /// Relatório de verificação e conversão da CLI-07 — as mesmas regras do <c>LocalidadeConversaoRelatorio</c>/<c>LocalidadeConversaoService</c>.
        /// Já convertida (marca presente) ou com impedimento → nada (a migration não falha). Sem impedimento, numa só transação: cria os Clientes
        /// (lojas) das Localidades, inativa os clientes pai sem ciclo próprio ("Convertido em lojas"), completa e confere os códigos, reponta os ciclos,
        /// cria (ou junta) os Vínculos de Cliente com as origens, tira o módulo <c>localidades</c> do catálogo e grava a marca. As tabelas antigas ficam
        /// como estão. As pendências do relatório (código pendente, loja sem data confiável, CNPJ inválido, endereço incompleto) não impedem.
        /// </summary>
        public static readonly string ConversaoSql = $"""
            IF NOT EXISTS (SELECT 1 FROM [dbo].[system_configs] WHERE [config_key] = N'{ConversaoConfigKey}')
            BEGIN
                DECLARE @agora datetime2(0) = SYSDATETIME();

                -- 1. Localidades (todas, inclusive excluídas) com os campos calculados da loja.
                DECLARE @loc TABLE ([id] int NOT NULL PRIMARY KEY, [bu] int NOT NULL, [pai] int NOT NULL,
                                    [cod_bruto] nvarchar(200) COLLATE DATABASE_DEFAULT NULL, [cod] nvarchar(9) COLLATE DATABASE_DEFAULT NULL,
                                    [numero] nvarchar(400) COLLATE DATABASE_DEFAULT NULL, [nome_tam] int NOT NULL,
                                    [cnpj] nvarchar(60) COLLATE DATABASE_DEFAULT NOT NULL, [chave] nvarchar(1500) COLLATE DATABASE_DEFAULT NULL,
                                    [inativa] bit NOT NULL, [data_inativacao] date NOT NULL, [ciclo_aberto] bit NOT NULL);
                INSERT INTO @loc ([id], [bu], [pai], [cod_bruto], [cod], [numero], [nome_tam], [cnpj], [chave], [inativa], [data_inativacao], [ciclo_aberto])
                SELECT l.[id], l.[business_unit_id], l.[cliente_id], k.[t],
                       CASE WHEN k.[p] BETWEEN 2 AND 7 THEN
                                CASE WHEN LEN(k.[t]) - k.[p] BETWEEN 1 AND 2 AND LEFT(k.[t], k.[p] - 1) NOT LIKE N'%[^0-9]%'
                                          AND SUBSTRING(k.[t], k.[p] + 1, 10) NOT LIKE N'%[^0-9]%'
                                     THEN RIGHT(N'000000' + LEFT(k.[t], k.[p] - 1), 6) + N'/' + RIGHT(N'00' + SUBSTRING(k.[t], k.[p] + 1, 2), 2) END
                       END,
                       {Norm("l.[numero]")}, DATALENGTH(l.[nome]) / 2,
                       {Cnpj($"COALESCE({Trim("l.[cnpj_unidade]")}, pai.[cnpj])")},
                       CASE WHEN {Norm("l.[numero]")} IS NOT NULL THEN {Chave("l.[endereco]", "l.[numero]", "l.[complemento]", "l.[cep]")} END,
                       CASE WHEN l.[deleted_at] IS NOT NULL OR l.[status] <> N'ATIVO' THEN 1 ELSE 0 END,
                       CAST(COALESCE(l.[deleted_at], l.[updated_at]) AS date),
                       CASE WHEN EXISTS (SELECT 1 FROM [dbo].[base_instalada_ciclos] y
                                         WHERE y.[localidade_id] = l.[id] AND y.[deleted_at] IS NULL AND y.[status] NOT IN (N'ENCERRADO', N'CANCELADO'))
                            THEN 1 ELSE 0 END
                FROM [dbo].[localidades] l
                JOIN [dbo].[clientes] pai ON pai.[id] = l.[cliente_id]
                CROSS APPLY (SELECT {Trim("l.[codigo_terceiros]")} AS [t]) t0
                CROSS APPLY (SELECT t0.[t] AS [t], CHARINDEX(N'/', ISNULL(t0.[t], N'')) AS [p]) k;

                -- 2. Clientes atuais: código completado (no formato), chave do endereço em campos, situação e data efetiva da inativação (da trilha).
                DECLARE @cli TABLE ([id] int NOT NULL PRIMARY KEY, [bu] int NOT NULL, [cod] nvarchar(9) COLLATE DATABASE_DEFAULT NULL,
                                    [cnpj] nvarchar(60) COLLATE DATABASE_DEFAULT NOT NULL, [chave] nvarchar(1500) COLLATE DATABASE_DEFAULT NULL,
                                    [inativo] bit NOT NULL, [data_inativacao] date NULL);
                INSERT INTO @cli ([id], [bu], [cod], [cnpj], [chave], [inativo], [data_inativacao])
                SELECT c.[id], c.[business_unit_id],
                       CASE WHEN k.[p] BETWEEN 2 AND 7 THEN
                                CASE WHEN LEN(k.[t]) - k.[p] BETWEEN 1 AND 2 AND LEFT(k.[t], k.[p] - 1) NOT LIKE N'%[^0-9]%'
                                          AND SUBSTRING(k.[t], k.[p] + 1, 10) NOT LIKE N'%[^0-9]%'
                                     THEN RIGHT(N'000000' + LEFT(k.[t], k.[p] - 1), 6) + N'/' + RIGHT(N'00' + SUBSTRING(k.[t], k.[p] + 1, 2), 2) END
                       END,
                       {Cnpj("c.[cnpj]")},
                       CASE WHEN c.[numero] IS NOT NULL THEN {Chave("c.[endereco]", "c.[numero]", "c.[complemento]", "c.[cep]")} END,
                       CASE WHEN c.[status] = N'INATIVO' THEN 1 ELSE 0 END,
                       CASE WHEN c.[status] = N'INATIVO' THEN COALESCE(
                           (SELECT MAX(CAST(a.[created_at] AS date)) FROM [dbo].[audit_logs] a
                            WHERE a.[entity] = N'clientes' AND a.[record_id] = c.[id] AND a.[action] = N'inativacao_cliente'),
                           (SELECT MAX(CASE WHEN ISJSON(a.[old_values]) = 1 THEN TRY_CONVERT(date, JSON_VALUE(a.[old_values], '$.deleted_at')) END)
                            FROM [dbo].[audit_logs] a
                            WHERE a.[entity] = N'clientes' AND a.[record_id] = c.[id] AND a.[action] = N'conversao_cliente'),
                           CAST(c.[updated_at] AS date)) END
                FROM [dbo].[clientes] c
                CROSS APPLY (SELECT {Trim("c.[codigo_terceiros]")} AS [t]) t0
                CROSS APPLY (SELECT t0.[t] AS [t], CHARINDEX(N'/', ISNULL(t0.[t], N'')) AS [p]) k;

                -- 3. Candidatos a Vínculo de Cliente: cada ligação antiga × as lojas do cliente com ciclo no Projeto (ou no Contrato).
                DECLARE @cand TABLE ([tabela] nvarchar(20) COLLATE DATABASE_DEFAULT NOT NULL, [origem] int NOT NULL, [bu] int NOT NULL,
                                     [loja_loc] int NULL, [loja_cli] int NULL, [projeto] int NOT NULL, [contrato] int NULL,
                                     [inicio] date NULL, [fim] date NULL);
                WITH [lig] AS (
                    SELECT N'cliente_projetos' AS [tabela], o.[id], o.[business_unit_id] AS [bu], o.[cliente_id], o.[projeto_id] AS [projeto],
                           CAST(NULL AS int) AS [contrato], o.[ativo], o.[deleted_at], o.[updated_at]
                    FROM [dbo].[cliente_projetos] o
                    UNION ALL
                    SELECT N'cliente_contratos', o.[id], o.[business_unit_id], o.[cliente_id], k.[projeto_id], o.[contrato_id], o.[ativo], o.[deleted_at],
                           o.[updated_at]
                    FROM [dbo].[cliente_contratos] o
                    JOIN [dbo].[contratos] k ON k.[id] = o.[contrato_id]
                    WHERE k.[tipo] <> N'ADITIVO'),
                [lojas] AS (
                    SELECT g.[tabela], g.[id], l.[id] AS [loja_loc], CAST(NULL AS int) AS [loja_cli] FROM [lig] g JOIN @loc l ON l.[pai] = g.[cliente_id]
                    UNION ALL
                    SELECT g.[tabela], g.[id], NULL, g.[cliente_id] FROM [lig] g)
                INSERT INTO @cand ([tabela], [origem], [bu], [loja_loc], [loja_cli], [projeto], [contrato], [inicio], [fim])
                SELECT g.[tabela], g.[id], g.[bu], j.[loja_loc], j.[loja_cli], g.[projeto], g.[contrato], d.[inicio],
                       CASE WHEN g.[ativo] = 0 OR g.[deleted_at] IS NOT NULL THEN CAST(COALESCE(g.[deleted_at], g.[updated_at]) AS date)
                            ELSE (SELECT MIN(x.[d]) FROM (VALUES (CASE WHEN pai.[inativo] = 1 THEN pai.[data_inativacao] END),
                                                                  (CASE WHEN l.[inativa] = 1 THEN l.[data_inativacao] END)) x([d])) END
                FROM [lig] g
                JOIN [lojas] j ON j.[tabela] = g.[tabela] AND j.[id] = g.[id]
                LEFT JOIN @cli pai ON pai.[id] = g.[cliente_id]
                LEFT JOIN @loc l ON l.[id] = j.[loja_loc]
                CROSS APPLY (SELECT MIN(v.[d]) AS [inicio]
                             FROM [dbo].[base_instalada_ciclos] y
                             CROSS APPLY (VALUES (CAST(y.[data_nf_saida] AS date)), (CAST(y.[data_ativacao] AS date))) v([d])
                             WHERE y.[projeto_id] = g.[projeto]
                               AND ((j.[loja_loc] IS NOT NULL AND y.[localidade_id] = j.[loja_loc])
                                    OR (j.[loja_cli] IS NOT NULL AND y.[localidade_id] IS NULL AND y.[cliente_id] = j.[loja_cli]))) d
                WHERE EXISTS (SELECT 1 FROM [dbo].[base_instalada_ciclos] y
                              WHERE ((g.[contrato] IS NULL AND y.[projeto_id] = g.[projeto]) OR (g.[contrato] IS NOT NULL AND y.[contrato_id] = g.[contrato]))
                                AND ((j.[loja_loc] IS NOT NULL AND y.[localidade_id] = j.[loja_loc])
                                     OR (j.[loja_cli] IS NOT NULL AND y.[localidade_id] IS NULL AND y.[cliente_id] = j.[loja_cli])));

                -- Os candidatos sem data confiável não viram vínculo (pendência, não impedimento).
                DELETE FROM @cand WHERE [inicio] IS NULL;

                -- Grupos (mesma loja, Projeto e Contrato) e o Vínculo de Cliente já cadastrado que se cruza com eles.
                DECLARE @grp TABLE ([grp] int IDENTITY(1, 1) PRIMARY KEY, [bu] int NOT NULL, [loja_loc] int NULL, [loja_cli] int NULL, [projeto] int NOT NULL,
                                    [contrato] int NULL, [inicio] date NOT NULL, [fim] date NULL, [variacoes] int NOT NULL, [cruzam] int NOT NULL,
                                    [juntar] int NULL);
                INSERT INTO @grp ([bu], [loja_loc], [loja_cli], [projeto], [contrato], [inicio], [fim], [variacoes], [cruzam], [juntar])
                SELECT MIN(c.[bu]), c.[loja_loc], c.[loja_cli], c.[projeto], c.[contrato], MIN(c.[inicio]), MIN(c.[fim]),
                       COUNT(DISTINCT CONVERT(nvarchar(10), c.[inicio], 23) + N'|' + ISNULL(CONVERT(nvarchar(10), c.[fim], 23), N'-')), 0, NULL
                FROM @cand c
                GROUP BY c.[loja_loc], c.[loja_cli], c.[projeto], c.[contrato];
                UPDATE g SET [cruzam] = (SELECT COUNT(*) FROM [dbo].[vinculos_clientes] v
                                         WHERE v.[cliente_id] = g.[loja_cli] AND v.[projeto_id] = g.[projeto] AND ISNULL(v.[contrato_id], 0) = ISNULL(g.[contrato], 0)
                                           AND v.[encerrado_antes_do_inicio] = 0
                                           AND (g.[fim] IS NULL OR v.[vigencia_inicial] <= g.[fim]) AND (v.[vigencia_final] IS NULL OR g.[inicio] <= v.[vigencia_final])),
                             [juntar] = (SELECT MIN(v.[id]) FROM [dbo].[vinculos_clientes] v
                                         WHERE v.[cliente_id] = g.[loja_cli] AND v.[projeto_id] = g.[projeto] AND ISNULL(v.[contrato_id], 0) = ISNULL(g.[contrato], 0)
                                           AND v.[encerrado_antes_do_inicio] = 0 AND v.[vigencia_inicial] = g.[inicio]
                                           AND ((v.[vigencia_final] IS NULL AND g.[fim] IS NULL) OR v.[vigencia_final] = g.[fim]))
                FROM @grp g WHERE g.[loja_cli] IS NOT NULL AND g.[variacoes] = 1;

                -- 4. Impedimentos: com algum, a conversão não roda.
                IF NOT EXISTS (SELECT 1 FROM @loc WHERE [cod_bruto] IS NOT NULL AND [cod] IS NULL)
                   AND NOT EXISTS (SELECT 1 FROM (SELECT [bu], [cod] FROM @loc WHERE [cod] IS NOT NULL
                                                  UNION ALL SELECT [bu], [cod] FROM @cli WHERE [cod] IS NOT NULL) x
                                   GROUP BY x.[bu], x.[cod] HAVING COUNT(*) > 1)
                   AND NOT EXISTS (SELECT 1 FROM (SELECT [bu], [cnpj], [chave] FROM @loc WHERE [chave] IS NOT NULL
                                                  UNION ALL SELECT [bu], [cnpj], [chave] FROM @cli WHERE [chave] IS NOT NULL) x
                                   GROUP BY x.[bu], x.[cnpj], x.[chave] HAVING COUNT(*) > 1)
                   AND NOT EXISTS (SELECT 1 FROM @loc WHERE LEN([numero]) > 10 OR [nome_tam] > 255 OR ([inativa] = 1 AND [ciclo_aberto] = 1))
                   AND NOT EXISTS (SELECT 1 FROM [dbo].[cliente_contratos] o JOIN [dbo].[contratos] k ON k.[id] = o.[contrato_id] WHERE k.[tipo] = N'ADITIVO')
                   AND NOT EXISTS (SELECT 1 FROM @cand WHERE [fim] < [inicio])
                   AND NOT EXISTS (SELECT 1 FROM @grp WHERE [variacoes] > 1 OR ([cruzam] > 0 AND ([cruzam] > 1 OR [juntar] IS NULL)))
                BEGIN
                    -- 5. As lojas das Localidades.
                    INSERT INTO [dbo].[clientes] ([business_unit_id], [razao_social], [nome_fantasia], [cnpj], [endereco], [numero], [complemento], [bairro],
                                                  [cidade], [uf], [cep], [codigo_terceiros], [codigo_terceiros_conferido], [tipo], [responsavel_nome],
                                                  [responsavel_email], [responsavel_telefone], [status], [origem], [codigo_loja_planilha],
                                                  [localidade_origem_id], [created_at], [updated_at], [version])
                    SELECT l.[business_unit_id], pai.[razao_social], l.[nome], x.[cnpj], ISNULL({Norm("l.[endereco]")}, N''), x.[numero],
                           {Norm("l.[complemento]")}, {Norm("l.[bairro]")}, {Norm("l.[cidade]")}, {Trim("l.[estado]")},
                           CASE WHEN LEN(c.[t]) = 8 AND c.[t] NOT LIKE N'%[^0-9]%' THEN LEFT(c.[t], 5) + N'-' + RIGHT(c.[t], 3) ELSE c.[t] END,
                           x.[cod], CASE WHEN x.[cod] IS NULL THEN 0 ELSE 1 END, l.[tipo_localidade], {Trim("l.[responsavel_nome]")},
                           {Trim("l.[responsavel_email]")}, {Trim("l.[responsavel_telefone]")},
                           CASE WHEN x.[inativa] = 1 THEN N'INATIVO' ELSE N'ATIVO' END, N'INTERNO', {Trim("l.[codigo_localidade]")}, l.[id], @agora, @agora, 0
                    FROM [dbo].[localidades] l
                    JOIN @loc x ON x.[id] = l.[id]
                    JOIN [dbo].[clientes] pai ON pai.[id] = l.[cliente_id]
                    CROSS APPLY (SELECT {Trim("l.[cep]")} AS [t]) c;

                    DECLARE @mapa TABLE ([localidade] int NOT NULL PRIMARY KEY, [cliente] int NOT NULL);
                    INSERT INTO @mapa ([localidade], [cliente])
                    SELECT c.[localidade_origem_id], c.[id] FROM [dbo].[clientes] c JOIN @loc x ON x.[id] = c.[localidade_origem_id];

                    INSERT INTO [dbo].[audit_logs] ([actor_user_id], [business_unit_id], [target_user_id], [action], [entity], [record_id], [result],
                                                    [old_values], [new_values], [created_at])
                    SELECT NULL, c.[business_unit_id], NULL, N'conversao_localidade_cliente', N'clientes', c.[id], N'SUCCESS', NULL,
                           (SELECT l.[id] AS [localidade_origem_id], l.[nome] AS [localidade_nome], c.[codigo_loja_planilha] AS [codigo_loja_planilha],
                                   l.[cliente_id] AS [cliente_pai_id], CAST(CASE WHEN l.[deleted_at] IS NULL THEN 0 ELSE 1 END AS bit) AS [localidade_excluida],
                                   c.[razao_social] AS [razao_social], c.[nome_fantasia] AS [nome_fantasia], c.[cnpj] AS [cnpj],
                                   c.[codigo_terceiros] AS [codigo_terceiros], c.[status] AS [status],
                                   N'Conversão CLI-07: Localidade convertida em Cliente (loja).' AS [justificativa]
                            FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
                           @agora
                    FROM @mapa m
                    JOIN [dbo].[clientes] c ON c.[id] = m.[cliente]
                    JOIN [dbo].[localidades] l ON l.[id] = m.[localidade];

                    -- 6. Clientes pai sem ciclo próprio (inativados, "Convertido em lojas") e códigos completados e conferidos.
                    DECLARE @alt TABLE ([id] int NOT NULL PRIMARY KEY, [inativar] bit NOT NULL, [cod] nvarchar(9) COLLATE DATABASE_DEFAULT NULL,
                                        [troca_cod] bit NOT NULL);
                    INSERT INTO @alt ([id], [inativar], [cod], [troca_cod])
                    SELECT c.[id],
                           CASE WHEN c.[status] = N'ATIVO' AND EXISTS (SELECT 1 FROM [dbo].[localidades] l WHERE l.[cliente_id] = c.[id])
                                     AND NOT EXISTS (SELECT 1 FROM [dbo].[base_instalada_ciclos] y WHERE y.[cliente_id] = c.[id] AND y.[localidade_id] IS NULL)
                                THEN 1 ELSE 0 END,
                           x.[cod],
                           CASE WHEN x.[cod] IS NOT NULL AND (c.[codigo_terceiros] IS NULL
                                                             OR c.[codigo_terceiros] COLLATE Latin1_General_BIN <> x.[cod] COLLATE Latin1_General_BIN) THEN 1 ELSE 0 END
                    FROM [dbo].[clientes] c
                    JOIN @cli x ON x.[id] = c.[id]
                    WHERE (c.[status] = N'ATIVO' AND EXISTS (SELECT 1 FROM [dbo].[localidades] l WHERE l.[cliente_id] = c.[id])
                           AND NOT EXISTS (SELECT 1 FROM [dbo].[base_instalada_ciclos] y WHERE y.[cliente_id] = c.[id] AND y.[localidade_id] IS NULL))
                       OR (x.[cod] IS NOT NULL AND (c.[codigo_terceiros_conferido] = 0 OR c.[codigo_terceiros] COLLATE Latin1_General_BIN <> x.[cod] COLLATE Latin1_General_BIN));

                    INSERT INTO [dbo].[audit_logs] ([actor_user_id], [business_unit_id], [target_user_id], [action], [entity], [record_id], [result],
                                                    [old_values], [new_values], [created_at])
                    SELECT NULL, c.[business_unit_id], NULL, N'conversao_cliente_loja', N'clientes', c.[id], N'SUCCESS',
                           CASE WHEN a.[inativar] = 1 AND a.[troca_cod] = 1
                                     THEN (SELECT c.[status] AS [status], c.[observacao] AS [observacao], c.[codigo_terceiros] AS [codigo_terceiros]
                                           FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES)
                                WHEN a.[inativar] = 1
                                     THEN (SELECT c.[status] AS [status], c.[observacao] AS [observacao] FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES)
                                ELSE (SELECT c.[codigo_terceiros] AS [codigo_terceiros] FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES) END,
                           (SELECT CASE WHEN a.[inativar] = 1 THEN N'INATIVO' END AS [status], CASE WHEN a.[inativar] = 1 THEN N'Convertido em lojas' END AS [observacao],
                                   CASE WHEN a.[troca_cod] = 1 THEN a.[cod] END AS [codigo_terceiros],
                                   N'Conversão CLI-07: cliente pai com Localidades.' AS [justificativa]
                            FOR JSON PATH, WITHOUT_ARRAY_WRAPPER),
                           @agora
                    FROM @alt a
                    JOIN [dbo].[clientes] c ON c.[id] = a.[id]
                    WHERE a.[inativar] = 1 OR a.[troca_cod] = 1;

                    UPDATE c SET c.[status] = CASE WHEN a.[inativar] = 1 THEN N'INATIVO' ELSE c.[status] END,
                                 c.[observacao] = CASE WHEN a.[inativar] = 1 THEN N'Convertido em lojas' ELSE c.[observacao] END,
                                 c.[codigo_terceiros] = ISNULL(a.[cod], c.[codigo_terceiros]),
                                 c.[codigo_terceiros_conferido] = CASE WHEN a.[cod] IS NOT NULL THEN 1 ELSE c.[codigo_terceiros_conferido] END,
                                 c.[version] = c.[version] + 1, c.[updated_at] = @agora
                    FROM [dbo].[clientes] c
                    JOIN @alt a ON a.[id] = c.[id];

                    -- 7. Ciclos com Localidade: passam ao Cliente criado dela (o localidade_id fica preservado).
                    INSERT INTO [dbo].[audit_logs] ([actor_user_id], [business_unit_id], [target_user_id], [action], [entity], [record_id], [result],
                                                    [old_values], [new_values], [created_at])
                    SELECT NULL, y.[business_unit_id], NULL, N'conversao_ciclo_loja', N'base_instalada_ciclos', y.[id], N'SUCCESS',
                           (SELECT y.[cliente_id] AS [cliente_id], y.[localidade_id] AS [localidade_id] FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
                           (SELECT m.[cliente] AS [cliente_id], y.[localidade_id] AS [localidade_id],
                                   N'Conversão CLI-07: o ciclo passa ao Cliente (loja) criado da Localidade.' AS [justificativa]
                            FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
                           @agora
                    FROM [dbo].[base_instalada_ciclos] y
                    JOIN @mapa m ON m.[localidade] = y.[localidade_id];

                    UPDATE y SET y.[cliente_id] = m.[cliente], y.[version] = y.[version] + 1, y.[updated_at] = @agora
                    FROM [dbo].[base_instalada_ciclos] y
                    JOIN @mapa m ON m.[localidade] = y.[localidade_id];

                    -- 8. Vínculos de Cliente (novos, com as origens; ou as origens juntadas ao já cadastrado).
                    DECLARE @novos TABLE ([grp] int NOT NULL PRIMARY KEY, [vinculo] int NOT NULL);
                    MERGE [dbo].[vinculos_clientes] AS t
                    USING (SELECT g.[grp], g.[bu], ISNULL(m.[cliente], g.[loja_cli]) AS [cliente], g.[projeto], g.[contrato], g.[inicio], g.[fim]
                           FROM @grp g LEFT JOIN @mapa m ON m.[localidade] = g.[loja_loc]
                           WHERE g.[juntar] IS NULL) AS s
                    ON 1 = 0
                    WHEN NOT MATCHED THEN
                        INSERT ([business_unit_id], [cliente_id], [projeto_id], [contrato_id], [vigencia_inicial], [vigencia_final], [status],
                                [encerrado_antes_do_inicio], [justificativa], [created_at], [updated_at], [version])
                        VALUES (s.[bu], s.[cliente], s.[projeto], s.[contrato], s.[inicio], s.[fim],
                                CASE WHEN s.[fim] IS NULL THEN N'ATIVO' ELSE N'ENCERRADO' END, 0,
                                N'Conversão CLI-07: vínculo antigo convertido em Vínculo de Cliente.', @agora, @agora, 0)
                    OUTPUT s.[grp], inserted.[id] INTO @novos ([grp], [vinculo]);

                    INSERT INTO [dbo].[vinculos_clientes_origens] ([business_unit_id], [vinculo_cliente_id], [tabela_origem], [registro_origem_id], [created_at],
                                                                   [updated_at])
                    SELECT DISTINCT g.[bu], ISNULL(n.[vinculo], g.[juntar]), c.[tabela], c.[origem], @agora, @agora
                    FROM @grp g
                    LEFT JOIN @novos n ON n.[grp] = g.[grp]
                    JOIN @cand c ON ISNULL(c.[loja_loc], 0) = ISNULL(g.[loja_loc], 0) AND ISNULL(c.[loja_cli], 0) = ISNULL(g.[loja_cli], 0)
                                AND c.[projeto] = g.[projeto] AND ISNULL(c.[contrato], 0) = ISNULL(g.[contrato], 0);

                    INSERT INTO [dbo].[audit_logs] ([actor_user_id], [business_unit_id], [target_user_id], [action], [entity], [record_id], [result],
                                                    [old_values], [new_values], [created_at])
                    SELECT NULL, v.[business_unit_id], NULL, N'conversao_vinculo_cliente', N'vinculos_clientes', v.[id], N'SUCCESS', NULL,
                           (SELECT v.[cliente_id] AS [cliente_id], v.[projeto_id] AS [projeto_id], v.[contrato_id] AS [contrato_id],
                                   CONVERT(nvarchar(10), v.[vigencia_inicial], 23) AS [vigencia_inicial], CONVERT(nvarchar(10), v.[vigencia_final], 23) AS [vigencia_final],
                                   v.[status] AS [status], v.[encerrado_antes_do_inicio] AS [encerrado_antes_do_inicio], v.[justificativa] AS [justificativa],
                                   (SELECT STRING_AGG(o.[tabela_origem] + N':' + CAST(o.[registro_origem_id] AS nvarchar(20)), N'; ')
                                               WITHIN GROUP (ORDER BY CASE o.[tabela_origem] WHEN N'cliente_projetos' THEN 0 ELSE 1 END, o.[registro_origem_id])
                                    FROM [dbo].[vinculos_clientes_origens] o WHERE o.[vinculo_cliente_id] = v.[id]) AS [origens]
                            FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
                           @agora
                    FROM @novos n
                    JOIN [dbo].[vinculos_clientes] v ON v.[id] = n.[vinculo];

                    INSERT INTO [dbo].[audit_logs] ([actor_user_id], [business_unit_id], [target_user_id], [action], [entity], [record_id], [result],
                                                    [old_values], [new_values], [created_at])
                    SELECT NULL, g.[bu], NULL, N'conversao_vinculo_cliente_juntado', N'vinculos_clientes', g.[juntar], N'SUCCESS', NULL,
                           (SELECT (SELECT STRING_AGG(c.[tabela] + N':' + CAST(c.[origem] AS nvarchar(20)), N'; ')
                                               WITHIN GROUP (ORDER BY CASE c.[tabela] WHEN N'cliente_projetos' THEN 0 ELSE 1 END, c.[origem])
                                    FROM @cand c
                                    WHERE ISNULL(c.[loja_cli], 0) = ISNULL(g.[loja_cli], 0) AND c.[loja_loc] IS NULL
                                      AND c.[projeto] = g.[projeto] AND ISNULL(c.[contrato], 0) = ISNULL(g.[contrato], 0)) AS [origens],
                                   N'Conversão CLI-07: vínculo antigo convertido em Vínculo de Cliente.' AS [justificativa]
                            FOR JSON PATH, WITHOUT_ARRAY_WRAPPER),
                           @agora
                    FROM @grp g
                    WHERE g.[juntar] IS NOT NULL;

                    -- 9. Retirada da Localidade: o módulo sai do catálogo de permissões; a marca desliga a tela e a rota.
                    UPDATE rp SET rp.[deleted_at] = @agora
                    FROM [dbo].[role_permissions] rp
                    JOIN [dbo].[permissions] p ON p.[id] = rp.[permission_id]
                    WHERE p.[module_name] = N'localidades' AND rp.[deleted_at] IS NULL;
                    UPDATE [dbo].[permissions] SET [deleted_at] = @agora
                    WHERE [module_name] = N'localidades' AND [deleted_at] IS NULL;

                    INSERT INTO [dbo].[system_configs] ([config_key], [config_value], [created_at], [updated_at])
                    VALUES (N'{ConversaoConfigKey}', CONVERT(nvarchar(19), @agora, 126), @agora, @agora);
                END
            END
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "codigo_loja_planilha",
                table: "clientes",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "localidade_origem_id",
                table: "clientes",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observacao",
                table: "clientes",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "vinculos_clientes_origens",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    vinculo_cliente_id = table.Column<int>(type: "int", nullable: false),
                    tabela_origem = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    registro_origem_id = table.Column<int>(type: "int", nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_vinculos_clientes_origens_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_vinculos_clientes_origens_updated_at")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vinculos_clientes_origens", x => x.id);
                    table.CheckConstraint("CK_vinculos_clientes_origens_tabela", "[tabela_origem] IN (N'cliente_projetos', N'cliente_contratos')");
                    table.ForeignKey(
                        name: "vinculos_clientes_origens_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "vinculos_clientes_origens_vinculo_cliente_id_foreign",
                        column: x => x.vinculo_cliente_id,
                        principalTable: "vinculos_clientes",
                        principalColumn: "id");
                });

            migrationBuilder.CreateIndex(
                name: "idx_vinculos_clientes_origens_registro",
                table: "vinculos_clientes_origens",
                columns: new[] { "tabela_origem", "registro_origem_id" });

            migrationBuilder.CreateIndex(
                name: "ux_vinculos_clientes_origens",
                table: "vinculos_clientes_origens",
                columns: new[] { "vinculo_cliente_id", "tabela_origem", "registro_origem_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "vinculos_clientes_origens_business_unit_id_foreign",
                table: "vinculos_clientes_origens",
                column: "business_unit_id");

            migrationBuilder.Sql(ConversaoSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // A conversão (dados) não é desfeita: os Clientes criados, os ciclos repontados e os Vínculos de Cliente continuam (a trilha também).
            migrationBuilder.DropTable(
                name: "vinculos_clientes_origens");

            migrationBuilder.DropColumn(
                name: "codigo_loja_planilha",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "localidade_origem_id",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "observacao",
                table: "clientes");
        }
    }
}
