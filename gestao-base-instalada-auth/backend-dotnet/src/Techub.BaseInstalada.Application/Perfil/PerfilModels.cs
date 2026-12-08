using System.Text.Json.Serialization;

namespace Techub.BaseInstalada.Application.Perfil;

/// <summary>Mensagens do ProfileController, UserPreferencesService, ProfilePhotoService e ListPreferencesService do Node.</summary>
public static class PerfilMessages
{
    // Preferências de interface
    public const string PreferenciasSalvas = "Preferências salvas.";
    public const string PreferenciasErro = "Erro ao salvar as preferências.";
    public const string MenuLayoutInvalido = "Posição do menu inválida. Use \"side\" ou \"top\".";
    public const string TemaInvalido = "Tema inválido. Use \"light\", \"dark\" ou \"system\".";
    public const string InformeUmaPreferencia = "Informe ao menos uma preferência: menuLayout, theme ou menuColor.";

    public static string CorInvalida => $"Cor do menu inválida. Use {string.Join(", ", Acesso.InterfacePreferencesDto.MenuColors)}.";

    public static string CampoNaoReconhecido(IEnumerable<string> keys) => $"Campo não reconhecido: {string.Join(", ", keys)}.";

    // Foto do perfil
    public const string SemFoto = "Sem foto do perfil.";
    public const string FotoCarregarErro = "Erro ao carregar a foto do perfil.";
    public const string FotoSalva = "Foto do perfil salva.";
    public const string FotoSalvarErro = "Erro ao salvar a foto do perfil.";
    public const string FotoRemovida = "Foto do perfil removida.";
    public const string FotoRemoverErro = "Erro ao remover a foto do perfil.";
    public const string EnvieImagem = "Envie a imagem da foto.";
    public const string FormatoNaoAceito = "Formato não aceito. Envie uma imagem JPG, PNG ou WebP.";
    public const string ImagemVazia = "A imagem está vazia.";
    public const string ImagemGrande = "A imagem deve ter no máximo 200 KB depois do recorte.";
    public const string NaoEImagem = "O arquivo não é uma imagem JPG, PNG ou WebP válida.";
    public const string TipoNaoCorresponde = "O conteúdo da imagem não corresponde ao tipo informado.";
    public const string ImagemComMetadados = "A imagem contém metadados (ex.: localização). Envie a imagem recortada pela tela.";

    // Preferências de tabela e filtros salvos
    public const string TabelasCarregarErro = "Erro ao carregar as preferências das tabelas.";
    public const string TabelaSalva = "Preferências da tabela salvas.";
    public const string TabelaSalvarErro = "Erro ao salvar as preferências da tabela.";
    public const string IdentificadorInvalido = "Identificador inválido: use letras minúsculas, números e hífen (até 60).";
    public const string InformeColunas = "Informe a lista de colunas ocultas.";
    public const string ColunasInvalidas = "Lista de colunas ocultas inválida.";
    public const string DensidadeInvalida = "Densidade inválida. Use \"comfortable\" ou \"compact\".";
    public const string FiltrosCarregarErro = "Erro ao carregar os filtros salvos.";
    public const string FiltroSalvo = "Filtro salvo.";
    public const string FiltroSalvarErro = "Erro ao salvar o filtro.";
    public const string FiltroAtualizado = "Filtro atualizado.";
    public const string FiltroAtualizarErro = "Erro ao atualizar o filtro.";
    public const string FiltroExcluido = "Filtro excluído.";
    public const string FiltroExcluirErro = "Erro ao excluir o filtro.";
    public const string FiltroNaoEncontrado = "Filtro salvo não encontrado.";
    public const string InformeNomeFiltro = "Informe o nome do filtro.";
    public const string NomeFiltroLongo = "O nome do filtro deve ter no máximo 60 caracteres.";
    public const string FiltroGrande = "Filtro grande demais para salvar.";
    public const string PadraoInvalido = "Valor inválido para \"padrão da tela\".";
    public const string FiltroDuplicado = "Já existe um filtro com este nome nesta tela.";

    public static string LimiteConta => $"Limite de {ListPreferences.SavedFiltersPerAccount} filtros salvos na conta. Exclua algum para salvar outro.";

    public static string LimiteTela => $"Limite de {ListPreferences.SavedFiltersPerScreen} filtros salvos nesta tela. Exclua algum para salvar outro.";
}

/// <summary>Foto do perfil: só a versão (resposta do PUT e o <c>photo</c> do /auth/me).</summary>
public sealed record PhotoVersionDto([property: JsonPropertyName("version")] string Version);

/// <summary>Foto gravada (GET /auth/me/photo): tipo, bytes e versão (ETag).</summary>
public sealed record StoredPhoto(string MimeType, byte[] Content, string Version);

/// <summary>Imagem validada do PUT /auth/me/photo.</summary>
public sealed record ParsedPhoto(string MimeType, byte[] Content);

/// <summary>Preferência de uma tabela: <c>{ hiddenColumns, density }</c>.</summary>
public sealed record TablePreferenceDto(
    [property: JsonPropertyName("hiddenColumns")] IReadOnlyList<string> HiddenColumns,
    [property: JsonPropertyName("density")] string Density);

/// <summary>Filtro salvo: <c>{ id, screenKey, name, query, isDefault }</c>.</summary>
public sealed record SavedFilterDto(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("screenKey")] string ScreenKey,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("query")] string Query,
    [property: JsonPropertyName("isDefault")] bool IsDefault);

/// <summary>Campos do filtro salvo já validados (<c>parseSavedFilterInput</c>); nulo = não enviado (alteração parcial).</summary>
public sealed record SavedFilterInput(string? Name, string? Query, bool? IsDefault);
