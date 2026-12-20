using Microsoft.Extensions.Options;

namespace Genesis.Api.Infrastructure.Auth;

/// <summary>
/// Refuses to start outside Development when the issuer or its key set is not served over HTTPS: the key fetch would
/// otherwise fail on the first token and every authenticated call would answer 500.
/// </summary>
internal sealed class AuthOptionsValidator(IHostEnvironment environment) : IValidateOptions<AuthOptions>
{
    public ValidateOptionsResult Validate(string? name, AuthOptions options)
    {
        if (environment.IsDevelopment())
        {
            return ValidateOptionsResult.Success;
        }

        var failures = new List<string>();
        if (!IsHttps(options.Issuer))
        {
            failures.Add($"{nameof(AuthOptions.Issuer)} must be an https:// URL outside Development.");
        }

        if (!IsHttps(options.JwksUrl))
        {
            failures.Add($"{nameof(AuthOptions.JwksUrl)} must be an https:// URL outside Development.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static bool IsHttps(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
}
