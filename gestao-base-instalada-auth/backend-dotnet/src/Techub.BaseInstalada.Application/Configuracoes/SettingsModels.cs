using System.Text.Json;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Configuracoes;

/// <summary>Mensagens do SmtpController, SecurityController e LdapController do Node (as do LDAP sem acento, como lá).</summary>
public static class SettingsMessages
{
    public const string CamposObrigatorios = "Campos obrigatórios ausentes.";

    public const string SmtpCarregado = "Configurações de SMTP carregadas.";
    public const string SmtpCarregarErro = "Erro ao carregar SMTP.";
    public const string SmtpAtualizado = "Configurações de SMTP atualizadas com sucesso.";
    public const string SmtpAtualizarErro = "Erro ao atualizar SMTP.";
    public const string SmtpTesteObrigatorios = "Campos obrigatórios para teste ausentes (host, porta, fromEmail, destino).";
    public const string SmtpTesteFalhou = "Falha ao testar conexão SMTP.";

    public static string SmtpTesteOk(string target) => $"Conexão SMTP estabelecida. E-mail de teste enviado com sucesso para {target}.";

    public const string SegurancaCarregada = "Parâmetros de segurança carregados.";
    public const string SegurancaCarregarErro = "Erro ao carregar parâmetros de segurança.";
    public const string SegurancaAtualizada = "Parâmetros de segurança atualizados com sucesso.";
    public const string SegurancaAtualizarErro = "Erro ao atualizar segurança.";
    public const string JwtForaDoLimite = "JWT_EXPIRATION_MINUTES deve ser entre 1 e 1440 minutos.";
    public const string InatividadeForaDoLimite = "SESSION_INACTIVITY_MINUTES deve ser entre 5 e 480 minutos.";

    public const string LdapCarregado = "Configuracoes de AD/LDAP carregadas.";
    public const string LdapCarregarErro = "Erro ao carregar configuracoes de AD/LDAP.";
    public const string LdapObrigatorios = "Campos obrigatorios ausentes.";
    public const string LdapTesteObrigatorios = "URL, usuario e senha LDAP sao obrigatorios para o teste.";
    public const string LdapTesteOk = "Teste de autenticacao/comunicacao LDAP executado com sucesso.";
    public const string LdapTesteFalhou = "Falha no teste LDAP.";
    public const string LdapTesteErro = "Erro ao testar autenticacao LDAP.";
    public const string LdapCredenciaisObrigatorias = "Usuario e senha LDAP sao obrigatorios para salvar a configuracao.";
    public const string LdapAtualizado = "Configuracoes de AD/LDAP atualizadas com sucesso.";
    public const string LdapAtualizarErro = "Erro ao atualizar configuracoes de AD/LDAP.";

    public static string LdapSalvarFalhou(string? error) =>
        $"Nao foi possivel salvar. O teste LDAP falhou: {(string.IsNullOrEmpty(error) ? "erro desconhecido" : error)}";

    /// <summary>A senha nunca sai na leitura; enviada de volta igual, mantém a gravada.</summary>
    public const string MaskedPassword = "********";
}

/// <summary>
/// Corpo livre das telas de configuração (o <c>const { ... } = req.body</c> do Node): cada campo como veio (ausente = nulo). As conversões
/// seguem o JavaScript — verdade (<c>!x</c>), <c>String(x)</c>, <c>Number(x)</c>, <c>x === true</c>, <c>x !== false</c>.
/// </summary>
public sealed class SettingsBody(IReadOnlyDictionary<string, JsonElement> fields)
{
    public JsonElement? this[string name] => fields.TryGetValue(name, out var value) ? value : null;

    public bool IsTruthy(string name) => NodeCompat.IsTruthy(this[name]);

    /// <summary><c>String(x)</c> (campo já conferido pelo controller: texto, número, booleano ou null).</summary>
    public string Text(string name) => this[name] is { } value ? JsValues.ToJsString(value) ?? string.Empty : "undefined";

    /// <summary><c>String(x || '')</c>.</summary>
    public string TextOrEmpty(string name) => IsTruthy(name) ? Text(name) : string.Empty;

    /// <summary><c>Number(x)</c>: ausente = NaN; null/false = 0; true = 1; texto pelo <c>Number()</c> do JavaScript.</summary>
    public double Number(string name) => this[name] switch
    {
        null => double.NaN,
        { ValueKind: JsonValueKind.Null or JsonValueKind.False } => 0,
        { ValueKind: JsonValueKind.True } => 1,
        { ValueKind: JsonValueKind.Number } n => n.GetDouble(),
        { ValueKind: JsonValueKind.String } s => NodeCompat.JsNumber(s.GetString()),
        _ => double.NaN,
    };

    /// <summary><c>x === true</c>.</summary>
    public bool IsTrue(string name) => this[name] is { ValueKind: JsonValueKind.True };

    /// <summary><c>x !== false</c>.</summary>
    public bool IsNotFalse(string name) => this[name] is not { ValueKind: JsonValueKind.False };

    /// <summary>O valor como veio, para a trilha (ausente = a chave não entra, o <c>undefined</c> do <c>JSON.stringify</c>).</summary>
    public bool Has(string name) => fields.ContainsKey(name);

    /// <summary>
    /// <c>isUsableSubmittedSecret</c> (<c>utils/sensitiveData.ts</c> do Node de 30/11): a senha digitada só vale se for texto não vazio e diferente
    /// da máscara "********"; vazia, mascarada ou de outro tipo = nula (usar a gravada).
    /// </summary>
    public string? UsableSecret(string name) =>
        this[name] is { ValueKind: JsonValueKind.String } value && value.GetString() is { Length: > 0 } text && text != SettingsMessages.MaskedPassword
            ? text
            : null;
}

/// <summary>Leitura dos booleanos de <c>system_configs</c> para a tela de LDAP (o <c>readConfigBoolean</c> do LdapController do Node de 30/11).</summary>
public static class ConfigBoolean
{
    /// <summary>"0", "false", "no", "off" e vazio (aparado, sem caixa) = falso; o resto = verdadeiro. Antes só "false" valia falso.</summary>
    public static bool Read(string? value) =>
        NodeCompat.JsTrim(value ?? string.Empty).ToLowerInvariant() is not ("0" or "false" or "no" or "off" or "");
}

/// <summary>GET /api/settings/security: os três parâmetros (<c>parseInt</c>; NaN = <c>null</c> no JSON) e a senha forte (<c>=== 'true'</c>).</summary>
public sealed record SecuritySettingsDto(double? JwtExpirationMinutes, double? SessionInactivityMinutes, bool EnforceStrongPassword);
