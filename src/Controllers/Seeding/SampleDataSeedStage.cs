using Microsoft.Extensions.DependencyInjection;
using NuxtIdentity.Core.Abstractions;
using YoFi.V3.Application.Dto;
using YoFi.V3.Application.Services;
using YoFi.V3.Controllers.Tenancy.Context;
using YoFi.V3.Entities.Tenancy.Exceptions;

namespace YoFi.V3.Controllers.Seeding;

/// <summary>Binds deployment sample-data items and maps startup seeding outcomes to NuxtIdentity seed results.</summary>
public sealed class SampleDataSeedStage(IServiceScopeFactory scopeFactory) : ISeedStage
{
    string ISeedStage.Name => "SampleData";
    int ISeedStage.Order => 2;

    async Task ISeedStage.SeedAsync(ISeedGroupContext group, CancellationToken cancellationToken)
    {
        foreach (var item in group.Items<SampleDataSeedOptions>("SampleData"))
        {
            var key = item.Value.Key;
            await group.RunAsync(item, "sampleData", key.ToString("D"), async () =>
            {
                if (key == Guid.Empty)
                {
                    return SeedResult.Failure("Tenant key must be non-empty. Please check this placeholder value.");
                }

                using var scope = scopeFactory.CreateScope();
                var tenantContext = scope.ServiceProvider.GetRequiredService<TenantContext>();

                try
                {
                    await tenantContext.SetCurrentTenantAsync(key);
                }
                catch (TenantNotFoundException)
                {
                    return SeedResult.Failure("Tenant not found.");
                }

                var seedService = scope.ServiceProvider.GetRequiredService<ISampleDataSeedService>();
                var result = await seedService.SeedAsync(cancellationToken);

                return result.Status switch
                {
                    SampleDataSeedStatus.Seeded => SeedResult.Success(),
                    SampleDataSeedStatus.AlreadyExists =>
                        SeedResult.AlreadyExists("Tenant already has transactions."),
                    _ => throw new InvalidOperationException($"Unsupported sample-data seed status '{result.Status}'.")
                };
            });
        }
    }
}
