using Microsoft.AspNetCore.Http;

namespace Genesis.ArchitectureTests.Fixtures;

/// <summary>Planted violation: a type that depends on ASP.NET Core, used to prove the architecture rules fail.</summary>
public class InfrastructureViolation
{
    public static string PathOf(HttpContext context) => context.Request.Path.Value ?? string.Empty;
}
