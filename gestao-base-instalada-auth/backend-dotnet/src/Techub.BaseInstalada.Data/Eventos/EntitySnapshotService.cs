using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Data.Eventos;

/// <summary>
/// Retratos das entidades para os eventos de domínio (EntitySnapshotService do Node). Como lá, o registro e as junções são
/// lidos sem filtro de BU nem de excluídos (<c>IgnoreQueryFilters()</c>): o retrato descreve o registro como ele está, mesmo
/// excluído logicamente. As chaves e a ordem são as dos <c>select ... as</c> do Node; datas em ISO UTC.
/// </summary>
public sealed class EntitySnapshotService(BaseInstaladaDbContext context, IClock clock) : IEntitySnapshotService
{
    private IQueryable<BusinessUnit> BusinessUnits => context.BusinessUnits.IgnoreQueryFilters().AsNoTracking();

    public async Task<JsonObject?> AtivoAsync(int ativoId, bool includeCicloAtual = false, CancellationToken cancellationToken = default)
    {
        var row = await (from a in context.Ativos.IgnoreQueryFilters().AsNoTracking()
                         where a.Id == ativoId
                         join f in context.Fabricantes.IgnoreQueryFilters() on a.FabricanteId equals (int?)f.Id into fs
                         from f in fs.DefaultIfEmpty()
                         join t in context.Tecnologias.IgnoreQueryFilters() on a.TecnologiaId equals (int?)t.Id into ts
                         from t in ts.DefaultIfEmpty()
                         join m in context.ModelosAtivo.IgnoreQueryFilters() on a.ModeloId equals (int?)m.Id into ms
                         from m in ms.DefaultIfEmpty()
                         join ta in context.TiposAtivo.IgnoreQueryFilters() on a.TipoAtivoId equals (int?)ta.Id into tas
                         from ta in tas.DefaultIfEmpty()
                         join bu in BusinessUnits on a.BusinessUnitId equals bu.Id into bus
                         from bu in bus.DefaultIfEmpty()
                         select new
                         {
                             a,
                             FabricanteId = f == null ? (int?)null : f.Id,
                             FabricanteNome = f == null ? null : f.Nome,
                             TecnologiaId = t == null ? (int?)null : t.Id,
                             TecnologiaNome = t == null ? null : t.Nome,
                             ModeloId = m == null ? (int?)null : m.Id,
                             ModeloNome = m == null ? null : m.Nome,
                             ModeloPartNumber = m == null ? null : m.PartNumber,
                             ModeloCodigoTerceiros = m == null ? null : m.CodigoTerceiros,
                             TipoAtivoId = ta == null ? (int?)null : ta.Id,
                             TipoAtivoNome = ta == null ? null : ta.Nome,
                             BuCode = bu == null ? null : bu.Code,
                             BuName = bu == null ? null : bu.Name,
                         })
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null) return null;
        var e = row.a;
        var snapshot = WithBusinessUnit(new JsonObject
        {
            ["ativoId"] = e.Id,
            ["ativoDescricao"] = e.Descricao,
            ["ativoCodigoTerceiros"] = e.CodigoTerceiros,
            ["ativoNumeroSerie"] = e.NumeroSerie,
            ["ativoNumeroSerieLogico"] = e.NumeroSerieLogico,
            ["ativoPatrimonio"] = e.Patrimonio,
            ["ativoStatus"] = e.Status,
            ["escopoContratadoItemId"] = e.EscopoContratadoItemId,
            ["integrationImportId"] = e.IntegrationImportId,
            ["origemIntegracao"] = e.OrigemIntegracao,
            ["fabricanteId"] = row.FabricanteId,
            ["fabricanteNome"] = row.FabricanteNome,
            ["tecnologiaId"] = row.TecnologiaId,
            ["tecnologiaNome"] = row.TecnologiaNome,
            ["modeloAtivoId"] = row.ModeloId,
            ["modeloAtivoNome"] = row.ModeloNome,
            ["modeloAtivoPartNumber"] = row.ModeloPartNumber,
            ["modeloAtivoCodigoTerceiros"] = row.ModeloCodigoTerceiros,
            ["tipoAtivoId"] = row.TipoAtivoId,
            ["tipoAtivoNome"] = row.TipoAtivoNome,
        }, e.BusinessUnitId, row.BuCode, row.BuName);
        if (!includeCicloAtual) return snapshot;

        // O ciclo ATIVO atual do ativo (o mais recente pelo id), sem filtro de BU, como o Node.
        var cicloAtualId = await context.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.AtivoId == ativoId && c.Situacao == "ATIVO" && c.DeletedAt == null)
            .OrderByDescending(c => c.Id).Select(c => (int?)c.Id).FirstOrDefaultAsync(cancellationToken);
        snapshot["cicloAtual"] = cicloAtualId is { } cicloId ? await CicloAsync(cicloId, includeAtivo: false, cancellationToken) : null;
        return snapshot;
    }

    public async Task<JsonObject?> CicloAsync(int cicloId, bool includeAtivo = true, CancellationToken cancellationToken = default)
    {
        var row = await (from c in context.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking()
                         where c.Id == cicloId
                         join cl in context.Clientes.IgnoreQueryFilters() on c.ClienteId equals (int?)cl.Id into cls
                         from cl in cls.DefaultIfEmpty()
                         join p in context.Projetos.IgnoreQueryFilters() on c.ProjetoId equals (int?)p.Id into ps
                         from p in ps.DefaultIfEmpty()
                         join co in context.Contratos.IgnoreQueryFilters() on c.ContratoId equals (int?)co.Id into cos
                         from co in cos.DefaultIfEmpty()
                         join fi in context.Filiais.IgnoreQueryFilters() on c.FilialSaidaId equals (int?)fi.Id into fis
                         from fi in fis.DefaultIfEmpty()
                         join bu in BusinessUnits on c.BusinessUnitId equals bu.Id into bus
                         from bu in bus.DefaultIfEmpty()
                         select new
                         {
                             c,
                             ClienteNome = cl == null ? null : cl.RazaoSocial,
                             ProjetoNome = p == null ? null : p.NomeProjeto,
                             ProjetoCodigo = p == null ? null : p.CodigoProjeto,
                             ContratoNumero = co == null ? null : co.NumeroContrato,
                             ContratoTipo = co == null ? null : co.Tipo,
                             ContratoDataInicio = co == null ? null : co.DataInicio,
                             ContratoDataFim = co == null ? null : co.DataFim,
                             Loja = cl,
                             FilialSaidaNome = fi == null ? null : fi.Nome,
                             BuCode = bu == null ? null : bu.Code,
                             BuName = bu == null ? null : bu.Name,
                         })
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null) return null;
        var e = row.c;
        var l = row.Loja;
        var snapshot = WithBusinessUnit(new JsonObject
        {
            ["cicloId"] = e.Id,
            ["cicloCodigo"] = e.CicloCodigo,
            ["cicloStatus"] = e.Status,
            ["cicloStatusOperacional"] = e.StatusOperacional,
            ["cicloSituacao"] = e.Situacao,
            ["monitoramento"] = TinyInt(e.Monitoramento),
            ["motivoMonitoramento"] = e.MotivoMonitoramento,
            ["ativoId"] = e.AtivoId,
            ["clienteId"] = e.ClienteId,
            ["clienteNome"] = row.ClienteNome,
            ["projetoId"] = e.ProjetoId,
            ["projetoNome"] = row.ProjetoNome,
            ["projetoCodigo"] = row.ProjetoCodigo,
            ["contratoId"] = e.ContratoId,
            ["contratoNumero"] = row.ContratoNumero,
            ["contratoTipo"] = row.ContratoTipo,
            ["contratoDataInicio"] = Iso(row.ContratoDataInicio),
            ["contratoDataFim"] = Iso(row.ContratoDataFim),
            // AJ-BI-01 (bloco B08): a loja (Cliente) no lugar da Localidade.
            ["lojaNomeFantasia"] = l?.NomeFantasia,
            ["lojaCodigoTerceiros"] = l?.CodigoTerceiros,
            ["lojaLogradouro"] = l?.Endereco,
            ["lojaNumero"] = l?.Numero,
            ["lojaComplemento"] = l?.Complemento,
            ["lojaBairro"] = l?.Bairro,
            ["lojaCidade"] = l?.Cidade,
            ["lojaUf"] = l?.Uf,
            ["lojaCep"] = l?.Cep,
            ["idPricing"] = e.IdPricing,
            ["numeroSerialLogico"] = e.NumeroSerialLogico,
            ["filialSaidaId"] = e.FilialSaidaId,
            ["filialSaidaNome"] = row.FilialSaidaNome,
            ["nfSaida"] = e.NfSaida,
            ["nfSaidaSerie"] = e.NfSaidaSerie,
            ["dataNfSaida"] = Iso(e.DataNfSaida),
            ["chaveAcessoNfSaida"] = e.ChaveAcessoNfSaida,
            ["observacaoFiscal"] = e.ObservacaoFiscal,
            ["xmlNf"] = e.XmlNf,
            ["nfDevolucao"] = e.NfDevolucao,
            ["nfDevolucaoNumero"] = e.NfDevolucaoNumero,
            ["nfDevolucaoSerie"] = e.NfDevolucaoSerie,
            ["nfDevolucaoDataEmissao"] = Iso(e.NfDevolucaoDataEmissao),
            ["nfDevolucaoChaveAcesso"] = e.NfDevolucaoChaveAcesso,
            ["nfDevolucaoXml"] = e.NfDevolucaoXml,
            ["nfDevolucaoFilialEntradaId"] = e.NfDevolucaoFilialEntradaId,
            ["nfDevolucaoObservacao"] = e.NfDevolucaoObservacao,
            ["trocaTecnica"] = TinyInt(e.TrocaTecnica),
            ["cicloSubstitutoId"] = e.CicloSubstitutoId,
            ["observacao"] = e.Observacao,
            ["localizacao"] = e.Localizacao,
            ["valorAmortizacao"] = DecimalText(e.ValorAmortizacao),
            ["parcelaTotal"] = e.ParcelaTotal,
            ["parcelaAtual"] = e.ParcelaAtual,
            ["saldoResidual"] = DecimalText(e.SaldoResidual),
            ["dataInicio"] = Iso(e.DataInicio),
            ["dataFim"] = Iso(e.DataFim),
            ["dataAtivacao"] = Iso(e.DataAtivacao),
            ["dataPrevistaImplantacao"] = Iso(e.DataPrevistaImplantacao),
            ["dataSolicitacaoDevolucao"] = Iso(e.DataSolicitacaoDevolucao),
            ["dataDevolucao"] = Iso(e.DataDevolucao),
            ["dataCancelamento"] = Iso(e.DataCancelamento),
            ["dataEncerramento"] = Iso(e.DataEncerramento),
            ["motivoDevolucao"] = e.MotivoDevolucao,
            ["motivoCancelamento"] = e.MotivoCancelamento,
            ["motivoEncerramento"] = e.MotivoEncerramento,
            ["justificativaTransicao"] = e.JustificativaTransicao,
            ["escopoContratadoItemId"] = e.EscopoContratadoItemId,
            ["integrationImportId"] = e.IntegrationImportId,
            ["origemIntegracao"] = e.OrigemIntegracao,
        }, e.BusinessUnitId, row.BuCode, row.BuName);
        if (!includeAtivo) return snapshot;

        snapshot["ativo"] = await AtivoAsync(e.AtivoId, includeCicloAtual: false, cancellationToken);
        return snapshot;
    }

    /// <summary>tinyint(1) como o mysql2 entrega: 0/1 (ADR-014).</summary>
    private static int TinyInt(bool value) => value ? 1 : 0;

    /// <summary>DECIMAL(14,2) como o mysql2 entrega (sem <c>decimalNumbers</c>): texto com 2 casas, "1500.00" (ADR-014).</summary>
    private static string? DecimalText(decimal? value) => value?.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);

    public async Task<JsonObject?> ClienteAsync(int clienteId, CancellationToken cancellationToken = default)
    {
        var row = await (from c in context.Clientes.IgnoreQueryFilters().AsNoTracking()
                         where c.Id == clienteId
                         join bu in BusinessUnits on c.BusinessUnitId equals bu.Id into bus
                         from bu in bus.DefaultIfEmpty()
                         select new { c, BuCode = bu == null ? null : bu.Code, BuName = bu == null ? null : bu.Name })
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null) return null;
        var e = row.c;
        return WithBusinessUnit(new JsonObject
        {
            ["clienteId"] = e.Id,
            ["clienteRazaoSocial"] = e.RazaoSocial,
            ["clienteNomeFantasia"] = e.NomeFantasia,
            ["clienteCnpj"] = e.Cnpj,
            // Bloco B06 (CLI-01): o endereço em campos, e não numa linha só.
            ["clienteLogradouro"] = e.Endereco,
            ["clienteNumero"] = e.Numero,
            ["clienteComplemento"] = e.Complemento,
            ["clienteBairro"] = e.Bairro,
            ["clienteCidade"] = e.Cidade,
            ["clienteUf"] = e.Uf,
            ["clienteCep"] = e.Cep,
            ["clienteCodigoTerceiros"] = e.CodigoTerceiros,
            ["clienteStatus"] = e.Status,
            ["clienteOrigem"] = e.Origem,
        }, e.BusinessUnitId, row.BuCode, row.BuName);
    }

    public async Task<JsonObject?> ProjetoAsync(int projetoId, CancellationToken cancellationToken = default)
    {
        var row = await (from p in context.Projetos.IgnoreQueryFilters().AsNoTracking()
                         where p.Id == projetoId
                         join bu in BusinessUnits on p.BusinessUnitId equals bu.Id into bus
                         from bu in bus.DefaultIfEmpty()
                         select new { p, BuCode = bu == null ? null : bu.Code, BuName = bu == null ? null : bu.Name })
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null) return null;
        var e = row.p;
        return WithBusinessUnit(new JsonObject
        {
            ["projetoId"] = e.Id,
            ["projetoCodigo"] = e.CodigoProjeto,
            ["projetoNome"] = e.NomeProjeto,
            ["projetoDescricao"] = e.Descricao,
            ["projetoSegmento"] = e.Segmento,
            ["projetoDataInicio"] = Iso(e.DataInicio),
            ["projetoDataFim"] = Iso(e.DataFim),
            ["projetoStatus"] = e.Status,
        }, e.BusinessUnitId, row.BuCode, row.BuName);
    }

    public async Task<JsonObject?> ContratoAsync(int contratoId, CancellationToken cancellationToken = default)
    {
        var row = await (from co in context.Contratos.IgnoreQueryFilters().AsNoTracking()
                         where co.Id == contratoId
                         join p in context.Projetos.IgnoreQueryFilters() on co.ProjetoId equals p.Id into ps
                         from p in ps.DefaultIfEmpty()
                         join bu in BusinessUnits on co.BusinessUnitId equals bu.Id into bus
                         from bu in bus.DefaultIfEmpty()
                         join pai in context.Contratos.IgnoreQueryFilters() on co.ContratoPaiId equals (int?)pai.Id into pais
                         from pai in pais.DefaultIfEmpty()
                         select new
                         {
                             co,
                             NumeroContratoPai = pai == null ? null : pai.NumeroContrato,
                             ProjetoNome = p == null ? null : p.NomeProjeto,
                             ProjetoCodigo = p == null ? null : p.CodigoProjeto,
                             BuCode = bu == null ? null : bu.Code,
                             BuName = bu == null ? null : bu.Name,
                         })
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null) return null;
        var e = row.co;
        return WithBusinessUnit(new JsonObject
        {
            ["contratoId"] = e.Id,
            ["contratoNumero"] = e.NumeroContrato,
            ["contratoTipo"] = e.Tipo,
            ["contratoDescricao"] = e.Descricao,
            ["contratoDataInicio"] = Iso(e.DataInicio),
            ["contratoDataFim"] = Iso(e.DataFim),
            ["contratoStatus"] = e.Status,
            ["projetoId"] = e.ProjetoId,
            ["projetoNome"] = row.ProjetoNome,
            ["projetoCodigo"] = row.ProjetoCodigo,
            // Bloco B11 (ABI-13): os eventos do contrato levam o Contrato pai quando o contrato é Aditivo.
            ["contratoPaiId"] = e.ContratoPaiId,
            ["numeroContratoPai"] = row.NumeroContratoPai,
        }, e.BusinessUnitId, row.BuCode, row.BuName);
    }

    public async Task<JsonObject?> LocalidadeAsync(int localidadeId, CancellationToken cancellationToken = default)
    {
        var row = await (from l in context.Localidades.IgnoreQueryFilters().AsNoTracking()
                         where l.Id == localidadeId
                         join cl in context.Clientes.IgnoreQueryFilters() on l.ClienteId equals cl.Id into cls
                         from cl in cls.DefaultIfEmpty()
                         join bu in BusinessUnits on l.BusinessUnitId equals bu.Id into bus
                         from bu in bus.DefaultIfEmpty()
                         select new
                         {
                             l,
                             ClienteNome = cl == null ? null : cl.RazaoSocial,
                             BuCode = bu == null ? null : bu.Code,
                             BuName = bu == null ? null : bu.Name,
                         })
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null) return null;
        var e = row.l;
        return WithBusinessUnit(new JsonObject
        {
            ["localidadeId"] = e.Id,
            ["localidadeCodigo"] = e.CodigoLocalidade,
            ["localidadeNome"] = e.Nome,
            ["localidadeTipo"] = e.TipoLocalidade,
            ["localidadeCnpjUnidade"] = e.CnpjUnidade,
            ["localidadeEndereco"] = e.Endereco,
            ["localidadeNumero"] = e.Numero,
            ["localidadeComplemento"] = e.Complemento,
            ["localidadeBairro"] = e.Bairro,
            ["localidadeCidade"] = e.Cidade,
            ["localidadeEstado"] = e.Estado,
            ["localidadeCep"] = e.Cep,
            ["localidadeResponsavelNome"] = e.ResponsavelNome,
            ["localidadeCodigoTerceiros"] = e.CodigoTerceiros,
            ["localidadeResponsavelEmail"] = e.ResponsavelEmail,
            ["localidadeResponsavelTelefone"] = e.ResponsavelTelefone,
            ["localidadeStatus"] = e.Status,
            ["clienteId"] = e.ClienteId,
            ["clienteNome"] = row.ClienteNome,
        }, e.BusinessUnitId, row.BuCode, row.BuName);
    }

    public async Task<JsonObject?> FilialAsync(int filialId, CancellationToken cancellationToken = default)
    {
        var row = await (from f in context.Filiais.IgnoreQueryFilters().AsNoTracking()
                         where f.Id == filialId
                         join bu in BusinessUnits on f.BusinessUnitId equals bu.Id into bus
                         from bu in bus.DefaultIfEmpty()
                         select new { f, BuCode = bu == null ? null : bu.Code, BuName = bu == null ? null : bu.Name })
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null) return null;
        var e = row.f;
        return WithBusinessUnit(new JsonObject
        {
            ["filialId"] = e.Id,
            ["filialCodigo"] = e.Codigo,
            ["filialNome"] = e.Nome,
            ["filialCodigoTerceiros"] = e.CodigoTerceiros,
            ["filialCnpj"] = e.Cnpj,
            ["filialInscricaoEstadual"] = e.InscricaoEstadual,
            ["filialCidade"] = e.Cidade,
            ["filialEstado"] = e.Estado,
            ["filialStatus"] = e.Status,
        }, e.BusinessUnitId, row.BuCode, row.BuName);
    }

    public async Task<JsonObject?> FabricanteAsync(int fabricanteId, CancellationToken cancellationToken = default)
    {
        var row = await (from f in context.Fabricantes.IgnoreQueryFilters().AsNoTracking()
                         where f.Id == fabricanteId
                         join bu in BusinessUnits on f.BusinessUnitId equals bu.Id into bus
                         from bu in bus.DefaultIfEmpty()
                         select new { f.Id, f.Nome, f.CodigoTerceiros, f.Status, f.BusinessUnitId, BuCode = bu == null ? null : bu.Code, BuName = bu == null ? null : bu.Name })
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : WithBusinessUnit(new JsonObject
        {
            ["fabricanteId"] = row.Id,
            ["fabricanteNome"] = row.Nome,
            ["fabricanteCodigoTerceiros"] = row.CodigoTerceiros,
            ["fabricanteStatus"] = row.Status,
        }, row.BusinessUnitId, row.BuCode, row.BuName);
    }

    public async Task<JsonObject?> TecnologiaAsync(int tecnologiaId, CancellationToken cancellationToken = default)
    {
        var row = await (from t in context.Tecnologias.IgnoreQueryFilters().AsNoTracking()
                         where t.Id == tecnologiaId
                         join bu in BusinessUnits on t.BusinessUnitId equals bu.Id into bus
                         from bu in bus.DefaultIfEmpty()
                         select new { t.Id, t.Nome, t.CodigoTerceiros, t.Status, t.BusinessUnitId, BuCode = bu == null ? null : bu.Code, BuName = bu == null ? null : bu.Name })
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : WithBusinessUnit(new JsonObject
        {
            ["tecnologiaId"] = row.Id,
            ["tecnologiaNome"] = row.Nome,
            ["tecnologiaCodigoTerceiros"] = row.CodigoTerceiros,
            ["tecnologiaStatus"] = row.Status,
        }, row.BusinessUnitId, row.BuCode, row.BuName);
    }

    public async Task<JsonObject?> TipoAtivoAsync(int tipoAtivoId, CancellationToken cancellationToken = default)
    {
        var row = await (from ta in context.TiposAtivo.IgnoreQueryFilters().AsNoTracking()
                         where ta.Id == tipoAtivoId
                         join bu in BusinessUnits on ta.BusinessUnitId equals bu.Id into bus
                         from bu in bus.DefaultIfEmpty()
                         select new { ta.Id, ta.Nome, ta.CodigoTerceiros, ta.Status, ta.BusinessUnitId, BuCode = bu == null ? null : bu.Code, BuName = bu == null ? null : bu.Name })
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : WithBusinessUnit(new JsonObject
        {
            ["tipoAtivoId"] = row.Id,
            ["tipoAtivoNome"] = row.Nome,
            ["tipoAtivoCodigoTerceiros"] = row.CodigoTerceiros,
            ["tipoAtivoStatus"] = row.Status,
        }, row.BusinessUnitId, row.BuCode, row.BuName);
    }

    public async Task<JsonObject?> ModeloAtivoAsync(int modeloAtivoId, CancellationToken cancellationToken = default)
    {
        var row = await (from m in context.ModelosAtivo.IgnoreQueryFilters().AsNoTracking()
                         where m.Id == modeloAtivoId
                         join f in context.Fabricantes.IgnoreQueryFilters() on m.FabricanteId equals f.Id into fs
                         from f in fs.DefaultIfEmpty()
                         join t in context.Tecnologias.IgnoreQueryFilters() on m.TecnologiaId equals (int?)t.Id into ts
                         from t in ts.DefaultIfEmpty()
                         join ta in context.TiposAtivo.IgnoreQueryFilters() on m.TipoAtivoId equals ta.Id into tas
                         from ta in tas.DefaultIfEmpty()
                         join bu in BusinessUnits on m.BusinessUnitId equals bu.Id into bus
                         from bu in bus.DefaultIfEmpty()
                         select new
                         {
                             m,
                             FabricanteId = f == null ? (int?)null : f.Id,
                             FabricanteNome = f == null ? null : f.Nome,
                             TecnologiaId = t == null ? (int?)null : t.Id,
                             TecnologiaNome = t == null ? null : t.Nome,
                             TipoAtivoId = ta == null ? (int?)null : ta.Id,
                             TipoAtivoNome = ta == null ? null : ta.Nome,
                             BuCode = bu == null ? null : bu.Code,
                             BuName = bu == null ? null : bu.Name,
                         })
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null) return null;
        var e = row.m;
        return WithBusinessUnit(new JsonObject
        {
            ["modeloAtivoId"] = e.Id,
            ["modeloAtivoNome"] = e.Nome,
            ["modeloAtivoPartNumber"] = e.PartNumber,
            ["modeloAtivoCodigoTerceiros"] = e.CodigoTerceiros,
            ["modeloAtivoDescricao"] = e.Descricao,
            ["modeloAtivoStatus"] = e.Status,
            ["fabricanteId"] = row.FabricanteId,
            ["fabricanteNome"] = row.FabricanteNome,
            ["tecnologiaId"] = row.TecnologiaId,
            ["tecnologiaNome"] = row.TecnologiaNome,
            ["tipoAtivoId"] = row.TipoAtivoId,
            ["tipoAtivoNome"] = row.TipoAtivoNome,
        }, e.BusinessUnitId, row.BuCode, row.BuName);
    }

    /// <summary>As três chaves finais de todo retrato: <c>businessUnitId</c>, <c>businessUnitCodigo</c>, <c>businessUnitNome</c>.</summary>
    private static JsonObject WithBusinessUnit(JsonObject snapshot, int businessUnitId, string? code, string? name)
    {
        snapshot["businessUnitId"] = businessUnitId;
        snapshot["businessUnitCodigo"] = code;
        snapshot["businessUnitNome"] = name;
        return snapshot;
    }

    private string? Iso(DateTime? value) => value is { } date ? NodeCompat.ToIsoUtc(date, clock.UtcOffset) : null;
}
