using YoFi.V3.Application.Dto;

namespace YoFi.V3.Application.Services;

/// <summary>Startup-only sample-data seeding operation for the established current tenant.</summary>
public interface ISampleDataSeedService
{
    /// <summary>Seeds the current tenant from the bundled sample catalog when it has no transactions.</summary>
    /// <param name="cancellationToken">Token observed before counting and passed to persistence.</param>
    /// <returns>The seeded or already-existing outcome.</returns>
    Task<SampleDataSeedResultDto> SeedAsync(CancellationToken cancellationToken = default);
}
