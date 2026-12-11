namespace YoFi.V3.Controllers.Seeding;

/// <summary>Configuration for one startup sample-data seed item.</summary>
public sealed class SampleDataSeedOptions
{
    /// <summary>Public key of the tenant to receive bundled sample data.</summary>
    public Guid Key { get; init; }
}
