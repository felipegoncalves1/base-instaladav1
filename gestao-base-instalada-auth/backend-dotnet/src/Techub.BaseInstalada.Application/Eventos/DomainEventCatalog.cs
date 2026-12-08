using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Techub.BaseInstalada.Application.Eventos;

/// <summary>
/// Um tipo de evento do catálogo (DomainEventCatalogEntry do Node): quando dispara, agregado, versão do schema, se exige BU,
/// origens possíveis (<c>api</c>, <c>ui</c>, <c>integration</c>, <c>job</c>) e um exemplo de <c>data</c>.
/// </summary>
public sealed record DomainEventCatalogEntry(
    [property: JsonPropertyName("eventType")] string EventType,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("aggregateType")] string AggregateType,
    [property: JsonPropertyName("schemaVersion")] string SchemaVersion,
    [property: JsonPropertyName("requiresBusinessUnit")] bool RequiresBusinessUnit,
    [property: JsonPropertyName("origins")] IReadOnlyList<string> Origins,
    [property: JsonPropertyName("dataExample")] JsonObject? DataExample);

/// <summary>
/// Catálogo oficial dos eventos de domínio da Base Instalada: os 59 tipos do DomainEventCatalog.ts do Node e, desde o bloco B07 (CLI-04), os três do
/// Vínculo de Cliente (<c>vinculo_cliente.criado</c>, <c>.alterado</c> e <c>.encerrado</c> [proposta], só da Base Instalada — não vão ao OE). O
/// conteúdo é o <c>DomainEventCatalog.json</c> embutido; ele nasceu do arquivo do Node (<c>node tools/domain-event-catalog/generate.mjs</c>), mas o
/// Node está congelado e o JSON passou a ser a fonte: não regere (o gerador apagaria os tipos acrescentados pelo .NET). Bloco B08: saíram
/// <c>localidade.*</c> e <c>projeto.cliente_*</c>/<c>clientes_sincronizados</c>. Bloco B10 (ABI-14): saíram os 12 tipos de ciclo nunca emitidos ou
/// substituídos (<c>ciclo.pendente_criado</c>, <c>.em_implantacao</c>, <c>.ativado</c>, <c>.devolucao_solicitada</c>, <c>.devolvido</c>,
/// <c>.nf_envio_alterada</c>, <c>.nf_devolucao_alterada</c>, <c>.troca_tecnica_vinculada|iniciada|alterada|removida</c>, <c>.localidade_alterada</c>)
/// e entraram <c>base_instalada.estado_ciclos</c> e <c>base_instalada.carga_inicial</c> (emitidos pela ABI-15) — 47 tipos. Bloco B12: entraram os sete
/// eventos das operações com dois ciclos — <c>ciclo.troca_endereco_iniciada</c>, <c>_concluida</c>, <c>_desistida</c>, <c>_convertida_devolucao</c>
/// (ABI-08), <c>ciclo.mudanca_vinculo_registrada</c> (ABI-09), <c>ciclo.troca_tecnica_registrada</c> e <c>ciclo.troca_tecnica_desistida</c> (ABI-17)
/// — 54 tipos. Bloco B13 (ABI-01): entrou o aviso de reanálise ao OE, <c>conciliacao.reanalise</c> (agregado <c>solicitacao_oe</c>) — 55 tipos. Bloco B14
/// (ABI-04): entraram as respostas ao OE <c>conciliacao.confirmada</c>, <c>conciliacao.recusada</c> e <c>conciliacao.regularizada</c> — 58 tipos. Usado pelo
/// <see cref="DomainEventService"/> (tipo desconhecido e BU obrigatória) e, na fase de Webhooks, pelo <c>GET /api/v1/webhooks/event-catalog</c>.
/// </summary>
public static class DomainEventCatalog
{
    private const string ResourceName = "Techub.BaseInstalada.Application.Eventos.DomainEventCatalog.json";

    private static readonly Lazy<IReadOnlyList<DomainEventCatalogEntry>> EntriesLazy = new(Load);
    private static readonly Lazy<IReadOnlyDictionary<string, DomainEventCatalogEntry>> IndexLazy =
        new(() => EntriesLazy.Value.ToDictionary(e => e.EventType, StringComparer.Ordinal));

    /// <summary>Todos os eventos, na ordem do catálogo do Node.</summary>
    public static IReadOnlyList<DomainEventCatalogEntry> Entries => EntriesLazy.Value;

    /// <summary>Entrada do tipo de evento, ou nulo se desconhecido (getDomainEventCatalogEntry).</summary>
    public static DomainEventCatalogEntry? Find(string eventType) => IndexLazy.Value.GetValueOrDefault(eventType);

    /// <summary>O tipo está no catálogo? (isKnownEventType).</summary>
    public static bool IsKnown(string eventType) => IndexLazy.Value.ContainsKey(eventType);

    /// <summary>Tipos registrados em ordem (listEventTypes: <c>sort()</c> do JavaScript = ordinal).</summary>
    public static IReadOnlyList<string> ListEventTypes() => IndexLazy.Value.Keys.Order(StringComparer.Ordinal).ToList();

    private static IReadOnlyList<DomainEventCatalogEntry> Load()
    {
        using var stream = typeof(DomainEventCatalog).Assembly.GetManifestResourceStream(ResourceName)
                           ?? throw new InvalidOperationException($"Recurso {ResourceName} não embutido na Application.");
        return JsonSerializer.Deserialize<List<DomainEventCatalogEntry>>(stream)
               ?? throw new InvalidOperationException("DomainEventCatalog.json vazio.");
    }
}
