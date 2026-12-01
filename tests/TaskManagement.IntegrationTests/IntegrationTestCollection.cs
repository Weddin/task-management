using TaskManagement.IntegrationTests.Fixture;

namespace TaskManagement.IntegrationTests;

/// <summary>
/// Marks the classes that share <see cref="IntegrationTestFixture"/>. A xunit collection runs its
/// tests one after another, which keeps the shared test database and the shared event queue free of
/// concurrent interference.
/// </summary>
[CollectionDefinition(Name)]
public sealed class IntegrationTestCollection : ICollectionFixture<IntegrationTestFixture>
{
    /// <summary>Name every integration test class is collected under.</summary>
    public const string Name = "integration";
}
