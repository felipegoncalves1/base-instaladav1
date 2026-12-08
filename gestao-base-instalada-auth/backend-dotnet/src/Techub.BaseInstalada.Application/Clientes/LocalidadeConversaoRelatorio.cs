using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.Core.Domain.ValueObjects;

namespace Techub.BaseInstalada.Application.Clientes;

// ── Dados lidos para o relatório e a conversão da CLI-07 (todas as empresas, inclusive os excluídos logicamente) ────────────

/// <summary>Localidade (tabela preservada) com o que a conversão copia para o Cliente (loja).</summary>
public sealed record ConversaoLocalidadeRow(
    int Id, int BusinessUnitId, int ClienteId, string? CodigoLocalidade, string Nome, string TipoLocalidade, string? CnpjUnidade, string? Endereco,
    string? Numero, string? Complemento, string? Bairro, string? Cidade, string? Estado, string? Cep, string? ResponsavelNome, string? ResponsavelEmail,
    string? ResponsavelTelefone, string? CodigoTerceiros, string Status, DateTime? DeletedAt, DateTime UpdatedAt);

/// <summary>Cliente atual: os campos das unicidades e da regra do cliente pai, e a data efetiva da inativação (da trilha) quando Inativo.</summary>
public sealed record ConversaoClienteRow(
    int Id, int BusinessUnitId, string RazaoSocial, string? NomeFantasia, string Cnpj, string Endereco, string? Numero, string? Complemento,
    string? Bairro, string? Cidade, string? Uf, string? Cep, string? CodigoTerceiros, bool CodigoTerceirosConferido, string Status,
    DateTime? DataInativacao);

/// <summary>Ciclo (inclusive cancelado ou excluído logicamente): a loja de hoje (cliente + Localidade), Projeto, Contrato, status e as datas da vigência.</summary>
public sealed record ConversaoCicloRow(
    int Id, int BusinessUnitId, int? ClienteId, int? LocalidadeId, int? ProjetoId, int? ContratoId, string Status, bool Excluido,
    DateTime? DataNfSaida, DateTime? DataAtivacao);

/// <summary>Ligação antiga (<c>cliente_projetos</c> ou <c>cliente_contratos</c>), inclusive desativada; no Contrato, o Projeto e o tipo dele.</summary>
public sealed record ConversaoLigacaoRow(
    string Tabela, int Id, int BusinessUnitId, int ClienteId, int ProjetoId, int? ContratoId, string? ContratoTipo, bool Ativa, DateTime? DeletedAt,
    DateTime UpdatedAt);

/// <summary>Vínculo de Cliente já cadastrado (CLI-04), para a conferência de sobreposição com os convertidos.</summary>
public sealed record ConversaoVinculoRow(int Id, int ClienteId, int ProjetoId, int? ContratoId, DateTime VigenciaInicial, DateTime? VigenciaFinal,
    bool EncerradoAntesDoInicio);

/// <summary>Tudo o que a conversão lê, com os códigos das empresas, Projetos e Contratos (para o relatório).</summary>
public sealed record ConversaoLocalidadesDados(
    IReadOnlyList<ConversaoLocalidadeRow> Localidades,
    IReadOnlyList<ConversaoClienteRow> Clientes,
    IReadOnlyList<ConversaoCicloRow> Ciclos,
    IReadOnlyList<ConversaoLigacaoRow> Ligacoes,
    IReadOnlyList<ConversaoVinculoRow> Vinculos,
    IReadOnlyDictionary<int, string> Empresas,
    IReadOnlyDictionary<int, string> Projetos,
    IReadOnlyDictionary<int, string> Contratos);

// ── Relatório ────────────────────────────────────────────────────────────────────────────────────────────────────────

/// <summary>Item do relatório: o registro de origem, a loja (quando o item é de um vínculo) e o motivo.</summary>
public sealed record LocalidadeConversaoItemDto(
    string Origem, int Id, int BusinessUnitId, string? EmpresaCodigo, string? Descricao, string? CodigoLocalidade, string? CodigoTerceiros,
    string? Loja, string? Projeto, string? Contrato, string Motivo, string DescricaoMotivo);

/// <summary>O que a conversão faria agora (ou fez).</summary>
public sealed record LocalidadeConversaoResumoDto(int ClientesACriar, int ClientesPaiAInativar, int CodigosACompletar, int CiclosARepontar,
    int VinculosACriar, int VinculosJuntados);

/// <summary>Relatório de verificação (CLI-07): situação, resumo, impedimentos (a conversão não roda) e pendências (não impedem).</summary>
public sealed record LocalidadeConversaoRelatorioDto(bool ConversaoExecutada, string? ConversaoExecutadaEm, LocalidadeConversaoResumoDto Resumo,
    IReadOnlyList<LocalidadeConversaoItemDto> Impedimentos, IReadOnlyList<LocalidadeConversaoItemDto> Pendencias);

/// <summary>Resumo da conversão executada: clientes criados, ciclos repontados e vínculos criados.</summary>
public sealed record LocalidadeConversaoResultadoDto(int ClientesCriados, int ClientesPaiInativados, int CodigosCompletados, int CiclosRepontados,
    int VinculosCriados, int VinculosJuntados, string ExecutadaEm);

/// <summary>Origens e motivos do relatório da CLI-07.</summary>
public static class LocalidadeConversaoMotivo
{
    public const string OrigemLocalidade = "localidade";
    public const string OrigemCliente = "cliente";

    // Impedimentos
    public const string CodigoForaDoFormato = "CODIGO_FORA_DO_FORMATO";
    public const string CodigoRepetido = "CODIGO_REPETIDO";
    public const string CnpjEnderecoRepetido = "CNPJ_ENDERECO_REPETIDO";
    public const string NumeroTamanho = "NUMERO_TAMANHO";
    public const string NomeTamanho = "NOME_TAMANHO";
    public const string InativaComCiclo = "LOCALIDADE_INATIVA_COM_CICLO";
    public const string VinculoComAditivo = "VINCULO_COM_ADITIVO";
    public const string VinculosSobrepostos = "VINCULOS_SOBREPOSTOS";
    public const string VigenciaInvertida = "VIGENCIA_INVERTIDA";

    // Pendências
    public const string CodigoPendente = "CODIGO_PENDENTE";
    public const string CodigoForaDoFormatoCliente = "CODIGO_FORA_DO_FORMATO_CLIENTE";
    public const string SemDataConfiavel = "SEM_DATA_CONFIAVEL";
    public const string CnpjInvalido = "CNPJ_INVALIDO";
    public const string EnderecoIncompleto = "ENDERECO_INCOMPLETO";

    public static string Descricao(string motivo, string? complemento = null) => motivo switch
    {
        CodigoForaDoFormato => "Código de Terceiros fora do formato CCCCCC/LL",
        CodigoRepetido => $"Código de Terceiros {complemento} repetido na empresa depois de completado com zeros",
        CnpjEnderecoRepetido => "Mesmo CNPJ e endereço de outro cliente da empresa",
        NumeroTamanho => $"Número da Localidade com mais de {Cliente.NumeroMaxLength} caracteres",
        NomeTamanho => $"Nome da Localidade com mais de {Cliente.NomeFantasiaMaxLength} caracteres (tamanho do Nome Fantasia)",
        InativaComCiclo => "Localidade Inativa (ou excluída) com ciclo não encerrado: regularize o ciclo antes da conversão",
        VinculoComAditivo => "Vínculo antigo com Aditivo: passa ao Contrato de origem só depois da ABI-13",
        VinculosSobrepostos => "Vínculos sobrepostos da mesma loja, Projeto e Contrato com coberturas diferentes",
        VigenciaInvertida => $"Vigência invertida: Vigência Final {complemento} anterior à Vigência Inicial",
        CodigoPendente => complemento is null
            ? "Código de Terceiros pendente: a loja fica com o aviso \"Código de Terceiros obrigatório\""
            : $"Código de Terceiros pendente (Código da loja na planilha: {complemento}): a loja fica com o aviso \"Código de Terceiros obrigatório\"",
        CodigoForaDoFormatoCliente => "Código de Terceiros do cliente atual fora do formato CCCCCC/LL: não é completado nem conferido",
        SemDataConfiavel => "Loja sem data confiável para a Vigência Inicial (sem Data de Envio nem Data de Implantação nos ciclos do Projeto): "
                            + "o vínculo não é criado e é cadastrado pela tela",
        CnpjInvalido => "CNPJ inválido",
        EnderecoIncompleto => "Endereço incompleto: o cliente fica com o aviso \"Endereço a completar\"",
        _ => motivo,
    };
}

/// <summary>
/// Regras da conversão das Localidades e dos vínculos atuais (bloco B08 — CLI-07), as mesmas do SQL da migration <c>B08_ConversaoLocalidades</c>.
/// Tudo é conferido dentro de cada empresa, com todos os registros (inclusive os excluídos logicamente):
/// <list type="number">
/// <item><b>Localidade → Cliente (loja):</b> Razão Social do cliente pai; Nome Fantasia = nome; CNPJ da unidade (ou, vazio, o do pai) sem máscara;
/// endereço, número, complemento, bairro, cidade, UF e CEP da Localidade (sem os espaços extras; o CEP só com dígitos recebe a máscara); Código de
/// Terceiros completado com zeros (sem ele, pendente — nunca gerado) e conferido; "Código da loja na planilha" = <c>codigo_localidade</c>; Tipo e
/// Responsável; situação da Localidade (a excluída vira Inativa); origem Interno; a Localidade de origem.</item>
/// <item><b>Cliente pai:</b> com Localidades e sem ciclo próprio (sem Localidade), fica Inativo com a observação "Convertido em lojas"; com ciclo
/// próprio, ou sem Localidade, continua. O código atual no formato é completado com zeros e conferido.</item>
/// <item><b>Ciclos:</b> o ciclo com Localidade passa ao Cliente criado dela (o <c>localidade_id</c> fica preservado); o sem Localidade continua.</item>
/// <item><b>Vínculos:</b> cada ligação antiga passa às lojas do cliente (as criadas das Localidades dele e ele mesmo) com ciclo no Projeto (ligação
/// com Projeto) ou no Contrato (ligação com Contrato); Vigência Inicial = a menor Data de Envio (<c>data_nf_saida</c>) ou Data de Implantação
/// (<c>data_ativacao</c>) dos ciclos da loja no Projeto (nunca a Data de Início do Projeto nem a <c>data_inicio</c> da carga da planilha) — sem data,
/// o vínculo não é criado (pendência); ligação desativada → Encerrado com a Vigência Final na data da desativação; ligação ativa de cliente inativado
/// (o pai Inativo, ou a loja de Localidade Inativa/excluída) → Encerrado com a Vigência Final na data efetiva da inativação; sobrepostos exatamente
/// iguais (mesma loja, Projeto, Contrato e cobertura — inclusive um Vínculo de Cliente já cadastrado) são juntados com todas as origens.</item>
/// </list>
/// Os "ciclos" das regras 4 e 5 são todos os ciclos da loja (inclusive cancelados e excluídos logicamente); o "ciclo não encerrado" do impedimento da
/// Localidade Inativa é o da CLI-05 (não excluído, status diferente de Encerrado e Cancelado).
/// </summary>
public static class LocalidadeConversaoRelatorio
{
    /// <summary>A loja de uma conversão: a criada de uma Localidade (<see cref="LocalidadeId"/>) ou um cliente atual (<see cref="ClienteId"/>).</summary>
    public sealed record LojaRef(int? LocalidadeId, int? ClienteId)
    {
        public static LojaRef DaLocalidade(int id) => new(id, null);
        public static LojaRef DoCliente(int id) => new(null, id);
    }

    /// <summary>Um Vínculo de Cliente a criar (ou a juntar a um já cadastrado: <see cref="JuntarComVinculoId"/>), com as ligações de origem.</summary>
    public sealed record VinculoPlano(int BusinessUnitId, LojaRef Loja, int ProjetoId, int? ContratoId, DateTime VigenciaInicial, DateTime? VigenciaFinal,
        IReadOnlyList<(string Tabela, int Id)> Origens, int? JuntarComVinculoId);

    /// <summary>O cliente atual alterado pela conversão: inativado (regra 3) e/ou com o código completado e conferido.</summary>
    public sealed record ClienteAlterado(int ClienteId, bool Inativar, string? CodigoCompletado);

    public sealed record Resultado(
        IReadOnlyList<LocalidadeConversaoItemDto> Impedimentos,
        IReadOnlyList<LocalidadeConversaoItemDto> Pendencias,
        IReadOnlyList<ConversaoLocalidadeRow> LojasACriar,
        IReadOnlyList<ClienteAlterado> ClientesAlterados,
        IReadOnlyList<int> CiclosARepontar,
        IReadOnlyList<VinculoPlano> Vinculos)
    {
        public LocalidadeConversaoResumoDto Resumo => new(LojasACriar.Count, ClientesAlterados.Count(c => c.Inativar),
            ClientesAlterados.Count(c => c.CodigoCompletado is not null), CiclosARepontar.Count, Vinculos.Count(v => v.JuntarComVinculoId is null),
            Vinculos.Count(v => v.JuntarComVinculoId is not null));
    }

    /// <summary>A Localidade convertida fica Inativa (Inativa ou excluída logicamente).</summary>
    public static bool FicaInativa(ConversaoLocalidadeRow l) => l.DeletedAt is not null || l.Status != ClienteStatus.Ativo;

    /// <summary>A data efetiva da inativação da Localidade: a exclusão lógica; na Inativa, a última alteração (a Localidade não guarda a data).</summary>
    public static DateTime DataInativacao(ConversaoLocalidadeRow l) => (l.DeletedAt ?? l.UpdatedAt).Date;

    /// <summary>CNPJ da loja: o da unidade da Localidade ou, se vazio, o do cliente pai, sem máscara.</summary>
    public static string CnpjDaLoja(ConversaoLocalidadeRow l, ConversaoClienteRow? pai) =>
        Cnpj.Normalize(Cliente.EmptyToNull(l.CnpjUnidade) ?? pai?.Cnpj);

    /// <summary>CEP da loja: o gravado só com 8 dígitos recebe a máscara 00000-000; os demais ficam como estão.</summary>
    public static string? CepDaLoja(string? cep)
    {
        var texto = Cliente.EmptyToNull(cep);
        return texto is not null && texto.Length == 8 && texto.All(char.IsAsciiDigit) ? $"{texto[..5]}-{texto[5..]}" : texto;
    }

    public static Resultado Gerar(ConversaoLocalidadesDados dados)
    {
        var impedimentos = new List<LocalidadeConversaoItemDto>();
        var pendencias = new List<LocalidadeConversaoItemDto>();
        var clientes = dados.Clientes.ToDictionary(c => c.Id);
        var localidades = dados.Localidades.OrderBy(l => l.BusinessUnitId).ThenBy(l => l.Id).ToList();
        var localidadesPorId = localidades.ToDictionary(l => l.Id);
        string? Empresa(int bu) => dados.Empresas.TryGetValue(bu, out var codigo) ? codigo : null;
        string? Projeto(int? id) => id is { } p && dados.Projetos.TryGetValue(p, out var codigo) ? codigo : null;
        string? Contrato(int? id) => id is { } c && dados.Contratos.TryGetValue(c, out var numero) ? numero : null;

        LocalidadeConversaoItemDto ItemLocalidade(ConversaoLocalidadeRow l, string motivo, string? complemento = null) =>
            new(LocalidadeConversaoMotivo.OrigemLocalidade, l.Id, l.BusinessUnitId, Empresa(l.BusinessUnitId), l.Nome, l.CodigoLocalidade, l.CodigoTerceiros,
                null, null, null, motivo, LocalidadeConversaoMotivo.Descricao(motivo, complemento));
        LocalidadeConversaoItemDto ItemCliente(ConversaoClienteRow c, string motivo, string? complemento = null) =>
            new(LocalidadeConversaoMotivo.OrigemCliente, c.Id, c.BusinessUnitId, Empresa(c.BusinessUnitId), NomeDoCliente(c.RazaoSocial, c.NomeFantasia),
                null, c.CodigoTerceiros, null, null, null, motivo, LocalidadeConversaoMotivo.Descricao(motivo, complemento));
        string NomeDaLoja(LojaRef loja) => loja.LocalidadeId is { } lid
            ? $"{localidadesPorId[lid].Nome} (Localidade {lid})"
            : clientes.TryGetValue(loja.ClienteId!.Value, out var c) ? NomeDoCliente(c.RazaoSocial, c.NomeFantasia) : $"Cliente {loja.ClienteId}";
        LocalidadeConversaoItemDto ItemLigacao(ConversaoLigacaoRow o, LojaRef? loja, string motivo, string? complemento = null) =>
            new(o.Tabela, o.Id, o.BusinessUnitId, Empresa(o.BusinessUnitId),
                clientes.TryGetValue(o.ClienteId, out var c) ? NomeDoCliente(c.RazaoSocial, c.NomeFantasia) : $"Cliente {o.ClienteId}", null, null,
                loja is null ? null : NomeDaLoja(loja), Projeto(o.ProjetoId), Contrato(o.ContratoId), motivo,
                LocalidadeConversaoMotivo.Descricao(motivo, complemento));

        // ── Lojas das Localidades ──
        var codigoCompletoDaLocalidade = new Dictionary<int, string>();
        var lojasPorLocalidade = new Dictionary<int, LojaCalculada>();
        var ciclosNaoEncerrados = dados.Ciclos.Where(y => !y.Excluido && y.Status is not ("ENCERRADO" or "CANCELADO") && y.LocalidadeId is not null)
            .Select(y => y.LocalidadeId!.Value).ToHashSet();
        foreach (var l in localidades)
        {
            clientes.TryGetValue(l.ClienteId, out var pai);
            var codigo = Cliente.EmptyToNull(l.CodigoTerceiros);
            if (codigo is not null)
            {
                if (Cliente.CompletarCodigoTerceiros(codigo) is { } completo) codigoCompletoDaLocalidade[l.Id] = completo;
                else impedimentos.Add(ItemLocalidade(l, LocalidadeConversaoMotivo.CodigoForaDoFormato));
            }
            else
            {
                pendencias.Add(ItemLocalidade(l, LocalidadeConversaoMotivo.CodigoPendente, Cliente.EmptyToNull(l.CodigoLocalidade)));
            }
            var numero = Cliente.NormalizarTexto(l.Numero);
            if (numero is { Length: > Cliente.NumeroMaxLength }) impedimentos.Add(ItemLocalidade(l, LocalidadeConversaoMotivo.NumeroTamanho));
            if (l.Nome.Length > Cliente.NomeFantasiaMaxLength) impedimentos.Add(ItemLocalidade(l, LocalidadeConversaoMotivo.NomeTamanho));
            if (FicaInativa(l) && ciclosNaoEncerrados.Contains(l.Id)) impedimentos.Add(ItemLocalidade(l, LocalidadeConversaoMotivo.InativaComCiclo));

            var cnpj = CnpjDaLoja(l, pai);
            if (!Cnpj.IsValid(cnpj)) pendencias.Add(ItemLocalidade(l, LocalidadeConversaoMotivo.CnpjInvalido));
            var loja = new LojaCalculada(cnpj, Cliente.NormalizarTexto(l.Endereco) ?? string.Empty, numero, Cliente.NormalizarTexto(l.Complemento),
                Cliente.NormalizarTexto(l.Bairro), Cliente.NormalizarTexto(l.Cidade), Cliente.EmptyToNull(l.Estado), CepDaLoja(l.Cep));
            if (!loja.EnderecoCompleto) pendencias.Add(ItemLocalidade(l, LocalidadeConversaoMotivo.EnderecoIncompleto));
            lojasPorLocalidade[l.Id] = loja;
        }

        // ── Clientes atuais: código, CNPJ e endereço ──
        var codigoCompletoDoCliente = new Dictionary<int, string>();
        foreach (var c in dados.Clientes.OrderBy(c => c.BusinessUnitId).ThenBy(c => c.Id))
        {
            var codigo = Cliente.EmptyToNull(c.CodigoTerceiros);
            if (codigo is null) pendencias.Add(ItemCliente(c, LocalidadeConversaoMotivo.CodigoPendente));
            else if (Cliente.CompletarCodigoTerceiros(codigo) is { } completo) codigoCompletoDoCliente[c.Id] = completo;
            else pendencias.Add(ItemCliente(c, LocalidadeConversaoMotivo.CodigoForaDoFormatoCliente));
            if (!Cnpj.IsValid(c.Cnpj)) pendencias.Add(ItemCliente(c, LocalidadeConversaoMotivo.CnpjInvalido));
            var completoEndereco = !string.IsNullOrWhiteSpace(c.Endereco) && !string.IsNullOrWhiteSpace(c.Numero) && !string.IsNullOrWhiteSpace(c.Bairro)
                                   && !string.IsNullOrWhiteSpace(c.Cidade) && !string.IsNullOrWhiteSpace(c.Uf) && !string.IsNullOrWhiteSpace(c.Cep);
            if (!completoEndereco) pendencias.Add(ItemCliente(c, LocalidadeConversaoMotivo.EnderecoIncompleto));
        }

        // Código repetido na empresa depois de completado (Localidades, inclusive excluídas, e clientes atuais com o código no formato).
        var codigos = codigoCompletoDaLocalidade.Select(kv => (Bu: localidadesPorId[kv.Key].BusinessUnitId, Codigo: kv.Value, Loc: (int?)kv.Key, Cli: (int?)null))
            .Concat(codigoCompletoDoCliente.Select(kv => (Bu: clientes[kv.Key].BusinessUnitId, Codigo: kv.Value, Loc: (int?)null, Cli: (int?)kv.Key)))
            .GroupBy(x => (x.Bu, x.Codigo)).Where(g => g.Count() > 1);
        foreach (var grupo in codigos)
            foreach (var x in grupo.OrderBy(x => x.Loc is null).ThenBy(x => x.Loc ?? x.Cli))
                impedimentos.Add(x.Loc is { } lid
                    ? ItemLocalidade(localidadesPorId[lid], LocalidadeConversaoMotivo.CodigoRepetido, grupo.Key.Codigo)
                    : ItemCliente(clientes[x.Cli!.Value], LocalidadeConversaoMotivo.CodigoRepetido, grupo.Key.Codigo));

        // CNPJ + endereço repetidos (a chave do índice: logradouro, número, complemento e CEP, só com o Número preenchido).
        var chaves = lojasPorLocalidade.Where(kv => kv.Value.Numero is not null)
            .Select(kv => (Bu: localidadesPorId[kv.Key].BusinessUnitId, Cnpj: kv.Value.Cnpj,
                Chave: Cliente.ChaveEndereco(kv.Value.Endereco, kv.Value.Numero, kv.Value.Complemento, kv.Value.Cep), Loc: (int?)kv.Key, Cli: (int?)null))
            .Concat(dados.Clientes.Where(c => c.Numero is not null)
                .Select(c => (Bu: c.BusinessUnitId, Cnpj: Cnpj.Normalize(c.Cnpj), Chave: Cliente.ChaveEndereco(c.Endereco, c.Numero, c.Complemento, c.Cep),
                    Loc: (int?)null, Cli: (int?)c.Id)))
            .GroupBy(x => (x.Bu, x.Cnpj, x.Chave)).Where(g => g.Count() > 1);
        foreach (var grupo in chaves)
            foreach (var x in grupo.OrderBy(x => x.Loc is null).ThenBy(x => x.Loc ?? x.Cli))
                impedimentos.Add(x.Loc is { } lid
                    ? ItemLocalidade(localidadesPorId[lid], LocalidadeConversaoMotivo.CnpjEnderecoRepetido)
                    : ItemCliente(clientes[x.Cli!.Value], LocalidadeConversaoMotivo.CnpjEnderecoRepetido));

        // ── Clientes pai (regra 3) e códigos completados ──
        var localidadesDoPai = localidades.ToLookup(l => l.ClienteId);
        var ciclosProprios = dados.Ciclos.Where(y => y.LocalidadeId is null && y.ClienteId is not null).Select(y => y.ClienteId!.Value).ToHashSet();
        var alterados = new List<ClienteAlterado>();
        foreach (var c in dados.Clientes.OrderBy(c => c.Id))
        {
            var inativar = c.Status == ClienteStatus.Ativo && localidadesDoPai[c.Id].Any() && !ciclosProprios.Contains(c.Id);
            string? codigo = codigoCompletoDoCliente.TryGetValue(c.Id, out var completo)
                             && (!string.Equals(completo, c.CodigoTerceiros, StringComparison.Ordinal) || !c.CodigoTerceirosConferido)
                ? completo
                : null;
            if (inativar || codigo is not null) alterados.Add(new ClienteAlterado(c.Id, inativar, codigo));
        }

        // ── Ciclos com Localidade ──
        var ciclosARepontar = dados.Ciclos.Where(y => y.LocalidadeId is { } lid && localidadesPorId.ContainsKey(lid)).Select(y => y.Id).Order().ToList();

        // ── Vínculos ──
        LojaRef LojaDoCiclo(ConversaoCicloRow y) =>
            y.LocalidadeId is { } lid && localidadesPorId.ContainsKey(lid) ? LojaRef.DaLocalidade(lid) : LojaRef.DoCliente(y.ClienteId ?? 0);
        var ciclosPorLoja = dados.Ciclos.Where(y => y.ClienteId is not null || y.LocalidadeId is not null).ToLookup(LojaDoCiclo);

        var candidatos = new List<(ConversaoLigacaoRow Origem, LojaRef Loja, DateTime Inicio, DateTime? Fim)>();
        foreach (var o in dados.Ligacoes.OrderBy(o => o.Tabela == VinculoClienteOrigem.ClienteContratos).ThenBy(o => o.Id))
        {
            if (o.Tabela == VinculoClienteOrigem.ClienteContratos && o.ContratoTipo == ContratoTipo.Aditivo)
            {
                impedimentos.Add(ItemLigacao(o, null, LocalidadeConversaoMotivo.VinculoComAditivo));
                continue;
            }
            clientes.TryGetValue(o.ClienteId, out var cliente);
            var lojas = localidadesDoPai[o.ClienteId].Select(l => LojaRef.DaLocalidade(l.Id)).Append(LojaRef.DoCliente(o.ClienteId));
            foreach (var loja in lojas)
            {
                var ciclosDaLoja = ciclosPorLoja[loja].ToList();
                var temCiclo = o.ContratoId is { } contrato
                    ? ciclosDaLoja.Any(y => y.ContratoId == contrato)
                    : ciclosDaLoja.Any(y => y.ProjetoId == o.ProjetoId);
                if (!temCiclo) continue;
                var datas = ciclosDaLoja.Where(y => y.ProjetoId == o.ProjetoId)
                    .SelectMany(y => new[] { y.DataNfSaida, y.DataAtivacao }).OfType<DateTime>().Select(d => d.Date).ToList();
                if (datas.Count == 0)
                {
                    pendencias.Add(ItemLigacao(o, loja, LocalidadeConversaoMotivo.SemDataConfiavel));
                    continue;
                }
                var inicio = datas.Min();
                DateTime? fim = null;
                if (!o.Ativa || o.DeletedAt is not null) fim = (o.DeletedAt ?? o.UpdatedAt).Date;
                else
                {
                    var inativacoes = new List<DateTime>();
                    if (cliente is { Status: ClienteStatus.Inativo }) inativacoes.Add((cliente.DataInativacao ?? DateTime.MinValue).Date);
                    if (loja.LocalidadeId is { } lid && FicaInativa(localidadesPorId[lid])) inativacoes.Add(DataInativacao(localidadesPorId[lid]));
                    if (inativacoes.Count > 0) fim = inativacoes.Min();
                }
                if (fim is { } f && f < inicio)
                {
                    impedimentos.Add(ItemLigacao(o, loja, LocalidadeConversaoMotivo.VigenciaInvertida, f.ToString("dd/MM/yyyy",
                        System.Globalization.CultureInfo.InvariantCulture)));
                    continue;
                }
                candidatos.Add((o, loja, inicio, fim));
            }
        }

        var vinculosExistentes = dados.Vinculos.ToLookup(v => v.ClienteId);
        var planos = new List<VinculoPlano>();
        foreach (var grupo in candidatos.GroupBy(c => (c.Loja, c.Origem.ProjetoId, c.Origem.ContratoId)))
        {
            var lista = grupo.ToList();
            var primeiro = lista[0];
            if (lista.Any(c => c.Inicio != primeiro.Inicio || c.Fim != primeiro.Fim))
            {
                foreach (var c in lista) impedimentos.Add(ItemLigacao(c.Origem, c.Loja, LocalidadeConversaoMotivo.VinculosSobrepostos));
                continue;
            }
            int? juntar = null;
            if (primeiro.Loja.ClienteId is { } clienteId)
            {
                var cruzam = vinculosExistentes[clienteId]
                    .Where(v => !v.EncerradoAntesDoInicio && v.ProjetoId == grupo.Key.ProjetoId && v.ContratoId == grupo.Key.ContratoId
                                && CoberturaDosCiclos.PeriodosSeCruzam(v.VigenciaInicial, v.VigenciaFinal, primeiro.Inicio, primeiro.Fim))
                    .ToList();
                if (cruzam.Count == 1 && cruzam[0].VigenciaInicial.Date == primeiro.Inicio && cruzam[0].VigenciaFinal?.Date == primeiro.Fim)
                    juntar = cruzam[0].Id;
                else if (cruzam.Count > 0)
                {
                    foreach (var c in lista) impedimentos.Add(ItemLigacao(c.Origem, c.Loja, LocalidadeConversaoMotivo.VinculosSobrepostos));
                    continue;
                }
            }
            planos.Add(new VinculoPlano(primeiro.Origem.BusinessUnitId, primeiro.Loja, grupo.Key.ProjetoId, grupo.Key.ContratoId, primeiro.Inicio,
                primeiro.Fim, lista.Select(c => (c.Origem.Tabela, c.Origem.Id)).Distinct().ToList(), juntar));
        }

        return new Resultado(impedimentos, pendencias, localidades, alterados, ciclosARepontar, planos);
    }

    /// <summary>Os campos da loja calculados da Localidade (para as unicidades e os avisos).</summary>
    private sealed record LojaCalculada(string Cnpj, string Endereco, string? Numero, string? Complemento, string? Bairro, string? Cidade, string? Uf,
        string? Cep)
    {
        public bool EnderecoCompleto => Endereco.Length > 0 && Numero is not null && Bairro is not null && Cidade is not null && Uf is not null && Cep is not null;
    }

    private static string NomeDoCliente(string razaoSocial, string? nomeFantasia) =>
        string.IsNullOrWhiteSpace(nomeFantasia) ? razaoSocial : $"{razaoSocial} ({nomeFantasia})";
}
