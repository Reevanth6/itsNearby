namespace ItsNearby.SharedKernel;

/// <summary>UUIDv7 (time-ordered) ids for index locality (ADR-02, DB-00.1).</summary>
public interface IIdGenerator { Guid NewId(); }

public sealed class UuidV7Generator : IIdGenerator
{
    public Guid NewId() => Guid.CreateVersion7();
}

public interface IClock { DateTimeOffset UtcNow { get; } }

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
