using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Cadastros;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Réplica do catálogo entre empresas (bloco B05): CAT-03 (Fabricante, Tecnologia e Tipo de Ativo — destinos, cópia, falha isolada, isolamento,
/// resultado, trilha, "Replicar também para" e "Empresas com este cadastro") e CAT-04 (Modelo — prévia, dependências, sem Ativo). Empresas:
/// A = BU1 (a ativa), B = BU2, C = "Unidade Extra"; os vínculos e perfis de cada cenário são preparados no teste.
/// </summary>
public sealed class CatalogoReplicaApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _seed = null!;

    public async ValueTask InitializeAsync()
    {
        _seed = await factory.ResetAsync();
        await factory.GrantAdminAsync("fabricantes", "tecnologias", "tipos_ativo", "modelos_ativo");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin(int? bu = null) => factory.ClientFor(_seed.Admin, "admin", bu ?? _seed.Bu1);

    private static async Task<int> CreateAsync(HttpClient client, string recurso, object body)
    {
        var response = await client.PostJsonAsync($"/api/v1/cadastros/{recurso}", body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.JsonAsync()).GetProperty("data").GetProperty("id").GetInt32();
    }

    /// <summary>Perfil novo com as ações informadas no módulo (dado preparado no teste).</summary>
    private Task<long> PerfilAsync(string nome, params (string Modulo, bool Incluir)[] modulos) =>
        factory.WithDbAsync(async db =>
        {
            var role = new Role { Name = nome };
            db.Roles.Add(role);
            await db.SaveChangesAsync(Ct);
            foreach (var (modulo, incluir) in modulos)
            {
                var permission = await db.Permissions.SingleOrDefaultAsync(p => p.ModuleName == modulo, Ct);
                if (permission is null)
                {
                    permission = new Permission { ModuleName = modulo, Description = modulo };
                    db.Permissions.Add(permission);
                    await db.SaveChangesAsync(Ct);
                }
                db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = permission.Id, CanRead = true, CanCreate = incluir });
            }
            await db.SaveChangesAsync(Ct);
            return role.Id;
        });

    /// <summary>Vínculo vigente do usuário com a empresa, no perfil, com "Todos os Projetos da empresa".</summary>
    private Task VincularAsync(int userId, int businessUnitId, long roleId) =>
        factory.WithDbAsync(async db =>
        {
            db.UserBusinessUnits.Add(new UserBusinessUnit { UserId = userId, BusinessUnitId = businessUnitId, RoleId = roleId });
            db.UserProjectAccesses.Add(new UserProjectAccess { UserId = userId, BusinessUnitId = businessUnitId, AccessType = "GLOBAL_BU" });
            return await db.SaveChangesAsync(Ct);
        });

    private Task<int> EmpresaAsync(string codigo, string status = EmpresaStatus.Ativa) =>
        factory.WithDbAsync(async db =>
        {
            var empresa = new BusinessUnit { Name = $"Empresa {codigo}", Code = codigo, Status = status };
            db.BusinessUnits.Add(empresa);
            await db.SaveChangesAsync(Ct);
            return empresa.Id;
        });

    private async Task<long> RoleIdAsync(string nome) => await factory.WithDbAsync(db => db.Roles.Where(r => r.Name == nome).Select(r => r.Id).SingleAsync(Ct));

    private Task<List<Fabricante>> FabricantesAsync(int businessUnitId) =>
        factory.WithDbAsync(db => db.Fabricantes.IgnoreQueryFilters().Where(f => f.BusinessUnitId == businessUnitId).OrderBy(f => f.Id).ToListAsync(Ct));

    private static JsonElement[] Itens(JsonElement data) => data.EnumerateArray().ToArray();

    private static async Task<JsonElement> ReplicarAsync(HttpClient client, string recurso, int id, object body, string mensagem = "Réplica concluída.") =>
        (await (await client.PostJsonAsync($"/api/v1/cadastros/{recurso}/{id}/replicar", body)).JsonAsync()).AssertSuccess(mensagem);

    // ── CAT-03: destinos ─────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA1_so_a_empresa_com_a_acao_incluir_aparece_habilitada_e_a_que_ja_possui_desabilitada_com_o_motivo()
    {
        var marca = await CreateAsync(Admin(), "fabricantes", new { nome = "Marca X" });
        var extra = await factory.LinkExtraCompanyAsync(_seed.Ana, "Operador");
        await factory.GrantAsync("Operador", false, true, false, false, "fabricantes"); // em A e em C só consulta
        await VincularAsync(_seed.Ana, _seed.Bu2, await PerfilAsync("Catálogo B", ("fabricantes", true)));
        var ana = factory.ClientFor(_seed.Ana, "ana", _seed.Bu1);

        var destinos = Itens((await (await ana.GetAsync($"/api/v1/cadastros/fabricantes/{marca}/replica/destinos", Ct)).JsonAsync())
            .AssertSuccess("Empresas de destino carregadas."));

        Assert.Equal(["business_unit_id", "codigo", "nome", "habilitada", "motivo"], destinos[0].Keys());
        Assert.Equal([("BU2", true, (string?)null), ("EXTRA", false, "Empresa fora da sua administração.")],
            destinos.Select(d => (d.GetProperty("codigo").GetString()!, d.GetProperty("habilitada").GetBoolean(), d.GetProperty("motivo").GetString())));
        Assert.DoesNotContain(destinos, d => d.GetProperty("business_unit_id").GetInt32() == _seed.Bu1); // nunca a empresa ativa
        Assert.Equal(extra, destinos[1].GetProperty("business_unit_id").GetInt32());

        // B já tem "Marca X" Inativo: desabilitada com o motivo, e a réplica não toca no cadastro de B.
        var emB = await CreateAsync(Admin(_seed.Bu2), "fabricantes", new { nome = "  MARCA  x " });
        await Admin(_seed.Bu2).PostJsonAsync($"/api/v1/cadastros/fabricantes/{emB}/inativar", new { justificativa = "Fora de linha" });
        var depois = Itens((await (await ana.GetAsync($"/api/v1/cadastros/fabricantes/{marca}/replica/destinos", Ct)).JsonAsync()).GetProperty("data"));
        Assert.Equal((false, "(já possui fabricante com este nome)"), (depois[0].GetProperty("habilitada").GetBoolean(), depois[0].GetProperty("motivo").GetString()));

        var resultado = Itens(await ReplicarAsync(ana, "fabricantes", marca, new { empresas = new[] { _seed.Bu2 } }));
        Assert.Equal(("impedido", "(já possui fabricante com este nome)"), (resultado[0].GetProperty("resultado").GetString(), resultado[0].GetProperty("motivo").GetString()));
        var b = Assert.Single(await FabricantesAsync(_seed.Bu2));
        Assert.Equal(("  MARCA  x ".Trim(), CadastroStatus.Inativo), (b.Nome, b.Status));
    }

    [Fact]
    public async Task Administrador_global_ve_todas_as_empresas_Ativas_menos_a_ativa()
    {
        await factory.GrantGlobalAdminAsync(_seed.Admin);
        var bloqueada = await EmpresaAsync("BLOQ", EmpresaStatus.Bloqueada);
        var semVinculo = await EmpresaAsync("LIVRE");
        var marca = await CreateAsync(Admin(), "fabricantes", new { nome = "Marca X" });

        var destinos = Itens((await (await Admin().GetAsync($"/api/v1/cadastros/fabricantes/{marca}/replica/destinos", Ct)).JsonAsync()).GetProperty("data"));

        Assert.Equal(["BU2", "LIVRE"], destinos.Select(d => d.GetProperty("codigo").GetString()));
        Assert.All(destinos, d => Assert.True(d.GetProperty("habilitada").GetBoolean()));
        Assert.DoesNotContain(destinos, d => d.GetProperty("business_unit_id").GetInt32() == bloqueada);
        Assert.Contains(destinos, d => d.GetProperty("business_unit_id").GetInt32() == semVinculo);
    }

    // ── CAT-03: cópia, falha isolada, isolamento ─────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA2_copia_nova_e_Ativa_no_destino_com_trilha_propria_e_a_alteracao_da_origem_nao_muda_a_copia()
    {
        var admin = Admin();
        var marca = await CreateAsync(admin, "fabricantes", new { nome = "Marca X", codigo_terceiros = "MX" });

        var resultado = Itens(await ReplicarAsync(admin, "fabricantes", marca, new { empresas = new[] { _seed.Bu2 } }));

        Assert.Equal(["business_unit_id", "codigo", "nome", "resultado", "motivo", "id", "criados"], resultado[0].Keys());
        Assert.Equal(("criado", "BU2"), (resultado[0].GetProperty("resultado").GetString(), resultado[0].GetProperty("codigo").GetString()));
        var copia = Assert.Single(await FabricantesAsync(_seed.Bu2));
        Assert.Equal((resultado[0].GetProperty("id").GetInt32(), "Marca X", "MX", CadastroStatus.Ativo), (copia.Id, copia.Nome, copia.CodigoTerceiros, copia.Status));
        Assert.NotEqual(marca, copia.Id);

        await admin.PatchAsync($"/api/v1/cadastros/fabricantes/{marca}", Http.Body("""{"nome":"Marca X Renomeada"}"""), Ct);
        Assert.Equal("Marca X", (await FabricantesAsync(_seed.Bu2)).Single().Nome);

        var trilha = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "criacao_replica_fabricantes", Ct));
        Assert.Equal((_seed.Bu2, copia.Id, _seed.Admin), (trilha.BusinessUnitId!.Value, trilha.RecordId!.Value, trilha.ActorUserId!.Value));
        var valores = JsonNode.Parse(trilha.NewValues!)!.AsObject();
        Assert.Equal(("BU1", "BU2", marca), (valores["replica_empresa_origem"]!.GetValue<string>(), valores["replica_empresa_destino"]!.GetValue<string>(),
            valores["replica_origem_id"]!.GetValue<int>()));
        // O histórico da cópia começa na criação pela réplica (o da origem não é copiado).
        var historico = (await (await Admin(_seed.Bu2).GetAsync($"/api/v1/cadastros/fabricantes/{copia.Id}/alteracoes", Ct)).JsonAsync()).GetProperty("data");
        Assert.Equal(["create"], historico.EnumerateArray().Select(e => e.GetProperty("type").GetString()));
    }

    [Fact]
    public async Task CA3_falha_em_uma_empresa_nao_desfaz_as_outras_nem_a_origem()
    {
        var extra = await factory.LinkExtraCompanyAsync(_seed.Admin, "Administrador");
        var admin = Admin();
        var tipo = await CreateAsync(admin, "tipos-ativo", new { nome = "Impressora" });
        factory.ReplicaFalhas.Empresas.Add(extra); // dado preparado no teste: a gravação em C falha

        var resultado = Itens(await ReplicarAsync(admin, "tipos-ativo", tipo, new { empresas = new[] { _seed.Bu2, extra } }));

        Assert.Equal([("BU2", "criado", (string?)null), ("EXTRA", "falha", "Não foi possível gravar nesta empresa.")],
            resultado.Select(r => (r.GetProperty("codigo").GetString()!, r.GetProperty("resultado").GetString()!, r.GetProperty("motivo").GetString())));
        Assert.Equal(1, await factory.WithDbAsync(db => db.TiposAtivo.IgnoreQueryFilters().CountAsync(t => t.BusinessUnitId == _seed.Bu2, Ct)));
        Assert.Equal(0, await factory.WithDbAsync(db => db.TiposAtivo.IgnoreQueryFilters().CountAsync(t => t.BusinessUnitId == extra, Ct)));
        Assert.Equal(1, await factory.WithDbAsync(db => db.TiposAtivo.IgnoreQueryFilters().CountAsync(t => t.BusinessUnitId == _seed.Bu1, Ct)));
        Assert.True(await factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.Action == "replica_falha_tipos_ativo" && a.RecordId == tipo, Ct)));
    }

    [Fact]
    public async Task CA4_gravacao_em_outra_empresa_fora_da_replica_e_404_como_na_CTX06()
    {
        var emB = await CreateAsync(Admin(_seed.Bu2), "fabricantes", new { nome = "Marca B" });

        var response = await Admin().PatchAsync($"/api/v1/cadastros/fabricantes/{emB}", Http.Body("""{"nome":"Invasão"}"""), Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Marca B", (await FabricantesAsync(_seed.Bu2)).Single().Nome);
        Assert.True(await factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.Action == "violacao_isolamento" && a.ActorUserId == _seed.Admin, Ct)));
    }

    // ── CAT-03: resultado e trilha ───────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA5_sem_a_acao_incluir_no_destino_nao_permitido_e_nada_e_gravado()
    {
        await factory.GrantAsync("Operador", false, true, false, false, "fabricantes");
        await VincularAsync(_seed.Ana, _seed.Bu2, await PerfilAsync("Consulta B", ("fabricantes", false)));
        var marca = await CreateAsync(Admin(), "fabricantes", new { nome = "Marca X" });

        var resultado = Itens(await ReplicarAsync(factory.ClientFor(_seed.Ana, "ana", _seed.Bu1), "fabricantes", marca, new { empresas = new[] { _seed.Bu2 } }));

        Assert.Equal(("nao_permitido", "Empresa fora da sua administração."), (resultado[0].GetProperty("resultado").GetString(), resultado[0].GetProperty("motivo").GetString()));
        Assert.Empty(await FabricantesAsync(_seed.Bu2));
        var trilha = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "replica_negada_fabricantes", Ct));
        Assert.Equal((_seed.Bu1, marca, "ERROR"), (trilha.BusinessUnitId!.Value, trilha.RecordId!.Value, trilha.Result));
    }

    [Fact]
    public async Task CA5_empresa_Bloqueada_negada_e_CA6_a_trilha_registra_a_tentativa_negada()
    {
        var bloqueada = await EmpresaAsync("BLOQ", EmpresaStatus.Bloqueada);
        await VincularAsync(_seed.Admin, bloqueada, await RoleIdAsync("Administrador"));
        var semVinculo = await EmpresaAsync("DDD");
        var tecnologia = await CreateAsync(Admin(), "tecnologias", new { nome = "Laser" });

        var resultado = Itens(await ReplicarAsync(Admin(), "tecnologias", tecnologia, new { empresas = new[] { bloqueada, semVinculo, _seed.Bu1, 999_999 } }));

        Assert.All(resultado, r => Assert.Equal(("negado", "A empresa não está disponível para a réplica."),
            (r.GetProperty("resultado").GetString(), r.GetProperty("motivo").GetString())));
        Assert.Equal(1, await factory.WithDbAsync(db => db.Tecnologias.IgnoreQueryFilters().CountAsync(Ct))); // só a origem
        var trilha = await factory.WithDbAsync(db => db.AuditLogs.Where(a => a.Action == "replica_negada_tecnologias").OrderBy(a => a.Id).ToListAsync(Ct));
        Assert.Equal(4, trilha.Count);
        var valores = JsonNode.Parse(trilha[1].NewValues!)!.AsObject();
        Assert.Equal(("tecnologias", tecnologia, "Laser", "BU1", "DDD", "negado"), (valores["cadastro"]!.GetValue<string>(), valores["cadastro_id"]!.GetValue<int>(),
            valores["nome"]!.GetValue<string>(), valores["empresa_origem"]!.GetValue<string>(), valores["empresa_destino"]!.GetValue<string>(),
            valores["resultado"]!.GetValue<string>()));
        Assert.Equal(_seed.Admin, trilha[1].ActorUserId);
    }

    [Fact]
    public async Task CA5_cadastro_de_origem_Inativo_nao_e_replicado()
    {
        var admin = Admin();
        var marca = await CreateAsync(admin, "fabricantes", new { nome = "Marca X" });
        await admin.PostJsonAsync($"/api/v1/cadastros/fabricantes/{marca}/inativar", new { justificativa = "x" });

        var response = await admin.PostJsonAsync($"/api/v1/cadastros/fabricantes/{marca}/replicar", new { empresas = new[] { _seed.Bu2 } });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        (await response.JsonAsync()).AssertError("VALIDATION_ERROR", "O fabricante está Inativo e não pode ser replicado.");
        Assert.Empty(await FabricantesAsync(_seed.Bu2));
        (await (await admin.PostJsonAsync($"/api/v1/cadastros/fabricantes/{marca}/replicar", new { empresas = Array.Empty<int>() })).JsonAsync())
            .AssertError("VALIDATION_ERROR", "O fabricante está Inativo e não pode ser replicado.");
    }

    [Fact]
    public async Task Replicar_tambem_para_ao_cadastrar_grava_a_origem_e_as_copias()
    {
        var admin = Admin();
        var destinos = Itens((await (await admin.GetAsync("/api/v1/cadastros/tecnologias/replica/destinos?nome=%20laser%20", Ct)).JsonAsync()).GetProperty("data"));
        Assert.Equal([("BU2", true)], destinos.Select(d => (d.GetProperty("codigo").GetString()!, d.GetProperty("habilitada").GetBoolean())));

        var created = await admin.PostJsonAsync("/api/v1/cadastros/tecnologias", new { nome = "Laser", replicar_para = new[] { _seed.Bu2 } });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var data = (await created.JsonAsync()).AssertSuccess("Tecnologia criada com sucesso.");
        Assert.Equal(["id", "replica"], data.Keys());
        Assert.Equal("criado", data.GetProperty("replica")[0].GetProperty("resultado").GetString());
        Assert.Equal(1, await factory.WithDbAsync(db => db.Tecnologias.IgnoreQueryFilters().CountAsync(t => t.BusinessUnitId == _seed.Bu2 && t.Nome == "Laser", Ct)));
        // Sem a ação incluir na empresa ativa, a lista de destinos do formulário é negada.
        await factory.GrantAsync("Operador", false, true, false, false, "tecnologias");
        Assert.Equal(HttpStatusCode.Forbidden,
            (await factory.ClientFor(_seed.Ana, "ana", _seed.Bu1).GetAsync("/api/v1/cadastros/tecnologias/replica/destinos?nome=x", Ct)).StatusCode);
    }

    [Fact]
    public async Task Empresas_com_este_cadastro_lista_as_outras_empresas_disponiveis_com_o_mesmo_nome()
    {
        var admin = Admin();
        var marca = await CreateAsync(admin, "fabricantes", new { nome = "Marca X" });
        var unico = await CreateAsync(admin, "fabricantes", new { nome = "Só em A" });
        await CreateAsync(Admin(_seed.Bu2), "fabricantes", new { nome = "marca  X" });

        var com = (await (await admin.GetAsync($"/api/v1/cadastros/fabricantes/{marca}/empresas", Ct)).JsonAsync()).AssertSuccess("Empresas com este cadastro carregadas.");
        var sem = (await (await admin.GetAsync($"/api/v1/cadastros/fabricantes/{unico}/empresas", Ct)).JsonAsync()).GetProperty("data");

        Assert.Equal("""[{"business_unit_id":%BU2%,"codigo":"BU2","nome":"Unidade Beta"}]""".Replace("%BU2%", _seed.Bu2.ToString(), StringComparison.Ordinal),
            com.GetRawText());
        Assert.Empty(sem.EnumerateArray());
    }

    // ── CAT-04: Modelo ───────────────────────────────────────────────────────────────────────────────────────────────

    private async Task<int> ModeloOrigemAsync()
    {
        var admin = Admin();
        var fabricante = await CreateAsync(admin, "fabricantes", new { nome = "Dell", codigo_terceiros = "DL" });
        var tecnologia = await CreateAsync(admin, "tecnologias", new { nome = "Notebook" });
        var tipo = await CreateAsync(admin, "tipos-ativo", new { nome = "Computador", codigo_terceiros = "COMP" });
        return await CreateAsync(admin, "modelos-ativo", new
        {
            fabricante_id = fabricante, tecnologia_id = tecnologia, tipo_ativo_id = tipo, nome = "Latitude", part_number = "PN-001",
            codigo_produto = "PRD-1", descricao = "Notebook corporativo",
        });
    }

    private static Dictionary<string, JsonElement> PorEmpresa(JsonElement data) =>
        data.EnumerateArray().ToDictionary(p => p.GetProperty("codigo").GetString()!);

    [Fact]
    public async Task CA1_previa_impedida_pelo_part_number_inativo_disponivel_com_a_dependencia_que_falta_e_impedida_pela_tecnologia_inativa()
    {
        var origem = await ModeloOrigemAsync();
        var extra = await factory.LinkExtraCompanyAsync(_seed.Admin, "Administrador");
        var b = Admin(_seed.Bu2);
        var fB = await CreateAsync(b, "fabricantes", new { nome = "Dell" });
        var tB = await CreateAsync(b, "tecnologias", new { nome = "notebook" });
        var tipoB = await CreateAsync(b, "tipos-ativo", new { nome = "Computador" });
        var mB = await CreateAsync(b, "modelos-ativo", new
        {
            fabricante_id = fB, tecnologia_id = tB, tipo_ativo_id = tipoB, nome = "Antigo", part_number = "pn-001", codigo_produto = "OUTRO",
        });
        await b.PostJsonAsync($"/api/v1/cadastros/modelos-ativo/{mB}/inativar", new { justificativa = "x" });
        await b.PostJsonAsync($"/api/v1/cadastros/tecnologias/{tB}/inativar", new { justificativa = "x" });

        var previa = PorEmpresa((await (await Admin().GetAsync($"/api/v1/cadastros/modelos-ativo/{origem}/replica/previa", Ct)).JsonAsync())
            .AssertSuccess("Prévia da réplica carregada."));

        Assert.Equal(["business_unit_id", "codigo", "nome", "disponivel", "impedimentos", "cria"], previa["BU2"].Keys());
        Assert.False(previa["BU2"].GetProperty("disponivel").GetBoolean());
        Assert.Equal(["Part Number já existe, porém inativo", "Tecnologia inativa no destino"],
            previa["BU2"].GetProperty("impedimentos").EnumerateArray().Select(i => i.GetString()));
        Assert.True(previa["EXTRA"].GetProperty("disponivel").GetBoolean());
        Assert.Equal(extra, previa["EXTRA"].GetProperty("business_unit_id").GetInt32());
        Assert.Equal(["cria Fabricante Dell", "cria Tecnologia Notebook", "cria Tipo de Ativo Computador"],
            previa["EXTRA"].GetProperty("cria").EnumerateArray().Select(i => i.GetString()));
    }

    [Fact]
    public async Task CA2_dependencias_criadas_com_a_confirmacao_e_o_tipo_ativo_compativel_reaproveitado()
    {
        var origem = await ModeloOrigemAsync();
        var extra = await factory.LinkExtraCompanyAsync(_seed.Admin, "Administrador");
        var tipoB = await CreateAsync(Admin(_seed.Bu2), "tipos-ativo", new { nome = " computador " }); // mesmo nome, Ativo, sem Código de Terceiros
        var admin = Admin();

        var semConfirmar = Itens(await ReplicarAsync(admin, "modelos-ativo", origem, new { empresas = new[] { extra } }));
        Assert.Equal(("impedido", "Confirme a criação das dependências que faltam no destino."),
            (semConfirmar[0].GetProperty("resultado").GetString(), semConfirmar[0].GetProperty("motivo").GetString()));
        Assert.Empty(await FabricantesAsync(extra));

        var resultado = PorEmpresa(await ReplicarAsync(admin, "modelos-ativo", origem,
            new { empresas = new[] { _seed.Bu2, extra }, confirmar_dependencias = true }));

        Assert.Equal("criado", resultado["EXTRA"].GetProperty("resultado").GetString());
        Assert.Equal(["Fabricante Dell", "Tecnologia Notebook", "Tipo de Ativo Computador"],
            resultado["EXTRA"].GetProperty("criados").EnumerateArray().Select(c => c.GetString()));
        var fabricanteC = Assert.Single(await FabricantesAsync(extra));
        Assert.Equal(("Dell", "DL", CadastroStatus.Ativo), (fabricanteC.Nome, fabricanteC.CodigoTerceiros, fabricanteC.Status));
        var modeloC = await factory.WithDbAsync(db => db.ModelosAtivo.IgnoreQueryFilters().SingleAsync(m => m.BusinessUnitId == extra, Ct));
        Assert.Equal((CadastroStatus.Ativo, "PN-001", "PRD-1", fabricanteC.Id, "Notebook corporativo"),
            (modeloC.Status, modeloC.PartNumber, modeloC.CodigoTerceiros, modeloC.FabricanteId, modeloC.Descricao));

        // Em B o Tipo de Ativo com o mesmo nome, Ativo e sem código, é reaproveitado (nenhum outro criado).
        Assert.Equal(["Fabricante Dell", "Tecnologia Notebook"], resultado["BU2"].GetProperty("criados").EnumerateArray().Select(c => c.GetString()));
        var modeloB = await factory.WithDbAsync(db => db.ModelosAtivo.IgnoreQueryFilters().SingleAsync(m => m.BusinessUnitId == _seed.Bu2, Ct));
        Assert.Equal(tipoB, modeloB.TipoAtivoId);
        Assert.Equal(1, await factory.WithDbAsync(db => db.TiposAtivo.IgnoreQueryFilters().CountAsync(t => t.BusinessUnitId == _seed.Bu2, Ct)));

        // Trilha própria em cada destino e o evento da criação na empresa de destino.
        Assert.Equal(2, await factory.WithDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == "criacao_replica_modelos_ativo", Ct)));
        Assert.Contains(await factory.WithDbAsync(db => db.DomainEvents.Where(e => e.EventType == "modelo_ativo.criado").Select(e => e.BusinessUnitId).ToListAsync(Ct)),
            bu => bu == extra);
    }

    [Fact]
    public async Task CA2_sem_a_acao_incluir_em_fabricantes_no_destino_a_empresa_fica_impedida_por_permissao()
    {
        var origem = await ModeloOrigemAsync();
        await factory.GrantAsync("Operador", false, true, false, false, "modelos_ativo");
        await VincularAsync(_seed.Ana, _seed.Bu2,
            await PerfilAsync("Modelos B", ("modelos_ativo", true), ("tecnologias", true), ("tipos_ativo", true), ("fabricantes", false)));

        var previa = PorEmpresa((await (await factory.ClientFor(_seed.Ana, "ana", _seed.Bu1)
            .GetAsync($"/api/v1/cadastros/modelos-ativo/{origem}/replica/previa", Ct)).JsonAsync()).GetProperty("data"));

        Assert.False(previa["BU2"].GetProperty("disponivel").GetBoolean());
        Assert.Equal(["Sem permissão para incluir Fabricante no destino"], previa["BU2"].GetProperty("impedimentos").EnumerateArray().Select(i => i.GetString()));
    }

    [Fact]
    public async Task Previa_impedida_pelo_codigo_de_terceiros_diferente_e_pelo_codigo_do_produto_existente()
    {
        var origem = await ModeloOrigemAsync();
        var b = Admin(_seed.Bu2);
        await CreateAsync(b, "fabricantes", new { nome = "DELL", codigo_terceiros = "XX" });
        var f = await CreateAsync(b, "fabricantes", new { nome = "HP" });
        var t = await CreateAsync(b, "tecnologias", new { nome = "Notebook" });
        var ta = await CreateAsync(b, "tipos-ativo", new { nome = "Outro" });
        await CreateAsync(b, "modelos-ativo", new { fabricante_id = f, tecnologia_id = t, tipo_ativo_id = ta, nome = "X", part_number = "PN-X", codigo_produto = "prd-1" });

        var previa = PorEmpresa((await (await Admin().GetAsync($"/api/v1/cadastros/modelos-ativo/{origem}/replica/previa", Ct)).JsonAsync()).GetProperty("data"));

        Assert.Equal(["Código do Produto já existe", "Fabricante com Código de Terceiros diferente no destino"],
            previa["BU2"].GetProperty("impedimentos").EnumerateArray().Select(i => i.GetString()));
        Assert.Equal(["cria Tipo de Ativo Computador"], previa["BU2"].GetProperty("cria").EnumerateArray().Select(i => i.GetString()));
    }

    [Fact]
    public async Task CA3_modelo_com_ativos_replicado_sem_copiar_nenhum_ativo()
    {
        var origem = await ModeloOrigemAsync();
        await factory.WithDbAsync(async db =>
        {
            db.Ativos.AddRange(
                new Ativo { BusinessUnitId = _seed.Bu1, Descricao = "Ativo 1", ModeloId = origem },
                new Ativo { BusinessUnitId = _seed.Bu1, Descricao = "Ativo 2", ModeloId = origem, Status = AtivoStatus.Baixado });
            return await db.SaveChangesAsync(Ct);
        });

        var resultado = Itens(await ReplicarAsync(Admin(), "modelos-ativo", origem, new { empresas = new[] { _seed.Bu2 }, confirmar_dependencias = true }));

        Assert.Equal("criado", resultado[0].GetProperty("resultado").GetString());
        Assert.Equal(0, await factory.WithDbAsync(db => db.Ativos.IgnoreQueryFilters().CountAsync(a => a.BusinessUnitId == _seed.Bu2, Ct)));
        Assert.Equal(2, await factory.WithDbAsync(db => db.Ativos.IgnoreQueryFilters().CountAsync(Ct)));
    }

    [Fact]
    public async Task Modelo_de_origem_Inativo_ou_sem_part_number_nao_e_replicado()
    {
        var origem = await ModeloOrigemAsync();
        var admin = Admin();
        await admin.PostJsonAsync($"/api/v1/cadastros/modelos-ativo/{origem}/inativar", new { justificativa = "x" });

        (await (await admin.GetAsync($"/api/v1/cadastros/modelos-ativo/{origem}/replica/previa", Ct)).JsonAsync())
            .AssertError("VALIDATION_ERROR", "O modelo está Inativo e não pode ser replicado.");

        var legado = await factory.WithDbAsync(async db =>
        {
            var fabricante = await db.Fabricantes.Where(f => f.BusinessUnitId == _seed.Bu1).Select(f => f.Id).FirstAsync(Ct);
            var tipo = await db.TiposAtivo.Where(t => t.BusinessUnitId == _seed.Bu1).Select(t => t.Id).FirstAsync(Ct);
            var modelo = new ModeloAtivo { BusinessUnitId = _seed.Bu1, FabricanteId = fabricante, TipoAtivoId = tipo, Nome = "Sem PN" };
            db.ModelosAtivo.Add(modelo);
            await db.SaveChangesAsync(Ct);
            return modelo.Id;
        });
        var response = await admin.PostJsonAsync($"/api/v1/cadastros/modelos-ativo/{legado}/replicar", new { empresas = new[] { _seed.Bu2 } });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        (await response.JsonAsync()).AssertError("VALIDATION_ERROR", "O modelo precisa ter Part Number e Código do Produto para ser replicado.");
        Assert.Equal(0, await factory.WithDbAsync(db => db.ModelosAtivo.IgnoreQueryFilters().CountAsync(m => m.BusinessUnitId == _seed.Bu2, Ct)));
    }
}
