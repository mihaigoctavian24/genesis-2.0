using Genesis.Auth.Tests.Infrastructure;

namespace Genesis.Auth.Tests;

/// <summary>One API on the fixed port serves every stack test, so those tests run one after another in one collection.</summary>
[CollectionDefinition(Name)]
public sealed class LocalSupabaseAuth : ICollectionFixture<AuthStackFixture>
{
    public const string Name = "Local Auth stack";
}
