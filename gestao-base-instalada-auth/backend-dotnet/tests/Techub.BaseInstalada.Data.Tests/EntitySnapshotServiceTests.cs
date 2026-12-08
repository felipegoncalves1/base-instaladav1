using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Data.Eventos;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Filiais;
using Techub.BaseInstalada.Domain.Localidades;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Data;

namespace Techub.BaseInstalada.Data.Tests;

/// <summary>
/// Retratos das entidades para os eventos (EntitySnapshotService do Node): chaves e ordem do Node, nomes das junções, datas
/// em ISO UTC e leitura sem filtro de BU nem de excluídos.
/// </summary>
public sealed class EntitySnapshotServiceTests : IAsyncLifetime
{
    private readonly ServiceProvider _services;
    private readonly DateTime _now = new(2026, 11, 26, 10, 0, 0);
    private int _bu, _projeto, _contrato, _modelo, _modeloSemTecnologia, _localidade, _filial, _fabricante;

    public EntitySnapshotServiceTests()
    {
        var database = $"snapshot-tests-{Guid.NewGuid():N}";
        var services = new ServiceCollection();
        services.AddSingleton<IClock>(new FixedClock(_now));
        services.AddScoped<BusinessUnitContext>();
        services.AddScoped<ICurrentBusinessUnit>(sp => sp.GetRequiredService<BusinessUnitContext>());
        services.AddTechubDataInterceptors();
        services.AddDbContext<BaseInstaladaDbContext>((sp, o) => o.UseInMemoryDatabase(database).AddInterceptors(sp.TechubInterceptors()));
        services.AddScoped<EntitySnapshotService>();
        _services = services.BuildServiceProvider();
    }

    private sealed class FixedClock(DateTime now) : IClock
    {
        public DateTime UtcNow => now.AddHours(3);
        public DateTime Now => now;
        public TimeSpan UtcOffset => TimeSpan.FromHours(-3);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await using var scope = _services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<BusinessUnitContext>().RunAsSystemProcess();
        var db = scope.ServiceProvider.GetRequiredService<BaseInstaladaDbContext>();

        var bu = new BusinessUnit { Name = "Unidade Alfa", Code = "BU1" };
        db.BusinessUnits.Add(bu);
        await db.SaveChangesAsync(Ct);
        _bu = bu.Id;

        var projeto = Projeto.Create(_bu, "PRJ-1", "Projeto Um", "Desc", null, new DateTime(2026, 6, 1), null, ProjetoOrigem.Interno);
        projeto.MudarSituacao(ProjetoAcao.Cancelar);
        projeto.Excluir(_now); // excluído logicamente: o retrato continua existindo
        db.Projetos.Add(projeto);
        var cliente = Cliente.Create(_bu, "Cliente SA", null, "11222333000181", "Rua A", null, null);
        db.Clientes.Add(cliente);
        var fabricante = new Fabricante().Preencher(_bu, "Dell", "DL");
        var tipo = new TipoAtivo().Preencher(_bu, "Notebook", null);
        db.AddRange(fabricante, tipo);
        await db.SaveChangesAsync(Ct);

        var contrato = Contrato.Create(_bu, projeto.Id, "CT-1", "ADITIVO", null, null, new DateTime(2026, 12, 31), null);
        var modelo = ModeloAtivo.Create(_bu, fabricante.Id, null, tipo.Id, "Latitude", "PN-1", null, null);
        var semTecnologia = ModeloAtivo.Create(_bu, fabricante.Id, 999, tipo.Id, "Sem tecnologia", null, null, null);
        var localidade = new Localidade { BusinessUnitId = _bu, ClienteId = cliente.Id, Nome = "Matriz", Cidade = "São Paulo", Estado = "SP" };
        var filial = new Filial { BusinessUnitId = _bu, Codigo = "SP01", Nome = "Filial SP", Cnpj = "11222333000181" };
        db.AddRange(contrato, modelo, semTecnologia, localidade, filial);
        await db.SaveChangesAsync(Ct);
        (_projeto, _contrato, _modelo, _modeloSemTecnologia, _localidade, _filial, _fabricante) =
            (projeto.Id, contrato.Id, modelo.Id, semTecnologia.Id, localidade.Id, filial.Id, fabricante.Id);
    }

    public async ValueTask DisposeAsync() => await _services.DisposeAsync();

    /// <summary>Requisição de usuário com outra BU ativa: o retrato não depende dos filtros globais.</summary>
    private async Task<T> InOtherBusinessUnitAsync<T>(Func<EntitySnapshotService, Task<T>> action)
    {
        await using var scope = _services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<BusinessUnitContext>().Activate(_bu + 100);
        return await action(scope.ServiceProvider.GetRequiredService<EntitySnapshotService>());
    }

    [Fact]
    public async Task Projeto_excluido_com_datas_em_ISO_e_a_BU()
    {
        var snapshot = (await InOtherBusinessUnitAsync(s => s.ProjetoAsync(_projeto, Ct)))!;

        Assert.Equal(["projetoId", "projetoCodigo", "projetoNome", "projetoDescricao", "projetoSegmento", "projetoDataInicio", "projetoDataFim",
            "projetoStatus", "businessUnitId", "businessUnitCodigo", "businessUnitNome"], snapshot.Select(p => p.Key));
        Assert.Equal("2026-06-01T03:00:00.000Z", snapshot["projetoDataInicio"]!.GetValue<string>());
        Assert.Null(snapshot["projetoDataFim"]);
        Assert.Equal("CANCELADO", snapshot["projetoStatus"]!.GetValue<string>());
        Assert.Equal("BU1", snapshot["businessUnitCodigo"]!.GetValue<string>());
    }

    [Fact]
    public async Task Contrato_com_o_projeto()
    {
        var snapshot = (await InOtherBusinessUnitAsync(s => s.ContratoAsync(_contrato, Ct)))!;

        Assert.Equal(["contratoId", "contratoNumero", "contratoTipo", "contratoDescricao", "contratoDataInicio", "contratoDataFim", "contratoStatus",
            "projetoId", "projetoNome", "projetoCodigo", "contratoPaiId", "numeroContratoPai", "businessUnitId", "businessUnitCodigo", "businessUnitNome"],
            snapshot.Select(p => p.Key)); // bloco B11 (ABI-13): o Contrato pai (nulo no Contrato)
        Assert.Equal((true, true), (snapshot["contratoPaiId"] is null, snapshot["numeroContratoPai"] is null));
        Assert.Equal("2026-12-31T03:00:00.000Z", snapshot["contratoDataFim"]!.GetValue<string>());
        Assert.Equal("PRJ-1", snapshot["projetoCodigo"]!.GetValue<string>());
    }

    [Fact]
    public async Task Modelo_com_fabricante_tipo_e_tecnologia_inexistente_nula()
    {
        var modelo = (await InOtherBusinessUnitAsync(s => s.ModeloAtivoAsync(_modelo, Ct)))!;
        Assert.Equal(["modeloAtivoId", "modeloAtivoNome", "modeloAtivoPartNumber", "modeloAtivoCodigoTerceiros", "modeloAtivoDescricao",
            "modeloAtivoStatus", "fabricanteId", "fabricanteNome", "tecnologiaId", "tecnologiaNome", "tipoAtivoId", "tipoAtivoNome",
            "businessUnitId", "businessUnitCodigo", "businessUnitNome"], modelo.Select(p => p.Key));
        Assert.Equal("Dell", modelo["fabricanteNome"]!.GetValue<string>());

        var semTecnologia = (await InOtherBusinessUnitAsync(s => s.ModeloAtivoAsync(_modeloSemTecnologia, Ct)))!;
        Assert.Null(semTecnologia["tecnologiaId"]); // left join sem par: o id vem do lado da tecnologia (null), como no Node
        Assert.Null(semTecnologia["tecnologiaNome"]);
    }

    [Fact]
    public async Task Cliente_com_o_endereco_em_campos_e_a_origem()
    {
        int id;
        await using (var scope = _services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<BusinessUnitContext>().RunAsSystemProcess();
            var db = scope.ServiceProvider.GetRequiredService<BaseInstaladaDbContext>();
            var loja = Cliente.Create(_bu, "Loja SA", "Filial Centro", "11222333000181", "Rua das Flores", "000244/04", null);
            (loja.Numero, loja.Complemento, loja.Bairro, loja.Cidade, loja.Uf, loja.Cep) = ("100", "Sala 2", "Centro", "Campinas", "SP", "13010-000");
            db.Clientes.Add(loja);
            await db.SaveChangesAsync(Ct);
            id = loja.Id;
        }

        // Bloco B06 (CLI-01): o evento do Cliente leva o endereço em campos, e não numa linha só.
        var cliente = (await InOtherBusinessUnitAsync(s => s.ClienteAsync(id, Ct)))!;
        Assert.Equal(["clienteId", "clienteRazaoSocial", "clienteNomeFantasia", "clienteCnpj", "clienteLogradouro", "clienteNumero", "clienteComplemento",
            "clienteBairro", "clienteCidade", "clienteUf", "clienteCep", "clienteCodigoTerceiros", "clienteStatus", "clienteOrigem", "businessUnitId",
            "businessUnitCodigo", "businessUnitNome"], cliente.Select(p => p.Key));
        Assert.Equal(("Rua das Flores", "100", "13010-000", "INTERNO"), (cliente["clienteLogradouro"]!.GetValue<string>(),
            cliente["clienteNumero"]!.GetValue<string>(), cliente["clienteCep"]!.GetValue<string>(), cliente["clienteOrigem"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Cadastros_simples_localidade_e_filial()
    {
        var fabricante = (await InOtherBusinessUnitAsync(s => s.FabricanteAsync(_fabricante, Ct)))!;
        Assert.Equal(["fabricanteId", "fabricanteNome", "fabricanteCodigoTerceiros", "fabricanteStatus", "businessUnitId", "businessUnitCodigo",
            "businessUnitNome"], fabricante.Select(p => p.Key));

        var localidade = (await InOtherBusinessUnitAsync(s => s.LocalidadeAsync(_localidade, Ct)))!;
        Assert.Equal(22, localidade.Count);
        Assert.Equal("Cliente SA", localidade["clienteNome"]!.GetValue<string>());
        Assert.Equal("UNIDADE", localidade["localidadeTipo"]!.GetValue<string>());

        var filial = (await InOtherBusinessUnitAsync(s => s.FilialAsync(_filial, Ct)))!;
        Assert.Equal(["filialId", "filialCodigo", "filialNome", "filialCodigoTerceiros", "filialCnpj", "filialInscricaoEstadual", "filialCidade",
            "filialEstado", "filialStatus", "businessUnitId", "businessUnitCodigo", "businessUnitNome"], filial.Select(p => p.Key));

        Assert.Null(await InOtherBusinessUnitAsync(s => s.TecnologiaAsync(12345, Ct)));
    }

    /// <summary>Ativo (ATIVO/excluído) com ciclos: um ATIVO antigo, um ATIVO excluído e um ATIVO recente.</summary>
    private async Task<(int Ativo, int CicloAtual)> SeedAtivoComCiclosAsync()
    {
        await using var scope = _services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<BusinessUnitContext>().RunAsSystemProcess();
        var db = scope.ServiceProvider.GetRequiredService<BaseInstaladaDbContext>();
        var ativo = new Ativo { BusinessUnitId = _bu, Descricao = "Notebook", NumeroSerie = "SN-1", CodigoTerceiros = "EXT" };
        ativo.AplicarModelo(_modelo, _fabricante, null, (await db.TiposAtivo.FirstAsync(Ct)).Id);
        ativo.Baixar(); // Baixado (bloco B10: a baixa não exclui mais) — e excluído logicamente: o retrato continua existindo
        ativo.DeletedAt = _now;
        db.Ativos.Add(ativo);
        await db.SaveChangesAsync(Ct);

        BaseInstaladaCiclo Ciclo(string codigo) => new()
        {
            BusinessUnitId = _bu, CicloCodigo = codigo, AtivoId = ativo.Id, ContratoId = _contrato, LocalidadeId = _localidade, FilialSaidaId = _filial,
            DataInicio = new DateTime(2026, 6, 1), DataNfSaida = new DateTime(2026, 6, 2, 14, 30, 0), Monitoramento = true, TrocaTecnica = false,
            ValorAmortizacao = 1500.5m, ParcelaTotal = 12,
        };
        var antigo = Ciclo("BI-1");
        var excluido = Ciclo("BI-2");
        excluido.DeletedAt = _now;
        db.BaseInstaladaCiclos.AddRange(antigo, excluido);
        await db.SaveChangesAsync(Ct);
        var atual = Ciclo("BI-3");
        db.BaseInstaladaCiclos.Add(atual);
        await db.SaveChangesAsync(Ct);
        return (ativo.Id, atual.Id);
    }

    [Fact]
    public async Task Ativo_com_ciclo_atual_no_formato_do_mysql2()
    {
        var (ativoId, cicloAtual) = await SeedAtivoComCiclosAsync();

        var semCiclo = (await InOtherBusinessUnitAsync(s => s.AtivoAsync(ativoId, cancellationToken: Ct)))!;
        Assert.Equal(["ativoId", "ativoDescricao", "ativoCodigoTerceiros", "ativoNumeroSerie", "ativoNumeroSerieLogico", "ativoPatrimonio",
            "ativoStatus", "escopoContratadoItemId", "integrationImportId", "origemIntegracao", "fabricanteId", "fabricanteNome", "tecnologiaId",
            "tecnologiaNome", "modeloAtivoId", "modeloAtivoNome", "modeloAtivoPartNumber", "modeloAtivoCodigoTerceiros", "tipoAtivoId",
            "tipoAtivoNome", "businessUnitId", "businessUnitCodigo", "businessUnitNome"], semCiclo.Select(p => p.Key));
        Assert.Equal("BAIXADO", semCiclo["ativoStatus"]!.GetValue<string>());
        Assert.Equal("Dell", semCiclo["fabricanteNome"]!.GetValue<string>());
        Assert.Null(semCiclo["tecnologiaId"]);

        var comCiclo = (await InOtherBusinessUnitAsync(s => s.AtivoAsync(ativoId, includeCicloAtual: true, Ct)))!;
        Assert.Equal("cicloAtual", comCiclo.Last().Key);
        var ciclo = comCiclo["cicloAtual"]!.AsObject();
        Assert.Equal(cicloAtual, ciclo["cicloId"]!.GetValue<int>()); // o ATIVO de maior id, ignorando o excluído
        Assert.Equal(71, ciclo.Count); // as colunas do getCicloSnapshot do Node, com a loja no lugar da Localidade (AJ-BI-01: 10 chaves → 9)
        Assert.False(ciclo.ContainsKey("ativo"));
        Assert.Equal(1, ciclo["monitoramento"]!.GetValue<int>()); // tinyint como 0/1
        Assert.Equal(0, ciclo["trocaTecnica"]!.GetValue<int>());
        Assert.Equal("1500.50", ciclo["valorAmortizacao"]!.GetValue<string>()); // DECIMAL como texto
        Assert.Null(ciclo["saldoResidual"]);
        Assert.Equal(12, ciclo["parcelaTotal"]!.GetValue<int>());
        Assert.Equal("2026-06-01T03:00:00.000Z", ciclo["dataInicio"]!.GetValue<string>());
        Assert.Equal("2026-06-02T17:30:00.000Z", ciclo["dataNfSaida"]!.GetValue<string>());
        Assert.Equal("2026-12-31T03:00:00.000Z", ciclo["contratoDataFim"]!.GetValue<string>());
        Assert.False(ciclo.ContainsKey("localidadeId"));
        Assert.True(ciclo.ContainsKey("lojaCodigoTerceiros")); // a loja (o cliente do ciclo) no lugar da Localidade — este ciclo não tem loja
        Assert.Null(ciclo["lojaLogradouro"]);
        Assert.Equal("Filial SP", ciclo["filialSaidaNome"]!.GetValue<string>());
        Assert.Equal("BU1", ciclo["businessUnitCodigo"]!.GetValue<string>());
    }

    [Fact]
    public async Task Ciclo_com_o_ativo_sem_ciclo_atual()
    {
        var (ativoId, cicloAtual) = await SeedAtivoComCiclosAsync();

        var ciclo = (await InOtherBusinessUnitAsync(s => s.CicloAsync(cicloAtual, cancellationToken: Ct)))!;

        var keys = ciclo.Select(p => p.Key).ToList();
        Assert.Equal(["cicloId", "cicloCodigo", "cicloStatus", "cicloStatusOperacional", "cicloSituacao", "monitoramento", "motivoMonitoramento",
            "ativoId", "clienteId", "clienteNome", "projetoId", "projetoNome", "projetoCodigo", "contratoId", "contratoNumero", "contratoTipo",
            "contratoDataInicio", "contratoDataFim"], keys.Take(18));
        Assert.Equal(["escopoContratadoItemId", "integrationImportId", "origemIntegracao", "businessUnitId", "businessUnitCodigo", "businessUnitNome",
            "ativo"], keys.TakeLast(7));
        var ativo = ciclo["ativo"]!.AsObject();
        Assert.Equal(ativoId, ativo["ativoId"]!.GetValue<int>());
        Assert.False(ativo.ContainsKey("cicloAtual"));
        Assert.Null(await InOtherBusinessUnitAsync(s => s.CicloAsync(98765, cancellationToken: Ct)));
    }
}
