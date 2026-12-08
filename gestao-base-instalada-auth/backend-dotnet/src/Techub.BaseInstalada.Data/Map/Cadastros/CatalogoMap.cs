namespace Techub.BaseInstalada.Data.Map.Cadastros;

/// <summary>Peças de mapeamento comuns do catálogo de equipamentos (bloco B05 — CAT-01, CAT-02, CAT-05).</summary>
internal static class CatalogoMap
{
    /// <summary>Coluna computada com a forma normalizada do nome (propriedade de sombra).</summary>
    public const string NomeNormalizado = "nome_normalizado";

    /// <summary>
    /// Forma normalizada do nome: sem os espaços das pontas e com os espaços internos reduzidos a um (oito passadas de "dois espaços → um" cobrem
    /// sequências de até 256 espaços; o nome tem no máximo 160). A comparação sem caixa e sem acento é a da collation do banco
    /// (<c>Latin1_General_100_CI_AI</c>). A mesma expressão da migration <c>B05_CatalogoEquipamentos</c> e de <c>CatalogoRegras.ChaveNome</c>.
    /// </summary>
    public const string NomeNormalizadoSql =
        "CAST(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(LTRIM(RTRIM([nome])), N'  ', N' '), N'  ', N' '), N'  ', N' '), "
        + "N'  ', N' '), N'  ', N' '), N'  ', N' '), N'  ', N' '), N'  ', N' ') AS nvarchar(120))";

    /// <summary>Part Number e Código do Produto obrigatórios no Modelo não excluído (CAT-02, aplicado pela conversão da CAT-05).</summary>
    public const string ModeloObrigatoriosSql =
        "[deleted_at] IS NOT NULL OR ([part_number] IS NOT NULL AND LTRIM(RTRIM([part_number])) <> N'' "
        + "AND [codigo_terceiros] IS NOT NULL AND LTRIM(RTRIM([codigo_terceiros])) <> N'')";
}
