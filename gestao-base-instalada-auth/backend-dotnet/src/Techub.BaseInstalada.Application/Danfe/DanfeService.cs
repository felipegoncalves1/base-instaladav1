using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Ciclos;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Danfe;

/// <summary>Gera o PDF do DANFE a partir dos campos da NF-e (o layout do <c>generateDanfePdf</c> do Node). Implementado na Api.</summary>
public interface IDanfePdfRenderer
{
    byte[] Render(NfeParsedData nfe);
}

/// <summary>PDF gerado e o nome do arquivo (<c>DANFE-&lt;código do ciclo&gt;.pdf</c>).</summary>
public sealed record DanfePdf(byte[] Content, string FileName);

/// <summary>
/// DANFE da NF-e (DanfeService/DanfeController do Node): leitura dos campos do XML (<see cref="NfeXmlParser"/>), PDF a partir do XML
/// enviado (prévia) ou do XML gravado no ciclo. Erros com o status do Node (400 do XML, 404, 403); a Api responde fora do envelope.
/// </summary>
public sealed class DanfeService(ICicloRepository ciclos, IDanfePdfRenderer renderer, ProjetoContextoGuard projetoContexto)
{
    /// <summary>POST /api/v1/danfe/parse: campos da NF-e, sem gerar PDF.</summary>
    public static Result<NfeParsedData> Parse(string xml) => NfeXmlParser.Parse(xml);

    /// <summary>POST /api/v1/danfe/preview: PDF do XML enviado (sem gravar).</summary>
    public Result<byte[]> Preview(string xml)
    {
        var nfe = NfeXmlParser.Parse(xml);
        return nfe.IsSuccess ? renderer.Render(nfe.Value) : nfe.Error!;
    }

    /// <summary>
    /// GET /api/v1/base-instalada/:id/danfe: ciclo da BU ativa não excluído (404 "Ciclo não encontrado."), projeto no contexto da sessão (403
    /// com a negação na trilha — bloco B09, AJ-BI-02: o Projeto ativo ou, com "Todos os Projetos", a abrangência; a resposta fora do envelope mantém a
    /// mensagem da rota), XML gravado (404 "Este ciclo não possui XML da NF-e armazenado.") e o PDF dele. <paramref name="cicloId"/>
    /// nulo = id que nunca casa (não inteiro).
    /// </summary>
    public async Task<Result<DanfePdf>> FromCicloAsync(int? cicloId, CancellationToken cancellationToken = default)
    {
        var ciclo = cicloId is { } id ? await ciclos.GetAsync(id, cancellationToken) : null;
        if (ciclo is null) return Error.NotFound(DanfeMessages.CicloNaoEncontrado);
        if (ciclo.ProjetoId is { } projeto
            && await projetoContexto.VerificarAsync(projeto, ProjetoContextoModo.ProjetoAtivo, "base_instalada_ciclos", DanfeMessages.AcessoNegado,
                cancellationToken) is { } negado)
            return negado;
        if (string.IsNullOrEmpty(ciclo.XmlNf)) return Error.NotFound(DanfeMessages.SemXml);
        var nfe = NfeXmlParser.Parse(ciclo.XmlNf);
        if (nfe.IsFailure) return nfe.Error;
        return new DanfePdf(renderer.Render(nfe.Value), $"DANFE-{ciclo.CicloCodigo}.pdf");
    }
}
