using System.Text.Json.Serialization;

namespace Genesis.Api.Infrastructure.Http;

public static class JsonSetup
{
    /// <summary>
    /// The request and response JSON rules of the API, shared by body binding and the generated OpenAPI document. A body
    /// that omits a constructor parameter without a default value, or sends <c>null</c> for a non-nullable member, fails
    /// to bind and answers 400 <c>request.malformed</c> instead of reaching the handler with a default value (a missing
    /// date would otherwise become <c>0001-01-01</c>). Optional members are the ones the contract records give a default.
    /// Numbers are strict: an integer travels as a JSON number only, never as a numeric string (the web defaults allow
    /// reading numbers from strings), so the contract types every integer, week lists and week masks included, as
    /// <c>integer</c> alone.
    /// </summary>
    public static IServiceCollection AddGenesisJson(this IServiceCollection services) =>
        services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.RespectRequiredConstructorParameters = true;
            options.SerializerOptions.RespectNullableAnnotations = true;
            options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
        });
}
