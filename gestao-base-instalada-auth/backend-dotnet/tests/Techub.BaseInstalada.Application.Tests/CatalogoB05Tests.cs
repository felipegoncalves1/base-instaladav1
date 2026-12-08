using Techub.BaseInstalada.Application.Cadastros;
using Techub.BaseInstalada.Domain.Cadastros;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>
/// Bloco B05 (Épico 3) — regras puras do catálogo: a forma normalizada do nome e a chave dos códigos (CAT-01/CAT-02), a compatibilidade do Código de
/// Terceiros na réplica (CAT-04), as transições de situação e o relatório de verificação da conversão (CAT-05, as mesmas regras do SQL da migração).
/// </summary>
public sealed class CatalogoB05Tests
{
    [Theory]
    [InlineData("  marca   x ", "Marca X")]
    [InlineData("MARCA X", "marca x")]
    [InlineData("Câmera  IP", "camera ip")]
    public void Forma_normalizada_do_nome_sem_pontas_espacos_internos_caixa_e_acento(string a, string b) =>
        Assert.Equal(CatalogoRegras.ChaveNome(a), CatalogoRegras.ChaveNome(b));

    [Fact]
    public void Forma_normalizada_mantem_a_pontuacao_e_o_que_nao_e_espaco()
    {
        Assert.NotEqual(CatalogoRegras.ChaveNome("Marca-X"), CatalogoRegras.ChaveNome("Marca X"));
        Assert.NotEqual(CatalogoRegras.ChaveNome("Marca\tX"), CatalogoRegras.ChaveNome("Marca X")); // só o espaço conta, como no SQL
        Assert.Equal(string.Empty, CatalogoRegras.ChaveNome(null));
    }

    [Fact]
    public void Chave_do_codigo_sem_pontas_e_sem_caixa_com_a_pontuacao_interna()
    {
        Assert.Equal(CatalogoRegras.ChaveCodigo(" pn-001 "), CatalogoRegras.ChaveCodigo("PN-001"));
        Assert.NotEqual(CatalogoRegras.ChaveCodigo("PN 001"), CatalogoRegras.ChaveCodigo("PN-001"));
        Assert.NotEqual(CatalogoRegras.ChaveCodigo("PN  001"), CatalogoRegras.ChaveCodigo("PN 001")); // espaços internos contam no código
    }

    [Theory]
    [InlineData("DL", "dl ", true)]
    [InlineData("DL", null, true)]
    [InlineData(null, "XX", true)]
    [InlineData("  ", "XX", true)]
    [InlineData("DL", "XX", false)]
    public void Codigo_de_terceiros_compativel_na_replica_vazio_de_um_lado_nao_impede(string? origem, string? destino, bool compativel) =>
        Assert.Equal(compativel, CatalogoRegras.CodigosCompativeis(origem, destino));

    [Fact]
    public void Inativacao_e_reativacao_so_na_situacao_que_cabe_e_sem_excluir()
    {
        var fabricante = new Fabricante { Status = CadastroStatus.Ativo };
        Assert.True(fabricante.Inativar());
        Assert.Equal((CadastroStatus.Inativo, (DateTime?)null), (fabricante.Status, fabricante.DeletedAt));
        Assert.False(fabricante.Inativar());
        Assert.True(fabricante.Reativar());
        Assert.False(fabricante.Reativar());

        var modelo = ModeloAtivo.Create(1, 1, 1, 1, "M", " PN ", " PRD ", "  ");
        Assert.Equal(("PN", "PRD", (string?)null, CadastroStatus.Ativo), (modelo.PartNumber, modelo.CodigoTerceiros, modelo.Descricao, modelo.Status));
        Assert.False(modelo.Reativar());
        Assert.True(modelo.Inativar());
        Assert.Null(modelo.DeletedAt);
    }

    [Fact]
    public void Mensagens_por_cadastro_com_a_concordancia()
    {
        Assert.Equal("Já existe fabricante cadastrado com este nome.", CadastroTipo.Fabricantes.NomeRepetido);
        Assert.Equal("Já existe tecnologia cadastrada com este nome.", CadastroTipo.Tecnologias.NomeRepetido);
        Assert.Equal("Já existe tipo de ativo cadastrado com este nome.", CadastroTipo.TiposAtivo.NomeRepetido);
        Assert.Equal("Transição de situação não permitida para a tecnologia.", CadastroTipo.Tecnologias.TransicaoNaoPermitida);
        Assert.Equal("(já possui tipo de ativo com este nome)", CadastroTipo.TiposAtivo.JaPossui);
        Assert.Equal("Tecnologia inativa no destino", CadastroTipo.Tecnologias.InativoNoDestino);
        Assert.Equal("Fabricante com Código de Terceiros diferente no destino", CadastroTipo.Fabricantes.CodigoDiferenteNoDestino);
    }

    // ── Relatório de verificação (CAT-05) ────────────────────────────────────────────────────────────────────────────

    private static CatalogoSimplesRow Fab(int id, string nome, bool excluido = false, bool usado = false, int bu = 1) =>
        new("fabricantes", id, bu, $"BU{bu}", nome, excluido ? CadastroStatus.Inativo : CadastroStatus.Ativo, excluido, usado);

    private static CatalogoModeloRow Mod(int id, string? pn, string? codigo, bool excluido = false, bool usado = false, int bu = 1, string nome = "Modelo") =>
        new(id, bu, $"BU{bu}", nome, pn, codigo, excluido ? CadastroStatus.Inativo : CadastroStatus.Ativo, excluido, usado);

    [Fact]
    public void Excluido_sem_uso_que_repete_continua_excluido_e_o_com_uso_e_impedimento()
    {
        var relatorio = CatalogoConversaoRelatorio.Gerar(
            [Fab(1, "Marca X"), Fab(2, "MARCA X", excluido: true), Fab(3, "Marca Y"), Fab(4, " marca  y", excluido: true, usado: true), Fab(5, "Sozinho", excluido: true)],
            []);

        Assert.Equal([("fabricantes", 2)], relatorio.PermanecemExcluidos);
        Assert.Equal([3, 4], relatorio.Pendencias.Select(p => p.Id));
        Assert.All(relatorio.Pendencias, p => Assert.Equal([CatalogoConversaoMotivo.NomeRepetido], p.Motivos));
        Assert.Equal([("fabricantes", 4), ("fabricantes", 5)], relatorio.AConverter);
    }

    [Fact]
    public void Nome_acima_de_120_e_a_decisao_de_borda_do_excluido_sem_uso_fora_das_regras()
    {
        var longo = new string('N', 130);
        var relatorio = CatalogoConversaoRelatorio.Gerar(
            [Fab(1, longo), Fab(2, longo + "2", excluido: true), new CatalogoSimplesRow("tipos_ativo", 3, 1, "BU1", longo, "ATIVO", false, false)], []);

        Assert.Equal([("fabricantes", 1), ("tipos_ativo", 3)], relatorio.Pendencias.Select(p => (p.Cadastro, p.Id)));
        Assert.Equal(["Nome acima de 120 caracteres"], relatorio.Pendencias[1].DescricaoMotivos);
        Assert.Equal([("fabricantes", 2)], relatorio.PermanecemExcluidos);
    }

    [Fact]
    public void Repeticao_vale_dentro_de_cada_empresa_e_de_cada_cadastro()
    {
        var relatorio = CatalogoConversaoRelatorio.Gerar(
            [Fab(1, "Laser"), Fab(2, "Laser", bu: 2), new CatalogoSimplesRow("tecnologias", 3, 1, "BU1", "Laser", "ATIVO", false, false)],
            [Mod(10, "PN-1", "PRD-1"), Mod(11, "PN-1", "PRD-1", bu: 2)]);

        Assert.Empty(relatorio.Pendencias);
    }

    [Fact]
    public void Modelo_sem_codigos_repetidos_e_acima_dos_tamanhos()
    {
        var relatorio = CatalogoConversaoRelatorio.Gerar([],
        [
            Mod(1, null, "PRD-1"), Mod(2, "PN-2", "  "), Mod(3, "pn-3 ", "PRD-3"), Mod(4, "PN-3", "prd-3"), Mod(5, new string('P', 70), new string('C', 45)),
            Mod(6, "PN-6", "PRD-6", nome: new string('N', 121)),
        ]);

        var porId = relatorio.Pendencias.ToDictionary(p => p.Id, p => p.Motivos);
        Assert.Equal([CatalogoConversaoMotivo.PartNumberNaoInformado], porId[1]);
        Assert.Equal([CatalogoConversaoMotivo.CodigoProdutoNaoInformado], porId[2]);
        Assert.Equal([CatalogoConversaoMotivo.PartNumberRepetido, CatalogoConversaoMotivo.CodigoProdutoRepetido], porId[3]);
        Assert.Equal([CatalogoConversaoMotivo.PartNumberRepetido, CatalogoConversaoMotivo.CodigoProdutoRepetido], porId[4]);
        Assert.Equal([CatalogoConversaoMotivo.PartNumberTamanho, CatalogoConversaoMotivo.CodigoProdutoTamanho], porId[5]);
        Assert.Equal([CatalogoConversaoMotivo.NomeTamanho], porId[6]);
        Assert.Equal("Part Number não informado", CatalogoConversaoMotivo.Descricao(porId[1][0]));
    }

    [Fact]
    public void Modelo_excluido_sem_uso_que_repete_ou_voltaria_sem_part_number_continua_excluido()
    {
        var relatorio = CatalogoConversaoRelatorio.Gerar([],
        [
            Mod(1, "PN-1", "PRD-1"),
            Mod(2, "pn-1", "PRD-2", excluido: true), // repete o PN, sem uso
            Mod(3, null, "PRD-3", excluido: true), // voltaria sem PN, sem uso (decisão de borda)
            Mod(4, null, "PRD-4", excluido: true, usado: true), // com uso: impedimento
            Mod(5, "PN-5", "PRD-5", excluido: true), // volta como Inativo
            Mod(6, "PN-6", "PRD-1", excluido: true, usado: true), // repete o código, com uso: impedimento (e o outro também)
        ]);

        Assert.Equal([2, 3], relatorio.PermanecemExcluidos.Select(p => p.Id));
        Assert.Equal([1, 4, 6], relatorio.Pendencias.Select(p => p.Id));
        Assert.Equal([4, 5, 6], relatorio.AConverter.Select(a => a.Id));
        Assert.Equal([4, 5, 6], relatorio.Casos.Select(c => c.Id));
        Assert.All(relatorio.Casos, c => Assert.Equal([CatalogoConversaoMotivo.ExcluidoInativo], c.Motivos));
    }
}
