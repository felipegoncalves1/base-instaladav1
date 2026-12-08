using System.Text.Json.Nodes;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.Application.VinculosClientes;

/// <summary>
/// Trilha e eventos de domínio do Vínculo de Cliente (bloco B07 — CLI-04, CLI-05, CLI-06 e o encerramento pelo Projeto), gravados na mesma
/// transação da operação: <c>criacao_vinculo_cliente</c>/<c>vinculo_cliente.criado</c>, <c>edicao_vinculo_cliente</c>/<c>vinculo_cliente.alterado</c>
/// e <c>encerramento_vinculo_cliente</c>/<c>vinculo_cliente.encerrado</c> [proposta] — os eventos ficam só no catálogo da Base Instalada.
/// A trilha é da tabela <c>vinculos_clientes</c>, registro = o vínculo (o histórico da tela lê dela).
/// </summary>
public sealed class VinculoClienteTrilha(
    IVinculoClienteRepository repository,
    DirectAuditLog direct,
    DomainEventService domainEvents,
    ICurrentUser currentUser)
{
    public const string Entity = "vinculos_clientes";
    public const string CriacaoAction = "criacao_vinculo_cliente";
    public const string EdicaoAction = "edicao_vinculo_cliente";
    public const string EncerramentoAction = "encerramento_vinculo_cliente";

    public const string EventoCriado = "vinculo_cliente.criado";
    public const string EventoAlterado = "vinculo_cliente.alterado";
    public const string EventoEncerrado = "vinculo_cliente.encerrado";

    /// <summary>Campos do vínculo na trilha e no histórico.</summary>
    public static readonly IReadOnlyList<string> Campos =
        ["cliente_id", "projeto_id", "contrato_id", "vigencia_inicial", "vigencia_final", "status", "encerrado_antes_do_inicio", "justificativa"];

    /// <summary>Os campos do vínculo (datas "AAAA-MM-DD").</summary>
    public static AuditValues Valores(VinculoCliente v) => new()
    {
        ["cliente_id"] = v.ClienteId,
        ["projeto_id"] = v.ProjetoId,
        ["contrato_id"] = v.ContratoId,
        ["vigencia_inicial"] = VinculoDatas.Texto(v.VigenciaInicial),
        ["vigencia_final"] = VinculoDatas.Texto(v.VigenciaFinal),
        ["status"] = v.Status,
        ["encerrado_antes_do_inicio"] = v.EncerradoAntesDoInicio,
        ["justificativa"] = v.Justificativa,
    };

    /// <summary>Inclusão (o vínculo já tem o id).</summary>
    public async Task CriacaoAsync(VinculoCliente v, CancellationToken cancellationToken)
    {
        var (audit, evento) = await MontarCriacaoAsync(v, cancellationToken);
        repository.AddAuditLog(audit);
        if (evento is not null) repository.AddEvent(evento);
    }

    /// <summary>
    /// A trilha e o evento da inclusão, sem gravar — para quem acumula a trilha e grava no fim da própria transação (a importação do escopo contratado,
    /// AJ-API-01: desfeito o item, nada fica).
    /// </summary>
    public async Task<(Domain.Auditoria.AuditLog Audit, Domain.Eventos.DomainEvent? Evento)> MontarCriacaoAsync(VinculoCliente v,
        CancellationToken cancellationToken) =>
        (Audit(CriacaoAction, v, null, Valores(v)), await MontarEventoAsync(EventoCriado, v, null, cancellationToken));

    /// <summary>Edição: só os campos que mudaram (anterior e novo) e o evento com <c>camposAlterados</c>/<c>changes</c>.</summary>
    public async Task EdicaoAsync(VinculoCliente v, AuditValues antes, AuditValues depois, CancellationToken cancellationToken)
    {
        repository.AddAuditLog(Audit(EdicaoAction, v, antes, depois));
        var changes = FieldChanges.Compute(antes, depois, Campos);
        await EventoAsync(EventoAlterado, v, payload =>
        {
            payload["camposAlterados"] = FieldChanges.FieldNames(changes);
            payload["changes"] = FieldChanges.ToJson(changes);
        }, cancellationToken);
    }

    /// <summary>
    /// Encerramento (CLI-05 pela ação "Encerrar"; CLI-06 pela inativação do cliente; PRJ-03 pelo encerramento ou cancelamento do Projeto): situação e
    /// Vigência Final anteriores e novas, a marca "Encerrado antes do início", a justificativa e, na ação "Encerrar", a data de encerramento; o
    /// <paramref name="motivo"/> diz a operação de origem.
    /// </summary>
    public async Task EncerramentoAsync(VinculoCliente v, VinculoVigencia antes, string motivo, DateTime? dataEncerramento,
        CancellationToken cancellationToken)
    {
        var oldValues = new AuditValues
        {
            ["status"] = VinculoClienteStatus.Ativo,
            ["vigencia_final"] = VinculoDatas.Texto(antes.Fim),
        };
        var newValues = new AuditValues
        {
            ["status"] = v.Status,
            ["vigencia_final"] = VinculoDatas.Texto(v.VigenciaFinal),
            ["encerrado_antes_do_inicio"] = v.EncerradoAntesDoInicio,
            ["justificativa"] = v.Justificativa,
            ["motivo"] = motivo,
        };
        if (dataEncerramento is { } data) newValues["data_encerramento"] = VinculoDatas.Texto(data);
        repository.AddAuditLog(Audit(EncerramentoAction, v, oldValues, newValues));
        await EventoAsync(EventoEncerrado, v, payload => payload["motivo"] = motivo, cancellationToken);
    }

    private Domain.Auditoria.AuditLog Audit(string action, VinculoCliente v, AuditValues? oldValues, AuditValues? newValues) =>
        direct.FromEntry(new AuditEntry(action, Entity, AuditResult.Success)
        {
            ActorUserId = currentUser.Id,
            BusinessUnitId = v.BusinessUnitId,
            RecordId = v.Id,
            OldValues = oldValues,
            NewValues = newValues,
        });

    private async Task EventoAsync(string eventType, VinculoCliente v, Action<JsonObject>? extra, CancellationToken cancellationToken)
    {
        if (await MontarEventoAsync(eventType, v, extra, cancellationToken) is { } domainEvent) repository.AddEvent(domainEvent);
    }

    private async Task<Domain.Eventos.DomainEvent?> MontarEventoAsync(string eventType, VinculoCliente v, Action<JsonObject>? extra,
        CancellationToken cancellationToken)
    {
        var payload = new JsonObject
        {
            ["vinculoClienteId"] = v.Id,
            ["clienteId"] = v.ClienteId,
            ["projetoId"] = v.ProjetoId,
            ["contratoId"] = v.ContratoId,
            ["vigenciaInicial"] = VinculoDatas.Texto(v.VigenciaInicial),
            ["vigenciaFinal"] = VinculoDatas.Texto(v.VigenciaFinal),
            ["status"] = v.Status,
            ["encerradoAntesDoInicio"] = v.EncerradoAntesDoInicio,
            ["justificativa"] = v.Justificativa,
            ["businessUnitId"] = v.BusinessUnitId,
        };
        extra?.Invoke(payload);
        var request = new DomainEventRequest(eventType, "vinculo_cliente", v.Id)
        {
            BusinessUnitId = v.BusinessUnitId,
            ActorUserId = currentUser.Id,
            ClienteId = v.ClienteId,
            ProjetoId = v.ProjetoId,
            ContratoId = v.ContratoId,
            Payload = payload,
        };
        return await domainEvents.BuildAsync(request, cancellationToken);
    }
}

/// <summary>
/// Operações simultâneas sobre a cobertura dos ciclos da loja (CLI-05 [proposta]): a operação trava a cobertura da loja logo no começo da transação
/// (grava a versão seguinte da linha de <c>vinculos_clientes_cobertura</c> contra a versão lida) e só então lê e confere vínculos e ciclos. Quem
/// perde a corrida (outra operação gravou a cobertura da mesma loja depois da leitura) esquece o que leu e executa de novo, uma vez: a segunda
/// execução confere com o que a outra gravou e, sem cobertura, é recusada com a lista dos ciclos, na mensagem da própria operação.
/// </summary>
public static class CoberturaConcorrente
{
    /// <summary>Chave da linha da cobertura: duas operações criando a primeira linha da mesma loja ao mesmo tempo também é corrida perdida.</summary>
    public const string ChaveDaCobertura = "PK_vinculos_clientes_cobertura";

    public static async Task<TResult> ExecutarAsync<TResult>(IVinculoClienteRepository repository, Func<Task<TResult>> operacao)
    {
        try
        {
            return await operacao();
        }
        catch (Exception ex) when (PerdeuACorrida(ex))
        {
            repository.DescartarRastreados();
            return await operacao();
        }
    }

    public static bool PerdeuACorrida(Exception ex) =>
        ex is ConcurrencyConflictException || ex is UniqueConstraintViolationException { IndexName: ChaveDaCobertura };
}
