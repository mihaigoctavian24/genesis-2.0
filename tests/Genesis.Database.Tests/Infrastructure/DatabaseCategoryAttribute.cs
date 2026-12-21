using Xunit.v3;

namespace Genesis.Database.Tests.Infrastructure;

/// <summary>Assembly-level trait <c>Category=Database</c> so the Docker-free CI job can exclude the whole project.</summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class DatabaseCategoryAttribute : Attribute, ITraitAttribute
{
    public IReadOnlyCollection<KeyValuePair<string, string>> GetTraits() =>
        [new KeyValuePair<string, string>("Category", "Database")];
}
