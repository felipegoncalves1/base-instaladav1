using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Techub.BaseInstalada.Domain.Filiais;
using Techub.Core.Domain.Entities;
using CnpjValue = Techub.Core.Domain.ValueObjects.Cnpj;

namespace Techub.BaseInstalada.Domain.Clientes;

/// <summary>Situações do cliente (<c>clientes.status</c>).</summary>
public static class ClienteStatus
{
    public const string Ativo = "ATIVO";
    public const string Inativo = "INATIVO";

    public static readonly IReadOnlyList<string> All = [Ativo, Inativo];

    public static bool IsValid(string? status) => status is not null && All.Contains(status);
}

/// <summary>
/// Origem do Cliente (loja) (bloco B06 — CLI-08): Interno (tela, importação do escopo feita por usuário, conversão das Localidades) ou Integração
/// (credencial técnica de integração ou confirmação de Solicitação do OE — ainda não existem). Definida pela aplicação na inclusão; não muda.
/// </summary>
public static class ClienteOrigem
{
    public const string Interno = "INTERNO";
    public const string Integracao = "INTEGRACAO";

    public static readonly IReadOnlyList<string> All = [Interno, Integracao];

    public static string Label(string? origem) => origem switch
    {
        Interno => "Interno",
        Integracao => "Integração",
        _ => origem ?? string.Empty,
    };
}

/// <summary>Tipo da loja (CLI-01, opcional, só da Base Instalada): os mesmos valores do tipo da Localidade, que a CLI-07 converte.</summary>
public static class ClienteTipo
{
    public static readonly IReadOnlyList<string> All = ["MATRIZ", "FILIAL", "CD", "LOJA", "ESCRITORIO", "UNIDADE", "OUTRO"];

    /// <summary>Rótulos na ordem da lista ("Matriz, Filial, CD, Loja, Escritório, Unidade ou Outro").</summary>
    public static readonly IReadOnlyList<string> Labels = ["Matriz", "Filial", "CD", "Loja", "Escritório", "Unidade", "Outro"];

    /// <summary>O código do tipo informado (sem caixa e sem acento: "Escritório" ou "escritorio" → ESCRITORIO); fora da lista = nulo.</summary>
    public static string? Normalizar(string? valor)
    {
        var chave = Cliente.ChaveTexto(valor);
        return All.FirstOrDefault(t => t == chave);
    }
}

/// <summary>
/// Regras do Cliente (loja) no modelo do Novo OE (bloco B06 — CLI-01, CLI-02 e CLI-08): campos e tamanhos, Código de Terceiros <c>CCCCCC/LL</c>
/// completado com zeros e as chaves de comparação das unicidades (Código de Terceiros e CNPJ + endereço), iguais às do banco (collation
/// <c>_CI_AI</c>: sem caixa e sem acento).
/// </summary>
public partial class Cliente
{
    public const int RazaoSocialMaxLength = 255;
    public const int NomeFantasiaMaxLength = 255;
    public const int EnderecoMaxLength = 255;
    public const int NumeroMaxLength = 10;
    public const int ComplementoMaxLength = 100;
    public const int BairroMaxLength = 100;
    public const int CidadeMaxLength = 100;
    public const int ResponsavelNomeMaxLength = 150;
    public const int ResponsavelEmailMaxLength = 150;
    public const int ResponsavelTelefoneMaxLength = 20;

    /// <summary>Código de Terceiros depois de completado: 9 caracteres (<c>CCCCCC/LL</c>).</summary>
    public const int CodigoTerceirosLength = 9;

    /// <summary>As 27 unidades federativas (a mesma lista da filial).</summary>
    public static IReadOnlyList<string> Ufs => Filial.Ufs;

    public static bool UfValida(string? uf) => Filial.UfValida(uf);

    /// <summary>
    /// Registro com os campos mínimos (o cliente anterior à CLI-01: endereço numa linha só em <c>endereco</c>, sem número, bairro, cidade, UF e CEP):
    /// CNPJ normalizado (sem pontuação, maiúsculas); situação inválida ou ausente vira ATIVO; origem Interno. Usado pelos dados de teste e de carga; a
    /// inclusão pela tela segue a CLI-01 (<c>ClienteService</c>).
    /// </summary>
    public static Cliente Create(int businessUnitId, string razaoSocial, string? nomeFantasia, string cnpj, string endereco,
        string? codigoTerceiros, string? status) => new()
    {
        BusinessUnitId = businessUnitId,
        RazaoSocial = razaoSocial,
        NomeFantasia = EmptyToNull(nomeFantasia),
        Cnpj = CnpjValue.Normalize(cnpj),
        Endereco = endereco,
        CodigoTerceiros = EmptyToNull(codigoTerceiros),
        Status = ClienteStatus.IsValid(status) ? status! : ClienteStatus.Ativo,
        Origem = ClienteOrigem.Interno,
    };

    /// <summary>Justificativa da inativação e da reativação (CLI-06): até 1000 caracteres [proposta].</summary>
    public const int JustificativaMaxLength = 1000;

    /// <summary>
    /// Inativação (bloco B07 — CLI-06): só o Ativo; muda só a situação — sem exclusão lógica, o cliente continua na lista e no histórico. Falso = a
    /// transição não cabe (nada muda).
    /// </summary>
    public bool Inativar()
    {
        if (Status != ClienteStatus.Ativo) return false;
        Status = ClienteStatus.Inativo;
        return true;
    }

    /// <summary>Reativação (CLI-06): só o Inativo volta a Ativo. Falso = a transição não cabe (nada muda).</summary>
    public bool Reativar()
    {
        if (Status != ClienteStatus.Inativo) return false;
        Status = ClienteStatus.Ativo;
        return true;
    }

    /// <summary>O CNPJ informado é diferente do atual (só então os dígitos verificadores são conferidos).</summary>
    public bool CnpjDiffers(string normalizedCnpj) =>
        !string.Equals(normalizedCnpj, CnpjValue.Normalize(Cnpj), StringComparison.Ordinal);

    /// <summary>O endereço está em campos (CLI-01): o cliente anterior à CLI-01 tem o endereço numa linha só e não tem o Número.</summary>
    public bool EnderecoEmCampos => Numero is not null;

    /// <summary>"Código da loja na planilha" (CLI-07): até 50 caracteres, o tamanho do <c>codigo_localidade</c> da Localidade.</summary>
    public const int CodigoLojaPlanilhaMaxLength = 50;

    /// <summary>Observação da conversão: até 255 caracteres.</summary>
    public const int ObservacaoMaxLength = 255;

    /// <summary>Observação do cliente pai com Localidades e sem ciclo próprio, inativado pela conversão (CLI-07, regra 3).</summary>
    public const string ObservacaoConvertidoEmLojas = "Convertido em lojas";

    /// <summary>Aviso do cliente com o endereço incompleto (CLI-07, regra 2 — o endereço numa linha só ou a loja convertida sem um dos campos).</summary>
    public const string AvisoEnderecoACompletar = "Endereço a completar";

    /// <summary>Aviso do cliente sem Código de Terceiros (CLI-07, regra 7).</summary>
    public const string AvisoCodigoTerceirosObrigatorio = "Código de Terceiros obrigatório";

    /// <summary>
    /// O endereço tem os campos obrigatórios da CLI-01 (logradouro, número, bairro, cidade, UF e CEP): sem algum deles, o cliente fica com o aviso
    /// "Endereço a completar" até a edição (CLI-07).
    /// </summary>
    public bool EnderecoCompleto => EnderecoCompletoDe(Endereco, Numero, Bairro, Cidade, Uf, Cep);

    /// <summary>Sem Código de Terceiros (pendente): a loja não é conciliada nem passa ciclo a Ativo até o código ser informado (CLI-07, AJ-BI-01).</summary>
    public bool CodigoTerceirosPendente => string.IsNullOrWhiteSpace(CodigoTerceiros);

    /// <summary>Os avisos do cadastro (CLI-07): "Endereço a completar" e "Código de Terceiros obrigatório", nessa ordem.</summary>
    public IReadOnlyList<string> Avisos() => AvisosDe(Endereco, Numero, Bairro, Cidade, Uf, Cep, CodigoTerceiros);

    /// <summary>Os campos obrigatórios do endereço da CLI-01 (logradouro, número, bairro, cidade, UF e CEP) estão preenchidos?</summary>
    public static bool EnderecoCompletoDe(string? endereco, string? numero, string? bairro, string? cidade, string? uf, string? cep) =>
        !string.IsNullOrWhiteSpace(endereco) && !string.IsNullOrWhiteSpace(numero) && !string.IsNullOrWhiteSpace(bairro)
        && !string.IsNullOrWhiteSpace(cidade) && !string.IsNullOrWhiteSpace(uf) && !string.IsNullOrWhiteSpace(cep);

    /// <summary>Os avisos a partir dos campos (para as listas montadas por projeção).</summary>
    public static IReadOnlyList<string> AvisosDe(string? endereco, string? numero, string? bairro, string? cidade, string? uf, string? cep,
        string? codigoTerceiros)
    {
        var avisos = new List<string>(2);
        if (!EnderecoCompletoDe(endereco, numero, bairro, cidade, uf, cep)) avisos.Add(AvisoEnderecoACompletar);
        if (string.IsNullOrWhiteSpace(codigoTerceiros)) avisos.Add(AvisoCodigoTerceirosObrigatorio);
        return avisos;
    }

    /// <summary>Texto aparado; vazio vira nulo (o <c>(x || '').trim() || null</c> do Node).</summary>
    public static string? EmptyToNull(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    // ── Código de Terceiros (CLI-01) ─────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Código de Terceiros no formato <c>CCCCCC/LL</c> com os zeros à esquerda completados ("244/4" → "000244/04"), o mesmo formato do Novo OE
    /// (<c>^(\d{1,6})/(\d{1,2})$</c>). Fora do formato = nulo ("24A/04", "1234567/01", "000244/123", "000244-04").
    /// </summary>
    public static string? CompletarCodigoTerceiros(string? valor)
    {
        var texto = valor?.Trim();
        if (string.IsNullOrEmpty(texto)) return null;
        var match = CodigoTerceirosPattern().Match(texto);
        return match.Success ? $"{match.Groups[1].Value.PadLeft(6, '0')}/{match.Groups[2].Value.PadLeft(2, '0')}" : null;
    }

    /// <summary>
    /// As formas gravadas que correspondem ao mesmo código completado ("000244/04" ← "244/4", "0244/04"...): a unicidade compara também com os códigos
    /// anteriores à CLI-01 gravados sem os zeros, que a CLI-07 completa.
    /// </summary>
    public static IReadOnlyList<string> FormasDoCodigo(string completo)
    {
        var partes = completo.Split('/');
        var cliente = partes[0].TrimStart('0');
        var loja = partes[1].TrimStart('0');
        var clientes = Enumerable.Range(Math.Max(cliente.Length, 1), 6 - Math.Max(cliente.Length, 1) + 1).Select(n => cliente.PadLeft(n, '0'));
        var lojas = Enumerable.Range(Math.Max(loja.Length, 1), 2 - Math.Max(loja.Length, 1) + 1).Select(n => loja.PadLeft(n, '0')).ToList();
        return clientes.SelectMany(c => lojas.Select(l => $"{c}/{l}")).Distinct().ToList();
    }

    /// <summary>O código do cliente da rede ("244" → "000244"): os 6 dígitos antes da barra, completados com zeros; fora do formato = nulo.</summary>
    public static string? CodigoDaRede(string? valor)
    {
        var texto = valor?.Trim();
        if (string.IsNullOrEmpty(texto)) return null;
        var match = CodigoDaRedePattern().Match(texto);
        return match.Success ? match.Groups[1].Value.PadLeft(6, '0') : null;
    }

    /// <summary>A raiz do CNPJ da rede: os 8 primeiros caracteres do CNPJ sem máscara ("12.345.678" → "12345678"); com menos de 8 = nulo.</summary>
    public static string? RaizCnpjDaRede(string? valor)
    {
        var normalizado = CnpjValue.Normalize(valor);
        return normalizado.Length >= 8 && normalizado[..8].All(c => char.IsAsciiDigit(c) || c is >= 'A' and <= 'Z') ? normalizado[..8] : null;
    }

    // ── Endereço, CEP e e-mail (CLI-01) ──────────────────────────────────────────────────────────────────────────────

    /// <summary>Texto sem os espaços das pontas e com os espaços internos reduzidos a um ("RUA DAS FLORES " → "RUA DAS FLORES"); vazio = nulo.</summary>
    public static string? NormalizarTexto(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var builder = new StringBuilder(valor.Length);
        var espaco = false;
        foreach (var c in valor.Trim())
        {
            if (char.IsWhiteSpace(c))
            {
                if (!espaco) builder.Append(' ');
                espaco = true;
                continue;
            }
            builder.Append(c);
            espaco = false;
        }
        return builder.ToString();
    }

    /// <summary>
    /// Chave da unicidade de CNPJ e endereço (CLI-01): logradouro, número, complemento e CEP sem os espaços extras, sem acento e sem diferenciar
    /// maiúsculas (a collation <c>_CI_AI</c> do índice único); o complemento vazio conta como valor próprio; o CEP pelos dígitos.
    /// </summary>
    public static string ChaveEndereco(string? logradouro, string? numero, string? complemento, string? cep) =>
        string.Join('\u001F', ChaveTexto(NormalizarTexto(logradouro)), ChaveTexto(NormalizarTexto(numero)), ChaveTexto(NormalizarTexto(complemento)),
            new string((cep ?? string.Empty).Where(char.IsAsciiDigit).ToArray()));

    /// <summary>Texto sem acento, em maiúsculas e sem os espaços à direita (comparação da collation <c>_CI_AI</c>); nulo = vazio.</summary>
    public static string ChaveTexto(string? valor)
    {
        if (string.IsNullOrEmpty(valor)) return string.Empty;
        var decomposed = valor.TrimEnd(' ').Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) builder.Append(c);
        return builder.ToString().Normalize(NormalizationForm.FormC).ToUpperInvariant();
    }

    /// <summary>CEP no formato 00000-000 (aceita também os 8 dígitos sem o traço); fora do formato = nulo.</summary>
    public static string? CompletarCep(string? valor)
    {
        var texto = valor?.Trim();
        if (string.IsNullOrEmpty(texto)) return null;
        if (CepComTracoPattern().IsMatch(texto)) return texto;
        return CepSemTracoPattern().IsMatch(texto) ? $"{texto[..5]}-{texto[5..]}" : null;
    }

    /// <summary>E-mail válido: uma parte local, "@" e um domínio com ponto, sem espaços ("joao@" e "joao@techub" são inválidos).</summary>
    public static bool EmailValido(string? valor) => valor is not null && EmailPattern().IsMatch(valor);

    [GeneratedRegex(@"^(\d{1,6})/(\d{1,2})$", RegexOptions.CultureInvariant)]
    private static partial Regex CodigoTerceirosPattern();

    [GeneratedRegex(@"^(\d{1,6})(/\d{0,2})?$", RegexOptions.CultureInvariant)]
    private static partial Regex CodigoDaRedePattern();

    [GeneratedRegex(@"^\d{5}-\d{3}$", RegexOptions.CultureInvariant)]
    private static partial Regex CepComTracoPattern();

    [GeneratedRegex(@"^\d{8}$", RegexOptions.CultureInvariant)]
    private static partial Regex CepSemTracoPattern();

    [GeneratedRegex(@"^[^@\s]+@[^@\s.]+(\.[^@\s.]+)+$", RegexOptions.CultureInvariant)]
    private static partial Regex EmailPattern();
}

/// <summary>Vínculo cliente × projeto da BU.</summary>
public partial class ClienteProjeto
{
    public static ClienteProjeto Create(int businessUnitId, int clienteId, int projetoId) => new()
    {
        BusinessUnitId = businessUnitId,
        ClienteId = clienteId,
        ProjetoId = projetoId,
        Ativo = true,
    };

    /// <summary>Remove o vínculo (ativo = false e exclusão lógica).</summary>
    public void Encerrar(DateTime now)
    {
        Ativo = false;
        DeletedAt = now;
    }

    /// <summary>Reativa um vínculo excluído logicamente (syncProjetoClientes do Node: ativo = true e <c>deleted_at</c> nulo).</summary>
    public void Reativar()
    {
        Ativo = true;
        DeletedAt = null;
    }
}

/// <summary>Vínculo cliente × contrato da BU.</summary>
public partial class ClienteContrato
{
    public static ClienteContrato Create(int businessUnitId, int clienteId, int contratoId) => new()
    {
        BusinessUnitId = businessUnitId,
        ClienteId = clienteId,
        ContratoId = contratoId,
        Ativo = true,
    };

    /// <summary>Remove o vínculo (ativo = false e exclusão lógica).</summary>
    public void Encerrar(DateTime now)
    {
        Ativo = false;
        DeletedAt = now;
    }
}
