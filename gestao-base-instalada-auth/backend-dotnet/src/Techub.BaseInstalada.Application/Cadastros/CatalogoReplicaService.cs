using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Cadastros;

/// <summary>
/// Réplica do catálogo entre empresas (Épico 3, CAT.2):
/// <list type="bullet">
/// <item><b>CAT-03</b> — Fabricante, Tecnologia de Equipamento e Tipo de Ativo: a lista das empresas de destino (administrador global: toda empresa
/// Ativa; demais: as Ativas em que têm vínculo vigente — sem a ação incluir do cadastro aparecem desabilitadas —; nunca a empresa ativa), a empresa
/// que já tem o nome normalizado (ativo ou inativo) desabilitada com o motivo, a cópia como registro novo e Ativo em cada destino, numa operação
/// própria (a falha numa não desfaz as outras nem a origem), o resultado por empresa e a trilha (<c>criacao_replica_*</c> no destino,
/// <c>replica_negada_*</c> na origem); "Empresas com este cadastro".</item>
/// <item><b>CAT-04</b> — Modelo: a prévia por empresa (impedida: Part Number ou Código do Produto já existentes, dependência Inativa ou com Código de
/// Terceiros diferente, falta de permissão; disponível: com as dependências que cria), a criação confirmada das dependências que faltam e o
/// reaproveitamento das Ativas compatíveis, na mesma operação do destino. Nunca altera nem reativa cadastro do destino e nunca copia Ativo.</item>
/// </list>
/// É a dona da única exceção ao isolamento (CTX-06): a leitura do catálogo das empresas de destino e a gravação nelas, liberada só para o destino
/// conferido nesta operação.
/// </summary>
[ReplicaDoCatalogo("CAT-03/CAT-04: lista dos destinos, prévia, \"Empresas com este cadastro\" e a gravação nas empresas de destino conferidas")]
public sealed class CatalogoReplicaService(
    ICadastroRepository cadastros,
    ICatalogoReplicaRepository replica,
    IAccessRepository access,
    OperationalScopeService scopes,
    IUnitOfWork unitOfWork,
    DirectAuditLog direct,
    IAuditTrail trail,
    DomainEventService domainEvents,
    IEntitySnapshotService snapshots,
    ICurrentBusinessUnit currentBusinessUnit,
    ICurrentUser currentUser)
{
    private const string ModuloModelos = "modelos_ativo";

    private int EmpresaAtiva => currentBusinessUnit.Id
        ?? throw new InvalidOperationException("Empresa ativa não definida: a rota precisa de [RequirePermission].");

    private int UsuarioId => currentUser.Id ?? throw new InvalidOperationException("Usuário não autenticado.");

    // ── CAT-03: Fabricante, Tecnologia e Tipo de Ativo ───────────────────────────────────────────────────────────────

    /// <summary>GET .../{tipo}/replica/destinos?nome= — as empresas de destino para o nome ainda não gravado ("Replicar também para").</summary>
    public async Task<Result<IReadOnlyList<CatalogoDestinoDto>>> DestinosPorNomeAsync(CadastroTipo tipo, string? nome,
        CancellationToken cancellationToken = default) =>
        Result.Success(await DestinosAsync(tipo, CatalogoRegras.TextoOuNulo(nome) ?? string.Empty, cancellationToken));

    /// <summary>GET .../{tipo}/:id/replica/destinos — as empresas de destino do cadastro (Ativo) da empresa ativa.</summary>
    public async Task<Result<IReadOnlyList<CatalogoDestinoDto>>> DestinosAsync(CadastroTipo tipo, int origemId,
        CancellationToken cancellationToken = default)
    {
        var origem = await cadastros.GetAsync(tipo, origemId, cancellationToken);
        if (origem is null) return Error.NotFound(CadastroMessages.NotFound);
        if (origem.Status != CadastroStatus.Ativo) return Error.Validation(tipo.OrigemInativa);
        return Result.Success(await DestinosAsync(tipo, origem.Nome, cancellationToken));
    }

    private async Task<IReadOnlyList<CatalogoDestinoDto>> DestinosAsync(CadastroTipo tipo, string nome, CancellationToken cancellationToken)
    {
        var candidatas = await CandidatasAsync(cancellationToken);
        var chave = CatalogoRegras.ChaveNome(nome);
        var registros = chave.Length == 0
            ? []
            : await replica.ListCadastrosAsync(tipo, candidatas.Select(c => c.BusinessUnitId).ToList(), cancellationToken);
        var destinos = new List<CatalogoDestinoDto>();
        foreach (var c in candidatas)
        {
            var jaPossui = registros.Any(r => r.BusinessUnitId == c.BusinessUnitId && CatalogoRegras.ChaveNome(r.Nome) == chave);
            var podeIncluir = Pode(await PermissoesAsync(c.BusinessUnitId, cancellationToken), tipo.Module);
            var motivo = jaPossui ? tipo.JaPossui : !podeIncluir ? CadastroMessages.ReplicaForaDaAdministracao : null;
            destinos.Add(new CatalogoDestinoDto(c.BusinessUnitId, c.Codigo, c.Nome, motivo is null, motivo));
        }
        return destinos;
    }

    /// <summary>
    /// POST .../{tipo}/:id/replicar — <c>{ empresas }</c>: cada empresa conferida e gravada numa operação própria; o resultado por empresa. O cadastro
    /// de origem precisa estar Ativo (senão nada é gravado).
    /// </summary>
    public async Task<Result<IReadOnlyList<CatalogoReplicaResultadoDto>>> ReplicarSimplesAsync(CadastroTipo tipo, int origemId,
        IReadOnlyList<int>? empresas, CancellationToken cancellationToken = default)
    {
        var origem = await cadastros.GetAsync(tipo, origemId, cancellationToken);
        if (origem is null) return Error.NotFound(CadastroMessages.NotFound);
        if (origem.Status != CadastroStatus.Ativo) return Error.Validation(tipo.OrigemInativa);
        var destinos = Destinos(empresas);
        if (destinos.Count == 0) return Error.Validation(CadastroMessages.ReplicaSemEmpresas, "empresas");

        var empresasPorId = (await access.ListBusinessUnitsAsync(cancellationToken)).ToDictionary(b => b.Id);
        var origemEmpresa = empresasPorId.GetValueOrDefault(EmpresaAtiva);
        var chave = CatalogoRegras.ChaveNome(origem.Nome);
        var resultados = new List<CatalogoReplicaResultadoDto>();
        foreach (var destino in destinos)
        {
            var empresa = empresasPorId.GetValueOrDefault(destino);
            var trilha = new Trilha(tipo.Table, origem.Id, origem.Nome, origemEmpresa, destino, empresa);
            var conferencia = await ConferirAsync(destino, empresa, tipo.Module, cancellationToken);
            if (conferencia is not null)
            {
                resultados.Add(await NegarAsync(trilha, conferencia.Value.Resultado, conferencia.Value.Motivo, cancellationToken));
                continue;
            }

            var registros = await replica.ListCadastrosAsync(tipo, [destino], cancellationToken);
            if (registros.Any(r => CatalogoRegras.ChaveNome(r.Nome) == chave))
            {
                resultados.Add(Resultado(destino, empresa, ReplicaResultado.Impedido, tipo.JaPossui));
                continue;
            }

            try
            {
                int novoId;
                using (replica.LiberarGravacao(destino))
                {
                    novoId = await GravarNoDestinoAsync(async ct =>
                    {
                        var id = await CriarCadastroAsync(tipo, destino, origem.Nome, origem.CodigoTerceiros, trilha, ct);
                        return id;
                    }, cancellationToken);
                }
                resultados.Add(Resultado(destino, empresa, ReplicaResultado.Criado, null, novoId));
            }
            catch (UniqueConstraintViolationException)
            {
                replica.DescartarPendentes();
                resultados.Add(Resultado(destino, empresa, ReplicaResultado.Impedido, tipo.JaPossui));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                replica.DescartarPendentes();
                resultados.Add(await FalhaAsync(trilha, cancellationToken));
            }
        }
        return Result.Success<IReadOnlyList<CatalogoReplicaResultadoDto>>(resultados);
    }

    /// <summary>GET .../{tipo}/:id/empresas — as outras empresas disponíveis para o usuário com o mesmo nome normalizado (só leitura).</summary>
    public async Task<Result<IReadOnlyList<CatalogoEmpresaDto>>> EmpresasComCadastroAsync(CadastroTipo tipo, int id,
        CancellationToken cancellationToken = default)
    {
        var origem = await cadastros.GetAsync(tipo, id, cancellationToken);
        if (origem is null) return Error.NotFound(CadastroMessages.NotFound);
        var disponiveis = await EmpresasDisponiveisAsync(cancellationToken);
        if (disponiveis.Count == 0) return Result.Success<IReadOnlyList<CatalogoEmpresaDto>>([]);
        var chave = CatalogoRegras.ChaveNome(origem.Nome);
        var registros = await replica.ListCadastrosAsync(tipo, disponiveis.Select(e => e.BusinessUnitId).ToList(), cancellationToken);
        var com = registros.Where(r => CatalogoRegras.ChaveNome(r.Nome) == chave).Select(r => r.BusinessUnitId).ToHashSet();
        return Result.Success<IReadOnlyList<CatalogoEmpresaDto>>(disponiveis.Where(e => com.Contains(e.BusinessUnitId))
            .Select(e => new CatalogoEmpresaDto(e.BusinessUnitId, e.Codigo, e.Nome)).ToList());
    }

    // ── CAT-04: Modelo ───────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>GET .../modelos-ativo/:id/replica/previa — a prévia de cada empresa de destino.</summary>
    public async Task<Result<IReadOnlyList<ModeloReplicaPreviaDto>>> PreviaModeloAsync(int origemId, CancellationToken cancellationToken = default)
    {
        var origem = await OrigemModeloAsync(origemId, cancellationToken);
        if (origem.IsFailure) return origem.Error;
        var candidatas = await CandidatasAsync(cancellationToken);
        var dados = await DadosDestinoAsync(origem.Value, candidatas.Select(c => c.BusinessUnitId).ToList(), cancellationToken);
        var previa = new List<ModeloReplicaPreviaDto>();
        foreach (var c in candidatas)
        {
            var avaliacao = Avaliar(origem.Value, c.BusinessUnitId, await PermissoesAsync(c.BusinessUnitId, cancellationToken), dados);
            previa.Add(new ModeloReplicaPreviaDto(c.BusinessUnitId, c.Codigo, c.Nome, avaliacao.Impedimentos.Count == 0, avaliacao.Impedimentos,
                avaliacao.Cria.Select(x => x.Tipo.Cria(x.Nome)).ToList()));
        }
        return Result.Success<IReadOnlyList<ModeloReplicaPreviaDto>>(previa);
    }

    /// <summary>
    /// POST .../modelos-ativo/:id/replicar — <c>{ empresas, confirmar_dependencias }</c>: cada empresa conferida, avaliada de novo e gravada numa
    /// operação própria (as dependências que faltam e o Modelo juntos).
    /// </summary>
    public async Task<Result<IReadOnlyList<CatalogoReplicaResultadoDto>>> ReplicarModeloAsync(int origemId, CatalogoReplicarInput input,
        CancellationToken cancellationToken = default)
    {
        var origemResult = await OrigemModeloAsync(origemId, cancellationToken);
        if (origemResult.IsFailure) return origemResult.Error;
        var origem = origemResult.Value;
        var destinos = Destinos(input.Empresas);
        if (destinos.Count == 0) return Error.Validation(CadastroMessages.ReplicaSemEmpresas, "empresas");

        var empresasPorId = (await access.ListBusinessUnitsAsync(cancellationToken)).ToDictionary(b => b.Id);
        var origemEmpresa = empresasPorId.GetValueOrDefault(EmpresaAtiva);
        var resultados = new List<CatalogoReplicaResultadoDto>();
        foreach (var destino in destinos)
        {
            var empresa = empresasPorId.GetValueOrDefault(destino);
            var trilha = new Trilha("modelos_ativo", origem.Id, origem.Nome, origemEmpresa, destino, empresa);
            var conferencia = await ConferirAsync(destino, empresa, ModuloModelos, cancellationToken);
            if (conferencia is not null)
            {
                resultados.Add(await NegarAsync(trilha, conferencia.Value.Resultado, conferencia.Value.Motivo, cancellationToken));
                continue;
            }

            var dados = await DadosDestinoAsync(origem, [destino], cancellationToken);
            var avaliacao = Avaliar(origem, destino, await PermissoesAsync(destino, cancellationToken), dados);
            if (avaliacao.Impedimentos.Count > 0)
            {
                resultados.Add(Resultado(destino, empresa, ReplicaResultado.Impedido, string.Join("; ", avaliacao.Impedimentos)));
                continue;
            }
            if (avaliacao.Cria.Count > 0 && !input.ConfirmarDependencias)
            {
                resultados.Add(Resultado(destino, empresa, ReplicaResultado.Impedido, CadastroMessages.ReplicaDependenciasNaoConfirmadas));
                continue;
            }

            try
            {
                int novoId;
                using (replica.LiberarGravacao(destino))
                {
                    novoId = await GravarNoDestinoAsync(async ct =>
                    {
                        var ids = new Dictionary<CadastroTipo, int?>(avaliacao.Reaproveita);
                        foreach (var (tipo, nome, codigo) in avaliacao.Cria)
                            ids[tipo] = await CriarCadastroAsync(tipo, destino, nome, codigo, trilha, ct);

                        var modelo = ModeloAtivo.Create(destino, ids[CadastroTipo.Fabricantes]!.Value, ids.GetValueOrDefault(CadastroTipo.Tecnologias),
                            ids[CadastroTipo.TiposAtivo]!.Value, origem.Nome, origem.PartNumber, origem.CodigoProduto, origem.Descricao);
                        replica.Add(modelo);
                        await unitOfWork.SaveChangesAsync(ct);
                        replica.AddAuditLog(AuditCriacao(trilha, "modelos_ativo", modelo.Id, new AuditValues
                        {
                            ["business_unit_id"] = destino,
                            ["fabricante_id"] = modelo.FabricanteId,
                            ["tecnologia_id"] = modelo.TecnologiaId,
                            ["tipo_ativo_id"] = modelo.TipoAtivoId,
                            ["nome"] = modelo.Nome,
                            ["part_number"] = modelo.PartNumber,
                            ["codigo_produto"] = modelo.CodigoTerceiros,
                            ["descricao"] = modelo.Descricao,
                            ["status"] = modelo.Status,
                        }));
                        await unitOfWork.SaveChangesAsync(ct);
                        // Bloco B10 (ABI-14): o evento na transação do destino (falha = o destino é desfeito e sai como falha).
                        await domainEvents.AddAsync(new DomainEventRequest("modelo_ativo.criado", "modelo_ativo", modelo.Id)
                        {
                            BusinessUnitId = destino,
                            ActorUserId = currentUser.Id,
                            Payload = EventPayload.FromSnapshot(await snapshots.ModeloAtivoAsync(modelo.Id, ct)),
                        }, ct);
                        await unitOfWork.SaveChangesAsync(ct);
                        return modelo.Id;
                    }, cancellationToken);
                }
                resultados.Add(Resultado(destino, empresa, ReplicaResultado.Criado, null, novoId,
                    avaliacao.Cria.Select(x => $"{x.Tipo.Rotulo} {x.Nome}").ToList()));
            }
            catch (UniqueConstraintViolationException)
            {
                replica.DescartarPendentes();
                resultados.Add(Resultado(destino, empresa, ReplicaResultado.Impedido, CadastroMessages.ReplicaPartNumberExiste));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                replica.DescartarPendentes();
                resultados.Add(await FalhaAsync(trilha, cancellationToken));
            }
        }
        return Result.Success<IReadOnlyList<CatalogoReplicaResultadoDto>>(resultados);
    }

    private async Task<Result<ModeloAtivoDto>> OrigemModeloAsync(int origemId, CancellationToken cancellationToken)
    {
        var origem = await cadastros.GetModeloDetailAsync(origemId, cancellationToken);
        if (origem is null) return Error.NotFound(CadastroMessages.ModeloNotFound);
        if (origem.Status != CadastroStatus.Ativo) return Error.Validation(CadastroMessages.ModeloOrigemInativo);
        if (CatalogoRegras.TextoOuNulo(origem.PartNumber) is null || CatalogoRegras.TextoOuNulo(origem.CodigoProduto) is null)
            return Error.Validation(CadastroMessages.ModeloOrigemIncompleto);
        return origem;
    }

    /// <summary>Dados das empresas de destino para a avaliação do Modelo: as chaves dos modelos e as dependências pelo nome.</summary>
    private sealed record DadosDestino(
        IReadOnlyList<ModeloChaveRow> Modelos,
        IReadOnlyDictionary<CadastroTipo, IReadOnlyList<CatalogoRegistroRow>> Dependencias);

    private async Task<DadosDestino> DadosDestinoAsync(ModeloAtivoDto origem, IReadOnlyCollection<int> empresas, CancellationToken cancellationToken)
    {
        if (empresas.Count == 0) return new DadosDestino([], new Dictionary<CadastroTipo, IReadOnlyList<CatalogoRegistroRow>>());
        var dependencias = new Dictionary<CadastroTipo, IReadOnlyList<CatalogoRegistroRow>>();
        foreach (var (tipo, nome, _) in DependenciasDaOrigem(origem))
            dependencias[tipo] = (await replica.ListCadastrosAsync(tipo, empresas, cancellationToken))
                .Where(r => CatalogoRegras.ChaveNome(r.Nome) == CatalogoRegras.ChaveNome(nome)).ToList();
        return new DadosDestino(await replica.ListModelosAsync(empresas, cancellationToken), dependencias);
    }

    private static IEnumerable<(CadastroTipo Tipo, string Nome, string? Codigo)> DependenciasDaOrigem(ModeloAtivoDto origem)
    {
        yield return (CadastroTipo.Fabricantes, origem.FabricanteNome ?? string.Empty, origem.FabricanteCodigoTerceiros);
        if (origem.TecnologiaId is not null) yield return (CadastroTipo.Tecnologias, origem.TecnologiaNome ?? string.Empty, origem.TecnologiaCodigoTerceiros);
        yield return (CadastroTipo.TiposAtivo, origem.TipoAtivoNome ?? string.Empty, origem.TipoAtivoCodigoTerceiros);
    }

    private sealed record AvaliacaoModelo(
        IReadOnlyList<string> Impedimentos,
        IReadOnlyList<(CadastroTipo Tipo, string Nome, string? Codigo)> Cria,
        IReadOnlyDictionary<CadastroTipo, int?> Reaproveita);

    /// <summary>
    /// Prévia de uma empresa (CAT-04): impedida pelo Part Number ou pelo Código do Produto já existentes, pela dependência Inativa ou com Código de
    /// Terceiros diferente (vazio de um dos lados não impede) e pela falta de permissão (do Modelo ou da dependência que precisaria ser criada).
    /// </summary>
    private static AvaliacaoModelo Avaliar(ModeloAtivoDto origem, int empresa, IReadOnlyList<EffectivePermissionDto>? permissoes, DadosDestino dados)
    {
        var impedimentos = new List<string>();
        var modelos = dados.Modelos.Where(m => m.BusinessUnitId == empresa).ToList();
        var pn = CatalogoRegras.ChaveCodigo(origem.PartNumber);
        var mesmoPn = modelos.Where(m => CatalogoRegras.ChaveCodigo(m.PartNumber) == pn).ToList();
        if (mesmoPn.Any(m => m.Status == CadastroStatus.Ativo)) impedimentos.Add(CadastroMessages.ReplicaPartNumberExiste);
        else if (mesmoPn.Count > 0) impedimentos.Add(CadastroMessages.ReplicaPartNumberExisteInativo);
        var codigo = CatalogoRegras.ChaveCodigo(origem.CodigoProduto);
        if (modelos.Any(m => CatalogoRegras.ChaveCodigo(m.CodigoProduto) == codigo)) impedimentos.Add(CadastroMessages.ReplicaCodigoProdutoExiste);
        if (!Pode(permissoes, ModuloModelos)) impedimentos.Add(CadastroMessages.ReplicaForaDaAdministracao);

        var cria = new List<(CadastroTipo, string, string?)>();
        var reaproveita = new Dictionary<CadastroTipo, int?>();
        foreach (var (tipo, nome, codigoOrigem) in DependenciasDaOrigem(origem))
        {
            var mesmos = dados.Dependencias.GetValueOrDefault(tipo, []).Where(r => r.BusinessUnitId == empresa).ToList();
            var compativel = mesmos.FirstOrDefault(r => r.Status == CadastroStatus.Ativo && CatalogoRegras.CodigosCompativeis(codigoOrigem, r.CodigoTerceiros));
            if (compativel is not null) reaproveita[tipo] = compativel.Id;
            else if (mesmos.Any(r => r.Status == CadastroStatus.Ativo)) impedimentos.Add(tipo.CodigoDiferenteNoDestino);
            else if (mesmos.Count > 0) impedimentos.Add(tipo.InativoNoDestino);
            else if (!Pode(permissoes, tipo.Module)) impedimentos.Add(tipo.SemPermissaoNoDestino);
            else cria.Add((tipo, nome, codigoOrigem));
        }
        return new AvaliacaoModelo(impedimentos, cria, reaproveita);
    }

    // ── Apoio comum ──────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Quem está na trilha da réplica: o cadastro de origem, a empresa de origem e a de destino.</summary>
    private sealed record Trilha(string Tabela, int OrigemId, string Nome, BusinessUnitRefDto? OrigemEmpresa, int DestinoId,
        BusinessUnitRefDto? DestinoEmpresa);

    /// <summary>
    /// Conferência do destino nesta operação: a empresa ativa, a que não existe ou não está Ativa e a que não está disponível para o usuário (sem
    /// vínculo vigente) = negado; sem a ação incluir do módulo = não permitido. Nulo = pode gravar.
    /// </summary>
    private async Task<(string Resultado, string Motivo)?> ConferirAsync(int destino, BusinessUnitRefDto? empresa, string modulo,
        CancellationToken cancellationToken)
    {
        if (destino == EmpresaAtiva || empresa is null || empresa.Status != EmpresaStatus.Ativa)
            return (ReplicaResultado.Negado, CadastroMessages.ReplicaEmpresaIndisponivel);
        var scope = await scopes.GetAsync(UsuarioId, destino, cancellationToken);
        if (scope is null || scope.SomenteConsulta) return (ReplicaResultado.Negado, CadastroMessages.ReplicaEmpresaIndisponivel);
        if (!Pode(scope.Permissions, modulo)) return (ReplicaResultado.NaoPermitido, CadastroMessages.ReplicaForaDaAdministracao);
        return null;
    }

    /// <summary>Grava no destino numa operação própria (transação): a falha não desfaz as outras empresas nem a origem.</summary>
    private async Task<int> GravarNoDestinoAsync(Func<CancellationToken, Task<int>> gravar, CancellationToken cancellationToken)
    {
        var id = 0;
        var result = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            id = await gravar(ct);
            return Result.Success();
        }, cancellationToken);
        if (result.IsFailure) throw new InvalidOperationException(result.Error!.Message);
        return id;
    }

    /// <summary>Cria o cadastro simples no destino (novo, Ativo, com os mesmos atributos, id e auditoria próprios; sem copiar o histórico).</summary>
    private async Task<int> CriarCadastroAsync(CadastroTipo tipo, int destino, string nome, string? codigoTerceiros, Trilha trilha,
        CancellationToken cancellationToken)
    {
        var novo = tipo.Novo().Preencher(destino, nome, codigoTerceiros);
        replica.Add(novo);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        replica.AddAuditLog(AuditCriacao(trilha, tipo.Table, novo.Id, new AuditValues
        {
            ["business_unit_id"] = destino,
            ["nome"] = novo.Nome,
            ["codigo_terceiros"] = novo.CodigoTerceiros,
            ["status"] = novo.Status,
        }));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return novo.Id;
    }

    private Domain.Auditoria.AuditLog AuditCriacao(Trilha trilha, string tabela, int id, AuditValues valores)
    {
        valores["replica_empresa_origem"] = trilha.OrigemEmpresa?.Code;
        valores["replica_empresa_destino"] = trilha.DestinoEmpresa?.Code;
        valores["replica_origem_id"] = trilha.Tabela == tabela ? trilha.OrigemId : null;
        valores["replica_de"] = $"{trilha.Tabela}:{trilha.OrigemId}";
        return direct.FromEntry(new AuditEntry($"criacao_replica_{tabela}", tabela, AuditResult.Success)
        {
            ActorUserId = currentUser.Id,
            BusinessUnitId = trilha.DestinoId,
            RecordId = id,
            NewValues = valores,
        });
    }

    /// <summary>Tentativa negada (negado ou não permitido): a trilha na empresa de origem, com a empresa de destino e o cadastro.</summary>
    private async Task<CatalogoReplicaResultadoDto> NegarAsync(Trilha trilha, string resultado, string motivo, CancellationToken cancellationToken)
    {
        await trail.LogAsync(new AuditEntry($"replica_negada_{trilha.Tabela}", trilha.Tabela, AuditResult.Error)
        {
            ActorUserId = currentUser.Id,
            BusinessUnitId = EmpresaAtiva,
            RecordId = trilha.OrigemId,
            NewValues = Valores(trilha, resultado, motivo),
        }, cancellationToken);
        return Resultado(trilha.DestinoId, trilha.DestinoEmpresa, resultado, motivo);
    }

    private async Task<CatalogoReplicaResultadoDto> FalhaAsync(Trilha trilha, CancellationToken cancellationToken)
    {
        await trail.LogAsync(new AuditEntry($"replica_falha_{trilha.Tabela}", trilha.Tabela, AuditResult.Error)
        {
            ActorUserId = currentUser.Id,
            BusinessUnitId = EmpresaAtiva,
            RecordId = trilha.OrigemId,
            NewValues = Valores(trilha, ReplicaResultado.Falha, CadastroMessages.ReplicaFalha),
        }, cancellationToken);
        return Resultado(trilha.DestinoId, trilha.DestinoEmpresa, ReplicaResultado.Falha, CadastroMessages.ReplicaFalha);
    }

    private static AuditValues Valores(Trilha trilha, string resultado, string motivo) => new()
    {
        ["cadastro"] = trilha.Tabela,
        ["cadastro_id"] = trilha.OrigemId,
        ["nome"] = trilha.Nome,
        ["empresa_origem_id"] = trilha.OrigemEmpresa?.Id,
        ["empresa_origem"] = trilha.OrigemEmpresa?.Code,
        ["empresa_destino_id"] = trilha.DestinoId,
        ["empresa_destino"] = trilha.DestinoEmpresa?.Code,
        ["resultado"] = resultado,
        ["motivo"] = motivo,
    };

    private static CatalogoReplicaResultadoDto Resultado(int destino, BusinessUnitRefDto? empresa, string resultado, string? motivo, int? id = null,
        IReadOnlyList<string>? criados = null) =>
        new(destino, empresa?.Code, empresa?.Name, resultado, motivo, id, criados ?? []);

    /// <summary>
    /// Empresas candidatas a destino: para o administrador global, toda empresa Ativa; para os demais, as Ativas em que tem vínculo vigente. Nunca
    /// a empresa ativa. Pelo código.
    /// </summary>
    private async Task<IReadOnlyList<CatalogoEmpresaCandidata>> CandidatasAsync(CancellationToken cancellationToken)
    {
        var ativa = EmpresaAtiva;
        if (await access.IsGlobalAdminAsync(UsuarioId, cancellationToken))
            return (await access.ListBusinessUnitsAsync(cancellationToken))
                .Where(b => b.Status == EmpresaStatus.Ativa && b.Id != ativa)
                .Select(b => new CatalogoEmpresaCandidata(b.Id, b.Code, b.Name, b.Status, true))
                .OrderBy(c => c.Codigo, StringComparer.Ordinal).ToList();
        return (await access.ListAssignmentsAsync(UsuarioId, cancellationToken))
            .Where(l => l.BusinessUnitStatus == EmpresaStatus.Ativa && l.BusinessUnitId != ativa)
            .GroupBy(l => l.BusinessUnitId).Select(g => g.First())
            .Select(l => new CatalogoEmpresaCandidata(l.BusinessUnitId, l.BusinessUnitCode, l.BusinessUnitName, EmpresaStatus.Ativa, true))
            .OrderBy(c => c.Codigo, StringComparer.Ordinal).ToList();
    }

    /// <summary>As outras empresas disponíveis para o usuário (EMP-03): a Ativa com vínculo vigente e, para o administrador global, também a Inativa e a Encerrada.</summary>
    private async Task<IReadOnlyList<CatalogoEmpresaCandidata>> EmpresasDisponiveisAsync(CancellationToken cancellationToken)
    {
        var ativa = EmpresaAtiva;
        if (await access.IsGlobalAdminAsync(UsuarioId, cancellationToken))
            return (await access.ListBusinessUnitsAsync(cancellationToken))
                .Where(b => b.Id != ativa && EmpresaDisponibilidade.Avaliar(b.Status, administradorGlobal: true, temVinculoVigente: false).Disponivel)
                .Select(b => new CatalogoEmpresaCandidata(b.Id, b.Code, b.Name, b.Status, false))
                .OrderBy(c => c.Codigo, StringComparer.Ordinal).ToList();
        return await CandidatasAsync(cancellationToken);
    }

    /// <summary>Permissões do usuário na empresa (o escopo operacional dela), ou nulo se a empresa não está disponível para ele.</summary>
    private async Task<IReadOnlyList<EffectivePermissionDto>?> PermissoesAsync(int empresa, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(UsuarioId, empresa, cancellationToken);
        return scope is null || scope.SomenteConsulta ? null : scope.Permissions;
    }

    private static bool Pode(IReadOnlyList<EffectivePermissionDto>? permissoes, string modulo) =>
        permissoes?.Any(p => p.ModuleName == modulo && p.CanCreate) == true;

    private static List<int> Destinos(IReadOnlyList<int>? empresas) => (empresas ?? []).Where(e => e > 0).Distinct().ToList();
}
