using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Ciclos;
using Techub.BaseInstalada.Domain.Ciclos;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Cadastros citados no ciclo para o estado operacional (bloco B10, ABI-14): empresa, Ativo com o Modelo (Fabricante e Tecnologia pelo nome), Projeto,
/// Contrato, loja e o ciclo que substituiu este na troca técnica. Como os retratos dos eventos, lê sem os filtros globais (o estado descreve o que o
/// ciclo cita, mesmo excluído logicamente) e pelo contexto do caso de uso — dentro da transação da operação, enxerga o que ela já gravou.
/// Consultas separadas por cadastro (o ciclo é um só).
/// </summary>
public sealed class CicloEstadoRepository(BaseInstaladaDbContext context) : ICicloEstadoRepository
{
    public async Task<CicloEstadoRelacionados> FindRelacionadosAsync(BaseInstaladaCiclo ciclo, CancellationToken cancellationToken = default)
    {
        var codigoEmpresa = await context.BusinessUnits.IgnoreQueryFilters().AsNoTracking()
            .Where(b => b.Id == ciclo.BusinessUnitId).Select(b => b.Code).FirstOrDefaultAsync(cancellationToken);

        CicloEstadoAtivo? ativo = null;
        var a = await context.Ativos.IgnoreQueryFilters().AsNoTracking().Where(x => x.Id == ciclo.AtivoId)
            .Select(x => new { x.Id, x.NumeroSerie, x.Status, x.Descricao, x.ModeloId }).FirstOrDefaultAsync(cancellationToken);
        if (a is not null)
        {
            CicloEstadoModelo? modelo = null;
            var m = a.ModeloId is { } modeloId
                ? await context.ModelosAtivo.IgnoreQueryFilters().AsNoTracking().Where(x => x.Id == modeloId)
                    .Select(x => new { x.Id, x.PartNumber, x.CodigoTerceiros, x.Nome, x.FabricanteId, x.TecnologiaId }).FirstOrDefaultAsync(cancellationToken)
                : null;
            if (m is not null)
            {
                var fabricante = await context.Fabricantes.IgnoreQueryFilters().AsNoTracking().Where(x => x.Id == m.FabricanteId)
                    .Select(x => x.Nome).FirstOrDefaultAsync(cancellationToken);
                var tecnologia = m.TecnologiaId is { } tecnologiaId
                    ? await context.Tecnologias.IgnoreQueryFilters().AsNoTracking().Where(x => x.Id == tecnologiaId)
                        .Select(x => x.Nome).FirstOrDefaultAsync(cancellationToken)
                    : null;
                modelo = new CicloEstadoModelo(m.Id, m.PartNumber, m.CodigoTerceiros, m.Nome, fabricante, tecnologia);
            }
            ativo = new CicloEstadoAtivo(a.Id, a.NumeroSerie, a.Status, a.Descricao, modelo);
        }

        var projeto = ciclo.ProjetoId is { } projetoId
            ? await context.Projetos.IgnoreQueryFilters().AsNoTracking().Where(x => x.Id == projetoId)
                .Select(x => new CicloEstadoProjeto(x.Id, x.CodigoProjeto, x.NomeProjeto, x.DataInicio, x.DataFim)).FirstOrDefaultAsync(cancellationToken)
            : null;
        var contrato = ciclo.ContratoId is { } contratoId
            ? await context.Contratos.IgnoreQueryFilters().AsNoTracking().Where(x => x.Id == contratoId)
                .Select(x => new CicloEstadoContrato(x.Id, x.NumeroContrato, x.Tipo)).FirstOrDefaultAsync(cancellationToken)
            : null;
        var loja = ciclo.ClienteId is { } lojaId
            ? await context.Clientes.IgnoreQueryFilters().AsNoTracking().Where(x => x.Id == lojaId)
                .Select(x => new CicloEstadoLoja(x.Id, x.CodigoTerceiros, x.RazaoSocial, x.NomeFantasia, x.Cnpj, x.Endereco, x.Numero, x.Complemento,
                    x.Bairro, x.Cidade, x.Uf, x.Cep)).FirstOrDefaultAsync(cancellationToken)
            : null;

        // O ciclo que substituiu este na troca técnica: o ciclo novo aponta para o substituído em `ciclo_substituto_id`. Bloco B12 (ABI-17): o ciclo novo
        // Cancelado pela desistência não conta como substituto.
        int? substituto = ciclo.Id == 0
            ? null
            : await context.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.CicloSubstitutoId == ciclo.Id && x.DeletedAt == null && x.Id != ciclo.Id && x.Status != CicloStatus.Cancelado)
                .OrderByDescending(x => x.Id).Select(x => (int?)x.Id).FirstOrDefaultAsync(cancellationToken);

        // Bloco B11 (ABI-13): o Aditivo pelo qual o equipamento entrou (o Contrato do ciclo é o de origem).
        var aditivo = ciclo.AditivoId is { } aditivoId
            ? await context.Contratos.IgnoreQueryFilters().AsNoTracking().Where(x => x.Id == aditivoId)
                .Select(x => new CicloEstadoContrato(x.Id, x.NumeroContrato, x.Tipo)).FirstOrDefaultAsync(cancellationToken)
            : null;

        return new CicloEstadoRelacionados(codigoEmpresa, ativo, projeto, contrato, loja, substituto) { Aditivo = aditivo };
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<int, CicloEstadoRelacionados>> ListRelacionadosAsync(IReadOnlyCollection<BaseInstaladaCiclo> ciclos,
        CancellationToken cancellationToken = default)
    {
        if (ciclos.Count == 0) return new Dictionary<int, CicloEstadoRelacionados>();
        var empresaIds = ciclos.Select(c => c.BusinessUnitId).Distinct().ToList();
        var empresas = await context.BusinessUnits.IgnoreQueryFilters().AsNoTracking().Where(b => empresaIds.Contains(b.Id))
            .Select(b => new { b.Id, b.Code }).ToDictionaryAsync(b => b.Id, b => b.Code, cancellationToken);

        var ativoIds = ciclos.Select(c => c.AtivoId).Distinct().ToList();
        var ativos = await context.Ativos.IgnoreQueryFilters().AsNoTracking().Where(x => ativoIds.Contains(x.Id))
            .Select(x => new { x.Id, x.NumeroSerie, x.Status, x.Descricao, x.ModeloId }).ToListAsync(cancellationToken);
        var modeloIds = ativos.Where(a => a.ModeloId != null).Select(a => a.ModeloId!.Value).Distinct().ToList();
        var modelos = await context.ModelosAtivo.IgnoreQueryFilters().AsNoTracking().Where(x => modeloIds.Contains(x.Id))
            .Select(x => new { x.Id, x.PartNumber, x.CodigoTerceiros, x.Nome, x.FabricanteId, x.TecnologiaId }).ToListAsync(cancellationToken);
        var fabricanteIds = modelos.Select(m => m.FabricanteId).Distinct().ToList();
        var fabricantes = await context.Fabricantes.IgnoreQueryFilters().AsNoTracking().Where(x => fabricanteIds.Contains(x.Id))
            .Select(x => new { x.Id, x.Nome }).ToDictionaryAsync(x => x.Id, x => x.Nome, cancellationToken);
        var tecnologiaIds = modelos.Where(m => m.TecnologiaId != null).Select(m => m.TecnologiaId!.Value).Distinct().ToList();
        var tecnologias = await context.Tecnologias.IgnoreQueryFilters().AsNoTracking().Where(x => tecnologiaIds.Contains(x.Id))
            .Select(x => new { x.Id, x.Nome }).ToDictionaryAsync(x => x.Id, x => x.Nome, cancellationToken);
        var modelosPorId = modelos.ToDictionary(m => m.Id, m => new CicloEstadoModelo(m.Id, m.PartNumber, m.CodigoTerceiros, m.Nome,
            fabricantes.GetValueOrDefault(m.FabricanteId), m.TecnologiaId is { } t ? tecnologias.GetValueOrDefault(t) : null));
        var ativosPorId = ativos.ToDictionary(a => a.Id, a => new CicloEstadoAtivo(a.Id, a.NumeroSerie, a.Status, a.Descricao,
            a.ModeloId is { } m ? modelosPorId.GetValueOrDefault(m) : null));

        var projetoIds = ciclos.Where(c => c.ProjetoId != null).Select(c => c.ProjetoId!.Value).Distinct().ToList();
        var projetos = await context.Projetos.IgnoreQueryFilters().AsNoTracking().Where(x => projetoIds.Contains(x.Id))
            .Select(x => new CicloEstadoProjeto(x.Id, x.CodigoProjeto, x.NomeProjeto, x.DataInicio, x.DataFim)).ToDictionaryAsync(x => x.Id, cancellationToken);
        var contratoIds = ciclos.SelectMany(c => new[] { c.ContratoId, c.AditivoId }).Where(id => id != null).Select(id => id!.Value).Distinct().ToList();
        var contratos = await context.Contratos.IgnoreQueryFilters().AsNoTracking().Where(x => contratoIds.Contains(x.Id))
            .Select(x => new CicloEstadoContrato(x.Id, x.NumeroContrato, x.Tipo)).ToDictionaryAsync(x => x.Id, cancellationToken);
        var lojaIds = ciclos.Where(c => c.ClienteId != null).Select(c => c.ClienteId!.Value).Distinct().ToList();
        var lojas = await context.Clientes.IgnoreQueryFilters().AsNoTracking().Where(x => lojaIds.Contains(x.Id))
            .Select(x => new CicloEstadoLoja(x.Id, x.CodigoTerceiros, x.RazaoSocial, x.NomeFantasia, x.Cnpj, x.Endereco, x.Numero, x.Complemento,
                x.Bairro, x.Cidade, x.Uf, x.Cep)).ToDictionaryAsync(x => x.Id, cancellationToken);

        // O ciclo que substituiu cada um na troca técnica (o novo não Cancelado mais recente que aponta para ele).
        var cicloIds = ciclos.Where(c => c.Id != 0).Select(c => c.Id).Distinct().ToList();
        var substitutos = (await context.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.CicloSubstitutoId != null && cicloIds.Contains(x.CicloSubstitutoId.Value) && x.DeletedAt == null
                            && x.Status != CicloStatus.Cancelado)
                .Select(x => new { x.Id, Substituido = x.CicloSubstitutoId!.Value }).ToListAsync(cancellationToken))
            .Where(x => x.Id != x.Substituido)
            .GroupBy(x => x.Substituido).ToDictionary(g => g.Key, g => g.Max(x => x.Id));

        return ciclos.GroupBy(c => c.Id).Select(g => g.First()).ToDictionary(c => c.Id, c =>
            new CicloEstadoRelacionados(empresas.GetValueOrDefault(c.BusinessUnitId), ativosPorId.GetValueOrDefault(c.AtivoId),
                c.ProjetoId is { } p ? projetos.GetValueOrDefault(p) : null, c.ContratoId is { } k ? contratos.GetValueOrDefault(k) : null,
                c.ClienteId is { } l ? lojas.GetValueOrDefault(l) : null, substitutos.TryGetValue(c.Id, out var s) ? s : null)
            {
                Aditivo = c.AditivoId is { } a ? contratos.GetValueOrDefault(a) : null,
            });
    }
}
