using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Ciclos;

/// <summary>
/// Valores JSON da trilha com a semântica do JavaScript: chave ausente (<c>undefined</c>) ≠ <c>null</c>, verdade (<c>if (x)</c>),
/// igualdade estrita (<c>===</c>) e texto de template (<c>`${x}`</c>).
/// </summary>
internal static class Js
{
    /// <summary>Texto JSON da coluna → valor (<c>parseJsonSafe</c>: vazio ou inválido = null).</summary>
    public static JsonNode? Parse(string? json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try
        {
            return JsonNode.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary><c>obj[key]</c>: (presente, valor).</summary>
    public static (bool Present, JsonNode? Value) Get(JsonObject obj, string key) =>
        obj.TryGetPropertyValue(key, out var value) ? (true, value) : (false, null);

    public static bool Truthy(bool present, JsonNode? value)
    {
        if (!present || value is null) return false;
        return value.GetValueKind() switch
        {
            JsonValueKind.False => false,
            JsonValueKind.String => value.GetValue<string>().Length > 0,
            JsonValueKind.Number => value.GetValue<double>() is var d && d != 0 && !double.IsNaN(d),
            _ => true,
        };
    }

    /// <summary><c>a === b</c> (objetos e listas nunca são iguais: referências diferentes).</summary>
    public static bool StrictEquals((bool Present, JsonNode? Value) a, (bool Present, JsonNode? Value) b)
    {
        if (!a.Present || !b.Present) return a.Present == b.Present;
        if (a.Value is null || b.Value is null) return a.Value is null && b.Value is null;
        var kind = a.Value.GetValueKind();
        if (kind != b.Value.GetValueKind()) return false;
        return kind switch
        {
            JsonValueKind.String => a.Value.GetValue<string>() == b.Value.GetValue<string>(),
            JsonValueKind.Number => a.Value.GetValue<double>().Equals(b.Value.GetValue<double>()),
            JsonValueKind.True or JsonValueKind.False => true,
            _ => false,
        };
    }

    /// <summary><c>`${x}`</c>: undefined → "undefined", null → "null", números como o JavaScript, objeto → "[object Object]".</summary>
    public static string Template(bool present, JsonNode? value)
    {
        if (!present) return "undefined";
        if (value is null) return "null";
        return value.GetValueKind() switch
        {
            JsonValueKind.String => value.GetValue<string>(),
            JsonValueKind.Number => NodeCompat.NumberToString(value.GetValue<double>()),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Array => string.Join(",", value.AsArray().Select(item => item is null ? string.Empty : Template(true, item))),
            _ => "[object Object]",
        };
    }

    /// <summary><c>x ?? null</c> como nó (cópia).</summary>
    public static JsonNode? OrNull(bool present, JsonNode? value) => present ? value?.DeepClone() : null;
}

/// <summary>Registro da trilha já com os valores JSON lidos.</summary>
public sealed record CicloTimelineLog(int Id, string Action, DateTime? CreatedAt, string Usuario, JsonNode? OldValues, JsonNode? NewValues);

/// <summary>
/// GET /api/v1/base-instalada/:id/timeline (buildTimelineEvents + buildTimelineResumo do Node): eventos da trilha
/// (criação, mudança de status, status operacional, dados financeiros, vínculos, monitoramento, encerramento,
/// cancelamento) com a duração do status anterior, e o resumo por status. Datas: <c>data_hora</c> e <c>inicio</c>/<c>fim</c> em
/// ISO UTC; <c>*_formatado</c> com os componentes UTC (o <c>formatBR</c> do Node usa <c>getUTC*</c>).
/// </summary>
public static class CicloTimeline
{
    private static readonly string[] FinancialFields = ["valor_amortizacao", "parcela_atual", "parcela_total", "saldo_residual"];

    private static readonly Dictionary<string, string> FinancialLabels = new()
    {
        ["valor_amortizacao"] = "Amortização", ["parcela_atual"] = "Parcela atual", ["parcela_total"] = "Parcela total", ["saldo_residual"] = "Saldo residual",
    };

    private static readonly string[] VinculoFields = ["cliente_id", "projeto_id", "contrato_id"];

    private static readonly Dictionary<string, string> VinculoLabels = new() { ["cliente_id"] = "Cliente", ["projeto_id"] = "Projeto", ["contrato_id"] = "Contrato" };

    /// <summary>Ações da trilha que entram na timeline.</summary>
    public static readonly IReadOnlyList<string> Actions =
        ["criacao_ciclo", "criacao_ciclo_integracao", "edicao_ciclo", "transicao_status_ciclo", "encerramento_ciclo", "cancelamento_ciclo"];

    private sealed record Duration(int Dias, int Horas, int Minutos, string Texto)
    {
        public JsonObject ToJson() => new() { ["dias"] = Dias, ["horas"] = Horas, ["minutos"] = Minutos, ["texto"] = Texto };
    }

    private sealed record Transition(JsonNode? Status, DateTime From, DateTime? To);

    public static JsonObject Build(CicloResumoRow ciclo, IReadOnlyList<CicloTimelineLog> logs, DateTime now, TimeSpan utcOffset)
    {
        var timeline = BuildEvents(logs, utcOffset, out var markers);
        var result = new JsonObject
        {
            ["ciclo"] = new JsonObject
            {
                ["id"] = ciclo.Id,
                ["ciclo_codigo"] = ciclo.CicloCodigo,
                ["status_atual"] = ciclo.Status,
                ["situacao"] = ciclo.Situacao,
                // Datas "AAAA-MM-DD" (calendarDay do Node desde 29/11; antes saía "Mon Jun 01").
                ["data_inicio"] = ciclo.DataInicio.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["data_fim"] = ciclo.DataFim?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            },
            ["timeline"] = timeline,
            ["resumo"] = BuildResumo(markers, ciclo, now, utcOffset),
        };
        if (timeline.Count == 0) result["limitacao"] = CicloMessages.TimelineSemHistorico;
        return result;
    }

    /// <summary>Marcos de status para o resumo: tipo, quando e o status novo (presente ou não).</summary>
    private sealed record Marker(string Tipo, DateTime When, bool HasStatus, JsonNode? Status);

    private static JsonArray BuildEvents(IReadOnlyList<CicloTimelineLog> logs, TimeSpan utcOffset, out List<Marker> markers)
    {
        var events = new JsonArray();
        markers = [];
        var counter = 1;
        DateTime? lastStatusTs = null;
        (bool Present, JsonNode? Value) lastStatus = (false, null);

        foreach (var log in logs)
        {
            var ts = log.CreatedAt ?? DateTime.SpecifyKind(DateTime.UnixEpoch + utcOffset, DateTimeKind.Unspecified);
            var nv = log.NewValues as JsonObject ?? [];
            var ov = log.OldValues as JsonObject ?? [];
            var dataHora = log.CreatedAt is { } created ? NodeCompat.ToIsoUtc(created, utcOffset) : null;
            JsonObject? Dur() => lastStatusTs is { } last && Js.Truthy(lastStatus.Present, lastStatus.Value) ? Calc(last, ts).ToJson() : null;

            JsonObject Event(string tipo, string titulo, string descricao, JsonNode? statusAnterior, (bool Present, JsonNode? Value) statusNovo,
                JsonObject? duracao, JsonObject metadados)
            {
                var evt = new JsonObject
                {
                    ["id"] = $"evt-{counter++}",
                    ["tipo"] = tipo,
                    ["titulo"] = titulo,
                    ["descricao"] = descricao,
                    ["data_hora"] = dataHora,
                    ["usuario"] = log.Usuario,
                    ["status_anterior"] = statusAnterior,
                };
                if (statusNovo.Present) evt["status_novo"] = statusNovo.Value?.DeepClone(); // undefined some do JSON
                evt["duracao_status_anterior"] = duracao;
                evt["metadados"] = metadados;
                return evt;
            }

            var nvStatus = Js.Get(nv, "status");
            var ovStatus = Js.Get(ov, "status");

            if (log.Action is "criacao_ciclo" or "criacao_ciclo_integracao")
            {
                var statusNovo = nvStatus.Value is null ? (Present: true, Value: (JsonNode?)JsonValue.Create("PENDENTE")) : nvStatus;
                events.Add(Event("CRIACAO", "Ciclo criado", $"Ciclo criado com status {Js.Template(true, statusNovo.Value)}", null, statusNovo, null, []));
                markers.Add(new Marker("CRIACAO", ts, true, statusNovo.Value));
                lastStatusTs = ts;
                lastStatus = statusNovo;
                continue;
            }

            if (log.Action == "transicao_status_ciclo")
            {
                events.Add(Event("ALTERACAO_STATUS", "Status alterado", $"{Js.Template(ovStatus.Present, ovStatus.Value)} → {Js.Template(nvStatus.Present, nvStatus.Value)}",
                    Js.OrNull(ovStatus.Present, ovStatus.Value), nvStatus, Dur(),
                    new JsonObject { ["camposAlterados"] = new JsonArray("status"), ["motivo"] = Js.OrNull(Js.Get(nv, "motivo").Present, Js.Get(nv, "motivo").Value) }));
                markers.Add(new Marker("ALTERACAO_STATUS", ts, nvStatus.Present, nvStatus.Value));
                lastStatusTs = ts;
                lastStatus = nvStatus;
                continue;
            }

            if (log.Action == "edicao_ciclo")
            {
                if (Js.Truthy(nvStatus.Present, nvStatus.Value) && !Js.StrictEquals(nvStatus, ovStatus))
                {
                    events.Add(Event("ALTERACAO_STATUS", "Status alterado", $"{Js.Template(ovStatus.Present, ovStatus.Value)} → {Js.Template(nvStatus.Present, nvStatus.Value)}",
                        Js.OrNull(ovStatus.Present, ovStatus.Value), nvStatus, Dur(), new JsonObject { ["camposAlterados"] = new JsonArray("status") }));
                    markers.Add(new Marker("ALTERACAO_STATUS", ts, true, nvStatus.Value));
                    lastStatusTs = ts;
                    lastStatus = nvStatus;
                    continue;
                }

                if (nv.ContainsKey("status_operacional"))
                {
                    var novo = Js.Get(nv, "status_operacional");
                    var anterior = Js.Get(ov, "status_operacional");
                    events.Add(Event("ALTERACAO_STATUS_OPERACIONAL", "Status operacional alterado",
                        Js.Truthy(novo.Present, novo.Value) ? $"→ {Js.Template(novo.Present, novo.Value)}" : "Status operacional removido",
                        Js.OrNull(anterior.Present, anterior.Value), (true, Js.OrNull(novo.Present, novo.Value)), null, []));
                    continue;
                }

                var financeiros = FinancialFields.Where(nv.ContainsKey).ToList();
                if (financeiros.Count > 0)
                {
                    var descricao = string.Join(", ", financeiros.Select(f =>
                    {
                        var value = nv[f];
                        return $"{FinancialLabels[f]}: {(value is null ? "removido" : Js.Template(true, value))}";
                    }));
                    var metadados = new JsonObject();
                    foreach (var f in financeiros) metadados[f] = nv[f]?.DeepClone();
                    events.Add(Event("ALTERACAO_FINANCEIRA", "Dados financeiros atualizados", descricao, null, (true, null), null, metadados));
                    continue;
                }

                var vinculos = VinculoFields.Where(nv.ContainsKey).ToList();
                if (vinculos.Count > 0)
                {
                    events.Add(Event("ALTERACAO_VINCULO", "Vínculos atualizados", string.Join(", ", vinculos.Select(f => VinculoLabels[f])) + " alterado(s)",
                        null, (true, null), null, []));
                    continue;
                }

                if (nv.ContainsKey("monitoramento"))
                {
                    var monitoramento = nv["monitoramento"];
                    events.Add(Event("ALTERACAO_MONITORAMENTO", "Monitoramento alterado", $"→ {Js.Template(true, monitoramento)}", null, (true, null), null,
                        new JsonObject { ["monitoramento"] = monitoramento?.DeepClone() }));
                    continue;
                }

                events.Add(Event("ALTERACAO", "Ciclo atualizado", "Dados do ciclo foram atualizados", null, (true, null), null, []));
                continue;
            }

            if (log.Action == "encerramento_ciclo")
            {
                var final = nvStatus.Value is not null ? nvStatus : ovStatus; // nv.status ?? ov.status
                events.Add(Event("ENCERRAMENTO", "Ciclo encerrado", $"Status final: {Js.Template(final.Present, final.Value)}",
                    Js.OrNull(ovStatus.Present, ovStatus.Value), (true, Js.OrNull(nvStatus.Present, nvStatus.Value)), Dur(), new JsonObject
                    {
                        ["motivo"] = Js.OrNull(Js.Get(nv, "motivo_encerramento").Present, Js.Get(nv, "motivo_encerramento").Value),
                        ["observacao"] = Js.OrNull(Js.Get(nv, "observacao").Present, Js.Get(nv, "observacao").Value),
                        ["nf_devolucao"] = Js.OrNull(Js.Get(nv, "nf_devolucao").Present, Js.Get(nv, "nf_devolucao").Value),
                    }));
                markers.Add(new Marker("ENCERRAMENTO", ts, false, null));
                lastStatusTs = null;
                lastStatus = (false, null);
                continue;
            }

            if (log.Action == "cancelamento_ciclo")
            {
                events.Add(Event("CANCELAMENTO", "Ciclo cancelado", "Ciclo cancelado", Js.OrNull(ovStatus.Present, ovStatus.Value),
                    (true, JsonValue.Create("CANCELADO")), Dur(), []));
                markers.Add(new Marker("CANCELAMENTO", ts, false, null));
                lastStatusTs = null;
                lastStatus = (false, null);
            }
        }
        return events;
    }

    private static JsonObject BuildResumo(List<Marker> markers, CicloResumoRow row, DateTime now, TimeSpan utcOffset)
    {
        var transitions = new List<Transition>();
        (bool Present, JsonNode? Value) curStatus = (false, null);
        DateTime? curFrom = null;
        foreach (var m in markers)
        {
            switch (m.Tipo)
            {
                case "CRIACAO":
                    curStatus = (m.HasStatus, m.Status);
                    curFrom = m.When;
                    break;
                case "ALTERACAO_STATUS":
                    if (Js.Truthy(curStatus.Present, curStatus.Value) && curFrom is { } from) transitions.Add(new Transition(curStatus.Value, from, m.When));
                    curStatus = (m.HasStatus, m.Status);
                    curFrom = m.When;
                    break;
                default: // ENCERRAMENTO, CANCELAMENTO
                    if (Js.Truthy(curStatus.Present, curStatus.Value) && curFrom is { } start) transitions.Add(new Transition(curStatus.Value, start, m.When));
                    curStatus = (false, null);
                    curFrom = null;
                    break;
            }
        }
        if (Js.Truthy(curStatus.Present, curStatus.Value) && curFrom is { } aberto)
            transitions.Add(new Transition(curStatus.Value, aberto, row.Situacao == "ATIVO" ? null : row.DataFim ?? now));

        var porStatus = new JsonArray();
        var periodos = new JsonArray();
        foreach (var t in transitions)
        {
            porStatus.Add(new JsonObject
            {
                ["status"] = t.Status?.DeepClone(),
                ["duracao"] = Calc(t.From, t.To ?? now).ToJson(),
                ["em_aberto"] = t.To is null,
            });
            periodos.Add(new JsonObject
            {
                ["status"] = t.Status?.DeepClone(),
                ["inicio"] = NodeCompat.ToIsoUtc(t.From, utcOffset),
                ["fim"] = t.To is { } to ? NodeCompat.ToIsoUtc(to, utcOffset) : null,
                ["vigente"] = t.To is null,
                ["inicio_formatado"] = FormatBr(t.From, utcOffset),
                ["fim_formatado"] = t.To is { } fim ? FormatBr(fim, utcOffset) : "Vigente",
            });
        }

        return new JsonObject
        {
            ["duracao_total"] = Calc(row.DataInicio, row.DataFim ?? now).ToJson(),
            ["situacao"] = row.Situacao,
            ["duracao_por_status"] = porStatus,
            ["periodos_status"] = periodos,
        };
    }

    /// <summary>calcDuration: dias, horas e minutos inteiros (negativo = 0) e o texto "2 dias 3h 5min".</summary>
    private static Duration Calc(DateTime from, DateTime to)
    {
        var totalMinutes = (long)Math.Floor(Math.Max(0, (to - from).TotalMilliseconds) / 60000);
        var dias = (int)(totalMinutes / 1440);
        var horas = (int)(totalMinutes % 1440 / 60);
        var minutos = (int)(totalMinutes % 60);
        var parts = new List<string>();
        if (dias > 0) parts.Add($"{dias} dia{(dias != 1 ? "s" : "")}");
        if (horas > 0) parts.Add($"{horas}h");
        if (minutos > 0 || parts.Count == 0) parts.Add($"{minutos}min");
        return new Duration(dias, horas, minutos, string.Join(" ", parts));
    }

    /// <summary>formatBR do Node: "dd/MM/aaaa HH:mm" com os componentes UTC.</summary>
    private static string FormatBr(DateTime local, TimeSpan utcOffset) =>
        (local - utcOffset).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
}
