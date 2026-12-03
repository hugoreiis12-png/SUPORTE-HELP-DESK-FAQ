using Comprove.HelpDesk.Contracts.Http;
using Comprove.HelpDesk.Domain.ValueObjects;
using FluentValidation;

namespace Comprove.HelpDesk.Api.Validation;

public sealed class UpdateProfileRequestValidator : AbstractValidator<UpdateProfileRequest>
{
    private const int MinNameLength = 3;
    private const int MaxNameLength = 120;

    public UpdateProfileRequestValidator()
    {
        RuleFor(request => request.Name)
            .Must(name => name is not null && name.Trim().Length is >= MinNameLength and <= MaxNameLength)
            .WithMessage($"Nome obrigatório, com {MinNameLength} a {MaxNameLength} caracteres.");

        RuleFor(request => request.Phone)
            .Must(phone => PhoneNumber.Normalize(phone) is not null)
            .WithMessage("Celular inválido. Informe o DDD e o número.");
    }
}
