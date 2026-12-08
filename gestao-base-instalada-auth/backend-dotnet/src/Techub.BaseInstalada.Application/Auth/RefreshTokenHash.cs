using System.Security.Cryptography;
using System.Text;

namespace Techub.BaseInstalada.Application.Auth;

/// <summary>
/// Hash do refresh token gravado em <c>refresh_tokens.token_hash</c>: <c>"sha256:"</c> + hex minúsculo do SHA-256 do token
/// INTEIRO em UTF-8 — idêntico ao <c>hashRefreshToken</c> do AuthService do Node. Antes era bcrypt, que só lê os 72
/// primeiros bytes (o JWT tem ~200: o hash cobria quase só o cabeçalho). A busca é direta
/// (<c>WHERE user_id = ? AND token_hash = ?</c>); registros antigos (<c>$2…</c>) nunca casam e a migration de dados do Node
/// <c>20261127150000</c> os apaga — quem estava logado entra de novo uma vez.
/// </summary>
public static class RefreshTokenHash
{
    public const string Prefix = "sha256:";

    public static string Compute(string token) =>
        Prefix + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
