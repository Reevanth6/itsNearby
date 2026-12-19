using System.Reflection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// The shared database's tests run one at a time. <see cref="OutboxDispatcherTests"/> marks every pending outbox event
/// published before each test (architect hook review of ST-053 b0b), which is safe only while no other test can write
/// or dispatch at the same moment (CS-48). xUnit runs one collection's tests in turn, so every test class that takes
/// the <see cref="PostgresFixture"/> must be in <see cref="PostgresCollection"/>. A class is one with a test method of
/// its own or inherited (<c>[Theory]</c> derives from <c>[Fact]</c>) and a constructor that takes the fixture; xUnit
/// gives a fixture only through a constructor, so a class that reaches the database by another way is not found.
/// </summary>
public sealed class PostgresCollectionTests
{
    [Fact]
    public void Every_test_class_on_the_shared_database_is_in_the_one_serial_collection()
    {
        var outside = typeof(PostgresCollectionTests).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false })
            .Where(type => type.GetConstructors().Any(constructor =>
                constructor.GetParameters().Any(parameter =>
                    parameter.ParameterType.IsAssignableTo(typeof(PostgresFixture)))))
            .Where(type => type.GetMethods().Any(method => method.GetCustomAttribute<FactAttribute>() is not null))
            // The concrete class carries [Collection] itself, as every one does today: a stricter rule than xUnit's.
            .Where(type => !type.CustomAttributes.Any(attribute =>
                attribute.AttributeType == typeof(CollectionAttribute)
                && Equals(attribute.ConstructorArguments[0].Value, PostgresCollection.Name)))
            .Select(type => type.Name)
            .ToList();

        Assert.Empty(outside);
    }
}
