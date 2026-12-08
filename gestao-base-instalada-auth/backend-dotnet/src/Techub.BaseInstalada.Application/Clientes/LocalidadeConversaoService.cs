using System.Globalization;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.VinculosClientes;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Clientes;

/// <summary>
/// Persistência da conversão da CLI-07 (todas as empresas, inclusive os excluídos logicamente). A execução grava registros de todas as empresas: o
/// escopo da requisição passa a processo de sistema.
/// </summary>
public interface ILocalidadeConversaoRepository
{
    /// <summary>Localidades, clientes (com a data efetiva da inativação), ciclos, ligações antigas e Vínculos de Cliente, com os códigos de exibição.</summary>
    Task<ConversaoLocalidadesDados> LoadAsync(CancellationToken cancellationToken = default);

    Task<string?> FindMarcaAsync(CancellationToken cancellationToken = default);

    /// <summary>Clientes atuais (rastreados) para alterar; passa o escopo da requisição a processo de sistema.</summary>
    Task<IReadOnlyList<Cliente>> ListClientesAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    /// <summary>Ciclos (rastreados, inclusive excluídos) para repontar.</summary>
    Task<IReadOnlyList<BaseInstaladaCiclo>> ListCiclosAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    /// <summary>Vínculos de Cliente já cadastrados (rastreados) que recebem as origens das ligações antigas juntadas.</summary>
    Task<IReadOnlyList<VinculoCliente>> ListVinculosAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    void Add(Cliente cliente);

    void Add(VinculoCliente vinculo);

    void Add(VinculoClienteOrigem origem);

    void AddAuditLog(AuditLog log);

    void AddMarca(string value);

    /// <summary>O módulo <c>localidades</c> sai do catálogo de permissões (exclusão lógica do módulo e das concessões dos perfis).</summary>
    Task RemoverModuloLocalidadesAsync(DateTime agora, CancellationToken cancellationToken = default);
}

/// <summary>
/// Conversão das Localidades e dos vínculos atuais (bloco B08 — CLI-07). Roda como migração (<c>B08_ConversaoLocalidades</c>) quando o relatório de
/// verificação está sem impedimento; com impedimento, a migração não converte e o administrador global, depois de corrigir a origem na tela, aciona a
/// conversão por aqui — que confere o relatório de novo e, com impedimento, não roda (409, os impedimentos nos detalhes). As pendências do relatório
/// não impedem. Numa só transação: cria os Clientes (lojas), inativa os clientes pai sem ciclo próprio, completa e confere os códigos, reponta os
/// ciclos, cria (ou junta) os Vínculos de Cliente com as origens, tira o módulo <c>localidades</c> do catálogo e grava a marca
/// <c>CLIENTES_CONVERSAO_CLI07</c> — a partir dela, a tela e a rota <c>/v1/localidades</c> deixam de existir. As tabelas antigas ficam preservadas.
/// </summary>
public sealed class LocalidadeConversaoService(
    ILocalidadeConversaoRepository repository,
    IUnitOfWork unitOfWork,
    DirectAuditLog direct,
    ICurrentUser currentUser,
    IClock clock)
{
    /// <summary>Chave de <c>system_configs</c> gravada quando a conversão roda (valor: data e hora). A mesma da migration.</summary>
    public const string MarcaConfigKey = "CLIENTES_CONVERSAO_CLI07";

    public const string AcaoClienteCriado = "conversao_localidade_cliente";
    public const string AcaoClienteAlterado = "conversao_cliente_loja";
    public const string AcaoCicloRepontado = "conversao_ciclo_loja";
    public const string AcaoVinculoCriado = "conversao_vinculo_cliente";
    public const string AcaoVinculoJuntado = "conversao_vinculo_cliente_juntado";

    public const string JustificativaLoja = "Conversão CLI-07: Localidade convertida em Cliente (loja).";
    public const string JustificativaPai = "Conversão CLI-07: cliente pai com Localidades.";
    public const string JustificativaCiclo = "Conversão CLI-07: o ciclo passa ao Cliente (loja) criado da Localidade.";
    public const string JustificativaVinculo = "Conversão CLI-07: vínculo antigo convertido em Vínculo de Cliente.";

    public async Task<LocalidadeConversaoRelatorioDto> RelatorioAsync(CancellationToken cancellationToken = default)
    {
        var marca = await repository.FindMarcaAsync(cancellationToken);
        if (marca is not null) return new LocalidadeConversaoRelatorioDto(true, marca, new LocalidadeConversaoResumoDto(0, 0, 0, 0, 0, 0), [], []);
        var relatorio = LocalidadeConversaoRelatorio.Gerar(await repository.LoadAsync(cancellationToken));
        return new LocalidadeConversaoRelatorioDto(false, null, relatorio.Resumo, relatorio.Impedimentos, relatorio.Pendencias);
    }

    /// <summary>A conversão já rodou (a tela e as rotas de Localidades deixam de existir)?</summary>
    public async Task<bool> ExecutadaAsync(CancellationToken cancellationToken = default) =>
        await repository.FindMarcaAsync(cancellationToken) is not null;

    public async Task<Result<LocalidadeConversaoResultadoDto>> ConverterAsync(CancellationToken cancellationToken = default)
    {
        if (await repository.FindMarcaAsync(cancellationToken) is not null)
            return new Error(ErrorType.Conflict, LocalidadeConversaoMessages.JaExecutada, "CONVERSION_ALREADY_EXECUTED");

        var dados = await repository.LoadAsync(cancellationToken);
        var relatorio = LocalidadeConversaoRelatorio.Gerar(dados);
        if (relatorio.Impedimentos.Count > 0)
            return new Error(ErrorType.Conflict, LocalidadeConversaoMessages.Bloqueada, "CONVERSION_BLOCKED_BY_REPORT",
                relatorio.Impedimentos.Select(i => ErrorDetail.Of(("code", i.Motivo), ("origem", i.Origem), ("id", i.Id), ("empresa", i.EmpresaCodigo),
                    ("descricao", i.Descricao), ("motivo", i.DescricaoMotivo))).ToList());

        var agora = clock.Now;
        var executadaEm = agora.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
        var resumo = relatorio.Resumo;
        var result = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var clientesAtuais = dados.Clientes.ToDictionary(c => c.Id);

            // 1. Lojas das Localidades.
            var lojaDaLocalidade = new Dictionary<int, Cliente>();
            foreach (var l in relatorio.LojasACriar)
            {
                clientesAtuais.TryGetValue(l.ClienteId, out var pai);
                var codigo = Cliente.CompletarCodigoTerceiros(Cliente.EmptyToNull(l.CodigoTerceiros));
                var loja = new Cliente
                {
                    BusinessUnitId = l.BusinessUnitId,
                    RazaoSocial = pai?.RazaoSocial ?? l.Nome,
                    NomeFantasia = l.Nome,
                    Cnpj = LocalidadeConversaoRelatorio.CnpjDaLoja(l, pai),
                    Endereco = Cliente.NormalizarTexto(l.Endereco) ?? string.Empty,
                    Numero = Cliente.NormalizarTexto(l.Numero),
                    Complemento = Cliente.NormalizarTexto(l.Complemento),
                    Bairro = Cliente.NormalizarTexto(l.Bairro),
                    Cidade = Cliente.NormalizarTexto(l.Cidade),
                    Uf = Cliente.EmptyToNull(l.Estado),
                    Cep = LocalidadeConversaoRelatorio.CepDaLoja(l.Cep),
                    CodigoTerceiros = codigo,
                    CodigoTerceirosConferido = codigo is not null,
                    Tipo = ClienteTipo.Normalizar(l.TipoLocalidade),
                    ResponsavelNome = Cliente.EmptyToNull(l.ResponsavelNome),
                    ResponsavelEmail = Cliente.EmptyToNull(l.ResponsavelEmail),
                    ResponsavelTelefone = Cliente.EmptyToNull(l.ResponsavelTelefone),
                    Status = LocalidadeConversaoRelatorio.FicaInativa(l) ? ClienteStatus.Inativo : ClienteStatus.Ativo,
                    Origem = ClienteOrigem.Interno,
                    CodigoLojaPlanilha = Cliente.EmptyToNull(l.CodigoLocalidade),
                    LocalidadeOrigemId = l.Id,
                };
                repository.Add(loja);
                lojaDaLocalidade[l.Id] = loja;
            }
            await unitOfWork.SaveChangesAsync(ct);
            foreach (var l in relatorio.LojasACriar)
            {
                var loja = lojaDaLocalidade[l.Id];
                repository.AddAuditLog(Audit(AcaoClienteCriado, "clientes", loja.BusinessUnitId, loja.Id, null, new AuditValues
                {
                    ["localidade_origem_id"] = l.Id,
                    ["localidade_nome"] = l.Nome,
                    ["codigo_loja_planilha"] = loja.CodigoLojaPlanilha,
                    ["cliente_pai_id"] = l.ClienteId,
                    ["localidade_excluida"] = l.DeletedAt is not null,
                    ["razao_social"] = loja.RazaoSocial,
                    ["nome_fantasia"] = loja.NomeFantasia,
                    ["cnpj"] = loja.Cnpj,
                    ["codigo_terceiros"] = loja.CodigoTerceiros,
                    ["status"] = loja.Status,
                    ["justificativa"] = JustificativaLoja,
                }));
            }

            // 2. Clientes pai (regra 3) e códigos completados.
            var alterados = relatorio.ClientesAlterados.ToDictionary(c => c.ClienteId);
            foreach (var cliente in await repository.ListClientesAsync(alterados.Keys.ToList(), ct))
            {
                var plano = alterados[cliente.Id];
                var antes = new AuditValues();
                var depois = new AuditValues();
                if (plano.Inativar && cliente.Status == ClienteStatus.Ativo)
                {
                    antes["status"] = cliente.Status;
                    antes["observacao"] = cliente.Observacao;
                    cliente.Status = ClienteStatus.Inativo;
                    cliente.Observacao = Cliente.ObservacaoConvertidoEmLojas;
                    depois["status"] = cliente.Status;
                    depois["observacao"] = cliente.Observacao;
                }
                if (plano.CodigoCompletado is { } codigo)
                {
                    if (!string.Equals(codigo, cliente.CodigoTerceiros, StringComparison.Ordinal))
                    {
                        antes["codigo_terceiros"] = cliente.CodigoTerceiros;
                        depois["codigo_terceiros"] = codigo;
                    }
                    cliente.CodigoTerceiros = codigo;
                    cliente.CodigoTerceirosConferido = true;
                }
                if (depois.Count == 0) continue;
                depois["justificativa"] = JustificativaPai;
                repository.AddAuditLog(Audit(AcaoClienteAlterado, "clientes", cliente.BusinessUnitId, cliente.Id, antes, depois));
            }

            // 3. Ciclos com Localidade: passam ao Cliente criado dela (o localidade_id fica preservado).
            foreach (var ciclo in await repository.ListCiclosAsync(relatorio.CiclosARepontar, ct))
            {
                if (ciclo.LocalidadeId is not { } lid || !lojaDaLocalidade.TryGetValue(lid, out var loja)) continue;
                var anterior = ciclo.ClienteId;
                ciclo.ClienteId = loja.Id;
                repository.AddAuditLog(Audit(AcaoCicloRepontado, "base_instalada_ciclos", ciclo.BusinessUnitId, ciclo.Id,
                    new AuditValues { ["cliente_id"] = anterior, ["localidade_id"] = lid },
                    new AuditValues { ["cliente_id"] = loja.Id, ["localidade_id"] = lid, ["justificativa"] = JustificativaCiclo }));
            }

            // 4. Vínculos de Cliente (novos ou juntados a um já cadastrado), com as origens.
            int ClienteDaLoja(LocalidadeConversaoRelatorio.LojaRef loja) =>
                loja.LocalidadeId is { } lid ? lojaDaLocalidade[lid].Id : loja.ClienteId!.Value;
            var novos = new List<(VinculoCliente Vinculo, LocalidadeConversaoRelatorio.VinculoPlano Plano)>();
            foreach (var plano in relatorio.Vinculos.Where(v => v.JuntarComVinculoId is null))
            {
                var vinculo = VinculoCliente.Create(plano.BusinessUnitId, ClienteDaLoja(plano.Loja), plano.ProjetoId, plano.ContratoId, plano.VigenciaInicial,
                    plano.VigenciaFinal, JustificativaVinculo);
                if (plano.VigenciaFinal is not null) vinculo.Status = VinculoClienteStatus.Encerrado;
                repository.Add(vinculo);
                novos.Add((vinculo, plano));
            }
            await unitOfWork.SaveChangesAsync(ct);
            foreach (var (vinculo, plano) in novos)
            {
                AddOrigens(vinculo.Id, plano);
                var valores = VinculoClienteTrilha.Valores(vinculo);
                valores["origens"] = Origens(plano);
                repository.AddAuditLog(Audit(AcaoVinculoCriado, VinculoClienteTrilha.Entity, vinculo.BusinessUnitId, vinculo.Id, null, valores));
            }
            var juntados = relatorio.Vinculos.Where(v => v.JuntarComVinculoId is not null).ToList();
            var existentes = (await repository.ListVinculosAsync(juntados.Select(v => v.JuntarComVinculoId!.Value).ToList(), ct)).ToDictionary(v => v.Id);
            foreach (var plano in juntados)
            {
                var vinculo = existentes[plano.JuntarComVinculoId!.Value];
                AddOrigens(vinculo.Id, plano);
                repository.AddAuditLog(Audit(AcaoVinculoJuntado, VinculoClienteTrilha.Entity, vinculo.BusinessUnitId, vinculo.Id, null,
                    new AuditValues { ["origens"] = Origens(plano), ["justificativa"] = JustificativaVinculo }));
            }

            // 5. Retirada da Localidade: o módulo sai do catálogo; a marca desliga a tela e as rotas.
            await repository.RemoverModuloLocalidadesAsync(agora, ct);
            repository.AddMarca(executadaEm);
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);
        if (result.IsFailure) return result.Error;
        return new LocalidadeConversaoResultadoDto(resumo.ClientesACriar, resumo.ClientesPaiAInativar, resumo.CodigosACompletar, resumo.CiclosARepontar,
            resumo.VinculosACriar, resumo.VinculosJuntados, executadaEm);

        void AddOrigens(int vinculoId, LocalidadeConversaoRelatorio.VinculoPlano plano)
        {
            foreach (var (tabela, id) in plano.Origens)
                repository.Add(new VinculoClienteOrigem { BusinessUnitId = plano.BusinessUnitId, VinculoClienteId = vinculoId, TabelaOrigem = tabela, RegistroOrigemId = id });
        }
    }

    /// <summary>As origens do vínculo na trilha ("cliente_projetos:12; cliente_contratos:7").</summary>
    public static string Origens(LocalidadeConversaoRelatorio.VinculoPlano plano) =>
        string.Join("; ", plano.Origens.Select(o => $"{o.Tabela}:{o.Id}"));

    private AuditLog Audit(string action, string entity, int businessUnitId, int recordId, AuditValues? oldValues, AuditValues newValues) =>
        direct.FromEntry(new AuditEntry(action, entity, AuditResult.Success)
        {
            ActorUserId = currentUser.Id,
            BusinessUnitId = businessUnitId,
            RecordId = recordId,
            OldValues = oldValues,
            NewValues = newValues,
        });
}

/// <summary>Mensagens da conversão da CLI-07.</summary>
public static class LocalidadeConversaoMessages
{
    public const string Relatorio = "Relatório da conversão das Localidades.";
    public const string RelatorioErro = "Erro ao gerar o relatório da conversão das Localidades.";
    public const string Executada = "Conversão das Localidades executada.";
    public const string Erro = "Erro ao executar a conversão das Localidades.";
    public const string JaExecutada = "A conversão das Localidades já foi executada.";
    public const string Bloqueada =
        "A conversão das Localidades não roda: há impedimentos no relatório de verificação. Corrija a origem e execute de novo.";
    public const string LocalidadesRetiradas = "Rota não encontrada.";
}
