using System.Globalization;
using System.Text;
using Techub.Core.Application.Import;

namespace Techub.BaseInstalada.Application.Ativos.Importacao;

/// <summary>
/// Regras puras da importação de ativos (funções do ImportAtivosService do Node): leitura das linhas por título de coluna,
/// mapeamento dos títulos para os campos e classificação de cada linha em NOVA, SEM_ALTERACAO, SUBSTITUICAO ou
/// INCONSISTENTE. Comparações pela chave normalizada (sem acento, caixa, espaço nem pontuação).
/// </summary>
public static class ImportAtivosClassifier
{
    /// <summary>Campos e títulos aceitos (já normalizados), na ordem do Node.</summary>
    public static readonly IReadOnlyList<(string Field, string[] Aliases)> Columns =
    [
        ("descricao", ["descricao"]),
        ("modelo", ["modelo", "codigomodelo", "modelocodigo"]),
        ("numero_serie", ["numerodeserie", "numeroserie", "serie", "serial", "sn"]),
        ("numero_serie_logico", ["numerodeserielogico", "numeroserielogico", "serielogica", "snl"]),
        ("patrimonio", ["patrimonio"]),
        ("codigo_terceiros", ["codigodeterceiros", "codigoterceiros"]),
        ("status", ["situacao", "status"]),
    ];

    public static readonly IReadOnlyDictionary<string, string> CampoLabel = new Dictionary<string, string>
    {
        ["descricao"] = "Descrição", ["modelo"] = "Modelo", ["numero_serie"] = "Número de série",
        ["numero_serie_logico"] = "Número de série lógico", ["patrimonio"] = "Patrimônio", ["codigo_terceiros"] = "Código de terceiros",
        ["status"] = "Situação",
    };

    /// <summary>Situação da planilha (chave normalizada) → código. Bloco B10 (ABI-12): só Ativo e Baixado.</summary>
    private static readonly Dictionary<string, string> StatusPorChave = new()
    {
        ["ativo"] = "ATIVO", ["baixado"] = "BAIXADO",
    };

    /// <summary>Código → rótulo (ordem da mensagem de situação inválida; as antigas só para exibir o valor atual de um ativo ainda não convertido).</summary>
    private static readonly (string Code, string Label)[] StatusLabels =
    [
        ("ATIVO", "Ativo"), ("BAIXADO", "Baixado"),
    ];

    /// <summary>
    /// <c>normalizeKey</c> do Node: <c>String(v ?? '').normalize('NFD')</c>, sem os acentos combinantes (U+0300–U+036F), em
    /// minúsculas e só com <c>[a-z0-9]</c>.
    /// </summary>
    public static string NormalizeKey(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        var builder = new StringBuilder(value.Length);
        foreach (var c in value.Normalize(NormalizationForm.FormD))
        {
            if (c is >= '̀' and <= 'ͯ') continue;
            var lower = char.ToLowerInvariant(c);
            if (lower is >= 'a' and <= 'z' or >= '0' and <= '9') builder.Append(lower);
        }
        return builder.ToString();
    }

    /// <summary>
    /// Linhas de dados do <c>readSheet</c> do Node: cabeçalho na linha 1; cada linha seguinte vira <c>{ título: texto }</c> das
    /// colunas com título (título repetido: vale a última coluna); só entram linhas com algum valor nessas colunas.
    /// </summary>
    public static (IReadOnlyList<string> Headers, IReadOnlyList<ImportRow> Rows) ReadRows(SpreadsheetTable table)
    {
        var header = table.Rows.FirstOrDefault(r => r.Number == 1);
        var columns = new List<(int Column, string Title)>();
        if (header is not null)
            for (var c = 1; c <= header.Cells.Count; c++)
                if (header.Cell(c) is { Length: > 0 } title) columns.Add((c, title));

        var rows = new List<ImportRow>();
        foreach (var row in table.Rows.Where(r => r.Number > 1).OrderBy(r => r.Number))
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            var filled = false;
            foreach (var (column, title) in columns)
            {
                var text = row.Cell(column);
                if (text.Length > 0) filled = true;
                values[title] = text;
            }
            if (filled) rows.Add(new ImportRow(row.Number, values));
        }
        return (columns.Select(c => c.Title).ToList(), rows);
    }

    /// <summary>
    /// <c>mapHeaders</c>: título → campo pela chave normalizada (o primeiro título de cada campo vale). Sem Descrição ou Modelo
    /// devolve a mensagem de erro (e nulo no mapa).
    /// </summary>
    public static (IReadOnlyDictionary<string, string>? Map, string? Error) MapHeaders(IEnumerable<string> headers)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var header in headers)
        {
            var key = NormalizeKey(header);
            var field = Columns.FirstOrDefault(c => c.Aliases.Contains(key)).Field;
            if (field is not null && !map.ContainsKey(field)) map[field] = header;
        }
        var faltando = new[] { "descricao", "modelo" }.Where(f => !map.ContainsKey(f)).ToList();
        return faltando.Count > 0 ? (null, ImportAtivosMessages.ColunasAusentes(faltando.Select(f => CampoLabel[f]))) : (map, null);
    }

    /// <summary>Valor do campo na linha (coluna não mapeada = "").</summary>
    public static string Get(ImportRow row, IReadOnlyDictionary<string, string> headerMap, string field) =>
        headerMap.TryGetValue(field, out var header) && row.Values.TryGetValue(header, out var value) ? value.Trim() : string.Empty;

    /// <summary>Situação da planilha → código (<c>statusDe</c> da gravação: chave normalizada, ou o texto em maiúsculas).</summary>
    public static string? StatusDe(string texto) =>
        string.IsNullOrEmpty(texto) ? null : StatusPorChave.GetValueOrDefault(NormalizeKey(texto)) ?? texto.ToUpperInvariant();

    /// <summary><c>classificarLinhas</c> do Node (função pura: modelos e ativos vêm do banco).</summary>
    public static IReadOnlyList<ImportLinha> Classify(IReadOnlyList<ImportRow> rows, IReadOnlyDictionary<string, string> headerMap,
        IReadOnlyList<ImportModelo> modelos, IReadOnlyList<ImportAtivoExistente> ativos)
    {
        // Mapas do Node: o último registro com a mesma chave prevalece (Map.set).
        var modeloPorChave = new Dictionary<string, ImportModelo>(StringComparer.Ordinal);
        foreach (var m in modelos)
        {
            modeloPorChave[NormalizeKey(m.Nome)] = m;
            if (!string.IsNullOrEmpty(m.CodigoTerceiros)) modeloPorChave[NormalizeKey(m.CodigoTerceiros)] = m;
        }
        var modeloNome = new Dictionary<int, string>();
        foreach (var m in modelos) modeloNome[m.Id] = m.Nome;
        var porSerie = IndexBy(ativos, a => a.NumeroSerie);
        var porPatrimonio = IndexBy(ativos, a => a.Patrimonio);
        var porCodigo = IndexBy(ativos, a => a.CodigoTerceiros);

        // Repetidos na planilha (mesma série ou patrimônio em mais de uma linha)
        var vistos = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        foreach (var r in rows)
            foreach (var field in new[] { "numero_serie", "patrimonio" })
            {
                var v = NormalizeKey(Get(r, headerMap, field));
                if (v.Length == 0) continue;
                var key = $"{field}:{v}";
                if (!vistos.TryGetValue(key, out var linhas)) vistos[key] = linhas = [];
                linhas.Add(r.Linha);
            }

        return rows.Select(r =>
        {
            var dados = new ImportDados(Get(r, headerMap, "descricao"), Get(r, headerMap, "modelo"), Get(r, headerMap, "numero_serie"),
                Get(r, headerMap, "numero_serie_logico"), Get(r, headerMap, "patrimonio"), Get(r, headerMap, "codigo_terceiros"),
                Get(r, headerMap, "status"));
            var motivos = new List<string>();

            if (dados.Descricao.Length == 0) motivos.Add(ImportAtivosMessages.DescricaoObrigatoria);
            var modelo = dados.Modelo.Length > 0 ? modeloPorChave.GetValueOrDefault(NormalizeKey(dados.Modelo)) : null;
            if (dados.Modelo.Length == 0) motivos.Add(ImportAtivosMessages.ModeloObrigatorio);
            else if (modelo is null) motivos.Add($"Modelo \"{dados.Modelo}\" não encontrado no cadastro.");
            else if (modelo.Status != Domain.Cadastros.CadastroStatus.Ativo) motivos.Add($"Modelo \"{dados.Modelo}\" está inativo.");

            string? status = null;
            if (dados.Status.Length > 0)
            {
                var upper = dados.Status.ToUpperInvariant();
                status = StatusPorChave.GetValueOrDefault(NormalizeKey(dados.Status))
                         ?? (StatusPorChave.ContainsValue(upper) ? upper : null);
                if (status is null)
                    motivos.Add($"Situação \"{dados.Status}\" inválida. Use: {string.Join(", ", StatusLabels.Select(s => s.Label))}.");
            }

            // Bloco B10 (ABI-12): o número de série vai até 100 caracteres (na forma normalizada, como a gravação).
            if (Domain.Ativos.Ativo.NormalizarNumeroSerie(dados.NumeroSerie) is { Length: > Domain.Ativos.Ativo.NumeroSerieMaxLength })
                motivos.Add(AtivoMessages.NumeroSerieMaximo);

            var identificacao = FirstNonEmpty(dados.NumeroSerie, dados.Patrimonio, dados.CodigoTerceiros);
            if (identificacao is null) motivos.Add(ImportAtivosMessages.IdentificacaoObrigatoria);

            foreach (var field in new[] { "numero_serie", "patrimonio" })
            {
                var v = NormalizeKey(dados.Get(field));
                var linhas = v.Length > 0 ? vistos.GetValueOrDefault($"{field}:{v}") ?? [] : [];
                if (linhas.Count > 1)
                    motivos.Add($"{CampoLabel[field]} repetido na planilha (linhas {string.Join(", ", linhas.Select(l => l.ToString(CultureInfo.InvariantCulture)))}).");
            }

            var candidatos = new[]
            {
                dados.NumeroSerie.Length > 0 ? porSerie.GetValueOrDefault(NormalizeKey(dados.NumeroSerie)) : null,
                dados.Patrimonio.Length > 0 ? porPatrimonio.GetValueOrDefault(NormalizeKey(dados.Patrimonio)) : null,
                dados.CodigoTerceiros.Length > 0 ? porCodigo.GetValueOrDefault(NormalizeKey(dados.CodigoTerceiros)) : null,
            }.OfType<ImportAtivoExistente>().ToList();
            if (candidatos.Select(a => a.Id).Distinct().Count() > 1) motivos.Add(ImportAtivosMessages.AtivosDiferentes);

            var ident = identificacao ?? "—";
            var modeloId = modelo?.Id;
            if (motivos.Count > 0) return new ImportLinha(r.Linha, ident, dados, modeloId, ImportClassificacao.Inconsistente, null, [], motivos);

            var existente = candidatos.FirstOrDefault();
            if (existente is null) return new ImportLinha(r.Linha, ident, dados, modeloId, ImportClassificacao.Nova, null, [], motivos);

            var mudancas = new List<ImportMudanca>();
            void Compara(string campo, string? atual, string novo)
            {
                if (string.IsNullOrWhiteSpace(novo)) return; // vazio na planilha = mantém
                if (NormalizeKey(atual) != NormalizeKey(novo)) mudancas.Add(new ImportMudanca(campo, Exibe(atual), Exibe(novo)));
            }
            Compara("descricao", existente.Descricao, dados.Descricao);
            if (modelo is not null && modelo.Id != existente.ModeloId)
                mudancas.Add(new ImportMudanca("modelo",
                    existente.ModeloId is { } modeloAtual ? modeloNome.GetValueOrDefault(modeloAtual) : null, modelo.Nome));
            Compara("numero_serie", existente.NumeroSerie, dados.NumeroSerie);
            Compara("numero_serie_logico", existente.NumeroSerieLogico, dados.NumeroSerieLogico);
            Compara("patrimonio", existente.Patrimonio, dados.Patrimonio);
            Compara("codigo_terceiros", existente.CodigoTerceiros, dados.CodigoTerceiros);
            if (status is not null && status != existente.Status)
                mudancas.Add(new ImportMudanca("status", Label(existente.Status), Label(status)));

            return new ImportLinha(r.Linha, ident, dados, modeloId,
                mudancas.Count > 0 ? ImportClassificacao.Substituicao : ImportClassificacao.SemAlteracao, existente.Id, mudancas, motivos);
        }).ToList();
    }

    /// <summary>Contagem por classificação.</summary>
    public static ImportContagem Count(IReadOnlyList<ImportLinha> linhas) => new(
        linhas.Count(l => l.Classificacao == ImportClassificacao.Nova),
        linhas.Count(l => l.Classificacao == ImportClassificacao.SemAlteracao),
        linhas.Count(l => l.Classificacao == ImportClassificacao.Substituicao),
        linhas.Count(l => l.Classificacao == ImportClassificacao.Inconsistente));

    /// <summary>Rótulo da situação (código desconhecido, como veio).</summary>
    private static string Label(string status) => StatusLabels.FirstOrDefault(s => s.Code == status).Label ?? status;

    /// <summary><c>empty(v) ? null : String(v)</c>.</summary>
    private static string? Exibe(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private static string? FirstNonEmpty(params string[] values) => values.FirstOrDefault(v => v.Length > 0);

    private static Dictionary<string, ImportAtivoExistente> IndexBy(IEnumerable<ImportAtivoExistente> ativos, Func<ImportAtivoExistente, string?> key)
    {
        var index = new Dictionary<string, ImportAtivoExistente>(StringComparer.Ordinal);
        foreach (var a in ativos)
            if (!string.IsNullOrEmpty(key(a))) index[NormalizeKey(key(a))] = a;
        return index;
    }
}
