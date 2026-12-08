using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Filiais;
using Techub.BaseInstalada.Domain.Localidades;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>Cadastros que os testes de ciclo usam (BU 1, salvo indicação).</summary>
public sealed record CicloSeed(SeedData Base, int Cliente, int ClienteB, int ClienteInativo, int Localidade, int LocalidadeExcluida, int LocalidadeOutroCliente,
    int Filial, int FilialInativa, int Ativo1, int Ativo2, int Ativo3, int AtivoInativo, int ContratoOutroProjeto);

/// <summary>Dados de referência dos testes de ciclo (Base Instalada).</summary>
public static class CicloTestData
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Banco novo; Administrador com todas as ações de <c>base_instalada</c>; clientes (lojas com Código de Terceiros), Vínculos de Cliente (AJ-BI-01:
    /// Cliente Alfa e cliente beta com o Projeto Ativo, sem Contrato, desde 2020 — no lugar das ligações antigas), localidades (só dado legado),
    /// filiais e ativos.
    /// </summary>
    public static async Task<CicloSeed> SeedAsync(ApiFactory factory)
    {
        var seed = await factory.ResetAsync();
        await factory.GrantAdminAsync("base_instalada");
        return await factory.WithDbAsync(async db =>
        {
            var fabricante = new Fabricante().Preencher(seed.Bu1, "Dell", null);
            var tipo = new TipoAtivo().Preencher(seed.Bu1, "Notebook", null);
            db.AddRange(fabricante, tipo);
            var cliente = Cliente.Create(seed.Bu1, "Cliente Alfa", "Sede Alfa", "11222333000181", "Rua A", "000100/01", null);
            cliente.Cidade = "Campinas";
            cliente.Uf = "SP";
            var clienteB = Cliente.Create(seed.Bu1, "cliente beta", null, "22333444000172", "Rua B", "000200/01", null);
            var clienteInativo = Cliente.Create(seed.Bu1, "Cliente Inativo", null, "33444555000163", "Rua C", null, null);
            clienteInativo.Status = "INATIVO";
            db.Clientes.AddRange(cliente, clienteB, clienteInativo);
            await db.SaveChangesAsync(Ct);

            var modelo = ModeloAtivo.Create(seed.Bu1, fabricante.Id, null, tipo.Id, "Latitude", null, null, null);
            db.ModelosAtivo.Add(modelo);
            var contratoOutroProjeto = new Domain.Contratos.Contrato { BusinessUnitId = seed.Bu1, ProjetoId = seed.ProjetoInativo, NumeroContrato = "CT-OUTRO" };
            db.Contratos.Add(contratoOutroProjeto);
            db.VinculosClientes.AddRange(
                VinculoCliente.Create(seed.Bu1, cliente.Id, seed.ProjetoAtivo, null, new DateTime(2020, 1, 1), null),
                VinculoCliente.Create(seed.Bu1, clienteB.Id, seed.ProjetoAtivo, null, new DateTime(2020, 1, 1), null));
            var localidade = new Localidade { BusinessUnitId = seed.Bu1, ClienteId = cliente.Id, Nome = "Sede", CodigoLocalidade = "L1", Cidade = "Campinas", Estado = "SP" };
            var excluida = new Localidade { BusinessUnitId = seed.Bu1, ClienteId = cliente.Id, Nome = "Antiga", DeletedAt = new DateTime(2026, 1, 1) };
            var outroCliente = new Localidade { BusinessUnitId = seed.Bu1, ClienteId = clienteB.Id, Nome = "Filial Beta" };
            var filial = new Filial { BusinessUnitId = seed.Bu1, Codigo = "SP01", Nome = "São Paulo" };
            var filialInativa = new Filial { BusinessUnitId = seed.Bu1, Codigo = "RJ01", Nome = "Rio", Status = "INATIVO" };
            db.AddRange(localidade, excluida, outroCliente, filial, filialInativa);
            await db.SaveChangesAsync(Ct);

            Ativo NovoAtivo(string descricao, string serie, string? patrimonio = null, string status = "ATIVO")
            {
                var ativo = new Ativo { BusinessUnitId = seed.Bu1, Descricao = descricao, NumeroSerie = serie, Patrimonio = patrimonio, Status = status };
                ativo.AplicarModelo(modelo.Id, fabricante.Id, null, tipo.Id);
                return ativo;
            }
            var a1 = NovoAtivo("Notebook 1", "SN-1", "PAT-1");
            var a2 = NovoAtivo("Notebook 2", "SN-2");
            var a3 = NovoAtivo("Monitor", "SN-3");
            var inativo = NovoAtivo("Quebrado", "SN-9", status: "BAIXADO"); // ABI-12: o Ativo que não está Ativo é o Baixado
            db.Ativos.AddRange(a1, a2, a3, inativo);
            await db.SaveChangesAsync(Ct);
            return new CicloSeed(seed, cliente.Id, clienteB.Id, clienteInativo.Id, localidade.Id, excluida.Id, outroCliente.Id, filial.Id, filialInativa.Id,
                a1.Id, a2.Id, a3.Id, inativo.Id, contratoOutroProjeto.Id);
        });
    }

    /// <summary>Ciclo gravado direto no banco (situação ATIVO, status PENDENTE, monitoramento "SIM" por padrão).</summary>
    public static Task<int> AddCicloAsync(ApiFactory factory, int businessUnitId, string codigo, int ativoId, Action<BaseInstaladaCiclo>? configure = null) =>
        factory.WithDbAsync(async db =>
        {
            var ciclo = new BaseInstaladaCiclo
            {
                BusinessUnitId = businessUnitId, CicloCodigo = codigo, AtivoId = ativoId, DataInicio = new DateTime(2026, 6, 1), Monitoramento = true,
            };
            configure?.Invoke(ciclo);
            db.BaseInstaladaCiclos.Add(ciclo);
            await db.SaveChangesAsync(Ct);
            return ciclo.Id;
        });

    /// <summary>Registro na trilha do ciclo.</summary>
    public static Task<int> AddAuditAsync(ApiFactory factory, int cicloId, string action, DateTime createdAt, object? oldValues = null, object? newValues = null,
        int? actorUserId = null, string result = "SUCCESS") =>
        factory.WithDbAsync(async db =>
        {
            var log = new AuditLog
            {
                Action = action, Entity = "base_instalada_ciclos", RecordId = cicloId, Result = result, ActorUserId = actorUserId, CreatedAt = createdAt,
                OldValues = oldValues is null ? null : System.Text.Json.JsonSerializer.Serialize(oldValues),
                NewValues = newValues is null ? null : System.Text.Json.JsonSerializer.Serialize(newValues),
            };
            db.AuditLogs.Add(log);
            await db.SaveChangesAsync(Ct);
            return log.Id;
        });

    public static Task<BaseInstaladaCiclo> CicloAsync(ApiFactory factory, int id) =>
        factory.WithDbAsync(db => db.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.Id == id, Ct));

    /// <summary>Eventos de domínio gravados (tipo, ciclo e o <c>data</c>).</summary>
    public static Task<List<(string Type, int? CicloId, JsonNode Data)>> EventsAsync(ApiFactory factory) =>
        factory.WithDbAsync(async db => (await db.DomainEvents.OrderBy(e => e.Id).ToListAsync(Ct))
            .Select(e => (e.EventType, e.CicloId, JsonNode.Parse(e.PayloadJson)!["data"]!)).ToList());

    /// <summary>Registros da trilha do ciclo (ação, resultado, antes, depois), em ordem.</summary>
    public static Task<List<AuditLog>> AuditAsync(ApiFactory factory, string? entity = "base_instalada_ciclos") =>
        factory.WithDbAsync(db => db.AuditLogs.Where(a => entity == null || a.Entity == entity).OrderBy(a => a.Id).ToListAsync(Ct));
}
