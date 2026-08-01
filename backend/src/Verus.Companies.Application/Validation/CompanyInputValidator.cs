using Verus.Companies.Application.Common;
using Verus.Companies.Domain.ValueObjects;

namespace Verus.Companies.Application.Validation;

/// <summary>
/// Turns raw strings into validated value objects, collecting every failure rather
/// than stopping at the first. A form with two bad fields should tell the user
/// about both in one round trip.
/// </summary>
public static class CompanyInputValidator
{
    public sealed record ValidatedInput(CompanyName Name, WebsiteUrl Website);

    public static Result<ValidatedInput> Validate(string? name, string? websiteUrl)
    {
        var errors = new List<Error>(2);

        if (!CompanyName.TryCreate(name, out var companyName, out var nameError))
        {
            errors.Add(Error.Validation(nameError!, "name"));
        }

        if (!WebsiteUrl.TryCreate(websiteUrl, out var website, out var urlError))
        {
            errors.Add(Error.Validation(urlError!, "websiteUrl"));
        }

        return errors.Count > 0
            ? Result<ValidatedInput>.Failure(errors)
            : Result<ValidatedInput>.Success(new ValidatedInput(companyName!, website!));
    }
}
