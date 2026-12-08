using FluentValidation;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Contratos;

/// <summary>
/// Regras de campo da inclusão (createContrato do Node), na mesma ordem e parando no primeiro erro: projeto informado
/// (verdadeiro no JavaScript) e número. O tipo (sem campo no erro), o projeto válido, a unicidade do número e o período são
/// conferidos em seguida pelo service, na ordem do Node.
/// </summary>
public sealed class CreateContratoValidator : AbstractValidator<CreateContratoInput>
{
    public CreateContratoValidator()
    {
        ClassLevelCascadeMode = CascadeMode.Stop;
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.ProjetoId).Must(id => NodeCompat.IsTruthy(id)).WithMessage(ContratoMessages.ProjetoRequired).OverridePropertyName("projeto_id");
        RuleFor(x => x.NumeroContrato).Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage(ContratoMessages.NumeroRequired)
            .OverridePropertyName("numero_contrato");
    }

    /// <summary><c>(tipo || '').trim().toUpperCase()</c>.</summary>
    public static string Normalize(string? tipo) => (tipo ?? string.Empty).Trim().ToUpperInvariant();
}
