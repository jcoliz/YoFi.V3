using Microsoft.Extensions.DependencyInjection;
using Moq;
using NuxtIdentity.Core.Abstractions;
using YoFi.V3.Application.Dto;
using YoFi.V3.Application.Services;
using YoFi.V3.Controllers.Extensions;
using YoFi.V3.Controllers.Seeding;
using YoFi.V3.Controllers.Tenancy.Context;
using YoFi.V3.Entities.Tenancy.Models;
using YoFi.V3.Entities.Tenancy.Providers;

namespace YoFi.V3.Tests.Unit.Controllers.Seeding;

[TestFixture]
public class SampleDataSeedStageTests
{
    [Test]
    public void Metadata_UsesSampleDataNameAndTenantSeedOrder()
    {
        var stage = (ISeedStage)new SampleDataSeedStage(Mock.Of<IServiceScopeFactory>());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(stage.Name, Is.EqualTo("SampleData"));
            Assert.That(stage.Order, Is.EqualTo(2));
        }
    }

    [Test]
    public async Task EmptyTenantKey_ReturnsFailureWithoutResolvingSeedService()
    {
        var scopeFactory = new Mock<IServiceScopeFactory>(MockBehavior.Strict);
        var stage = new SampleDataSeedStage(scopeFactory.Object);
        var group = new FakeSeedGroup<SampleDataSeedOptions>(
            [new(new SampleDataSeedOptions(), "Deployment:SampleData:0", null)]);

        await ((ISeedStage)stage).SeedAsync(group, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(group.Results, Has.Count.EqualTo(1));
            Assert.That(group.Results.Single().Reason, Does.Contain("placeholder"));
        }
        scopeFactory.VerifyNoOtherCalls();
    }

    [Test]
    public async Task UnknownTenantKey_ReturnsFailureWithoutCallingSeedService()
    {
        var key = Guid.NewGuid();
        var tenantRepository = new Mock<ITenantRepository>();
        tenantRepository.Setup(repository => repository.GetTenantByKeyAsync(key)).ReturnsAsync((Tenant?)null);
        var tenantContext = new TenantContext(tenantRepository.Object);
        var seedService = new Mock<ISampleDataSeedService>(MockBehavior.Strict);
        var (stage, scopes) = CreateStage(tenantContext, seedService.Object);
        var group = new FakeSeedGroup<SampleDataSeedOptions>(
            [new(new SampleDataSeedOptions { Key = key }, "Deployment:SampleData:0", null)]);

        await ((ISeedStage)stage).SeedAsync(group, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(group.Results.Single().Reason, Is.EqualTo("Tenant not found."));
            Assert.That(scopes.Single().Disposed, Is.True);
        }
        seedService.VerifyNoOtherCalls();
    }

    [Test]
    public async Task SeededResult_ReturnsSeedSuccess()
    {
        var key = Guid.NewGuid();
        var tenantRepository = new Mock<ITenantRepository>();
        tenantRepository.Setup(repository => repository.GetTenantByKeyAsync(key))
            .ReturnsAsync(new Tenant { Id = 42, Key = key });
        var tenantContext = new TenantContext(tenantRepository.Object);
        var seedService = new Mock<ISampleDataSeedService>();
        seedService.Setup(service => service.SeedAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SampleDataSeedResultDto(SampleDataSeedStatus.Seeded,
                new SampleDataLoadResultDto(
                    new("personal-finance", 3, new(2024, 1, 1), new(2024, 1, 31)),
                    new(10, 5),
                    new(0, 0))));
        var (stage, scopes) = CreateStage(tenantContext, seedService.Object);
        var group = new FakeSeedGroup<SampleDataSeedOptions>(
            [new(new SampleDataSeedOptions { Key = key }, "Deployment:SampleData:0", null)]);

        await ((ISeedStage)stage).SeedAsync(group, CancellationToken.None);

        Assert.That(group.Results.Single().Reason, Is.Null);
        Assert.That(tenantContext.CurrentTenant.Key, Is.EqualTo(key));
        Assert.That(scopes.Single().Disposed, Is.True);
        seedService.Verify(service => service.SeedAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task AlreadyExistsResult_ReturnsSeedAlreadyExists()
    {
        var key = Guid.NewGuid();
        var tenantRepository = new Mock<ITenantRepository>();
        tenantRepository.Setup(repository => repository.GetTenantByKeyAsync(key))
            .ReturnsAsync(new Tenant { Id = 42, Key = key });
        var tenantContext = new TenantContext(tenantRepository.Object);
        var seedService = new Mock<ISampleDataSeedService>();
        seedService.Setup(service => service.SeedAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SampleDataSeedResultDto(SampleDataSeedStatus.AlreadyExists));
        var (stage, scopes) = CreateStage(tenantContext, seedService.Object);
        var group = new FakeSeedGroup<SampleDataSeedOptions>(
            [new(new SampleDataSeedOptions { Key = key }, "Deployment:SampleData:0", null)]);

        await ((ISeedStage)stage).SeedAsync(group, CancellationToken.None);

        Assert.That(group.Results.Single().Reason,
            Is.EqualTo("Tenant already has transactions."));
    }

    [Test]
    public async Task ConfiguredItems_CreateAndDisposeScopePerItem()
    {
        var firstKey = Guid.NewGuid();
        var secondKey = Guid.NewGuid();
        var tenantRepository = new Mock<ITenantRepository>();
        tenantRepository.Setup(repository => repository.GetTenantByKeyAsync(firstKey))
            .ReturnsAsync(new Tenant { Id = 1, Key = firstKey });
        tenantRepository.Setup(repository => repository.GetTenantByKeyAsync(secondKey))
            .ReturnsAsync(new Tenant { Id = 2, Key = secondKey });
        var firstContext = new TenantContext(tenantRepository.Object);
        var secondContext = new TenantContext(tenantRepository.Object);
        var seedService = new Mock<ISampleDataSeedService>();
        seedService.Setup(service => service.SeedAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SampleDataSeedResultDto(SampleDataSeedStatus.Seeded));
        var scopeFactory = new Mock<IServiceScopeFactory>();
        var firstScope = new TrackingScope(firstContext, seedService.Object);
        var secondScope = new TrackingScope(secondContext, seedService.Object);
        scopeFactory.Setup(factory => factory.CreateScope())
            .Returns(() => firstScope.Disposed ? secondScope : firstScope);
        var stage = new SampleDataSeedStage(scopeFactory.Object);
        var group = new FakeSeedGroup<SampleDataSeedOptions>(
        [
            new(new SampleDataSeedOptions { Key = firstKey }, "Deployment:SampleData:0", null),
            new(new SampleDataSeedOptions { Key = secondKey }, "Deployment:SampleData:1", null)
        ]);

        await ((ISeedStage)stage).SeedAsync(group, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(firstContext.CurrentTenant.Key, Is.EqualTo(firstKey));
            Assert.That(secondContext.CurrentTenant.Key, Is.EqualTo(secondKey));
            Assert.That(firstScope.Disposed, Is.True);
            Assert.That(secondScope.Disposed, Is.True);
        }
        scopeFactory.Verify(factory => factory.CreateScope(), Times.Exactly(2));
    }

    [Test]
    public async Task SeedServiceFailure_IsReportedThroughRunAsync()
    {
        var key = Guid.NewGuid();
        var tenantRepository = new Mock<ITenantRepository>();
        tenantRepository.Setup(repository => repository.GetTenantByKeyAsync(key))
            .ReturnsAsync(new Tenant { Id = 42, Key = key });
        var tenantContext = new TenantContext(tenantRepository.Object);
        var seedService = new Mock<ISampleDataSeedService>();
        seedService.Setup(service => service.SeedAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Injected seed failure"));
        var (stage, _) = CreateStage(tenantContext, seedService.Object);
        var group = new FakeSeedGroup<SampleDataSeedOptions>(
            [new(new SampleDataSeedOptions { Key = key }, "Deployment:SampleData:0", null)]);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await ((ISeedStage)stage).SeedAsync(group, CancellationToken.None));

        Assert.That(error!.Message, Is.EqualTo("Injected seed failure"));
    }

    [Test]
    public void Registration_ContainsSampleDataSeedStage()
    {
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();

        services.AddControllerServices("test");

        Assert.That(services.Count(descriptor =>
            descriptor.ServiceType == typeof(ISeedStage)
            && descriptor.ImplementationType == typeof(SampleDataSeedStage)), Is.EqualTo(1));
    }

    private static (SampleDataSeedStage Stage, List<TrackingScope> Scopes) CreateStage(
        TenantContext tenantContext,
        ISampleDataSeedService seedService)
    {
        var scope = new TrackingScope(tenantContext, seedService);
        var scopeFactory = new Mock<IServiceScopeFactory>();
        scopeFactory.Setup(factory => factory.CreateScope()).Returns(scope);
        return (new SampleDataSeedStage(scopeFactory.Object), [scope]);
    }

    private sealed class TrackingScope : IServiceScope
    {
        private readonly IServiceProvider _provider;

        public TrackingScope(TenantContext tenantContext, ISampleDataSeedService seedService)
        {
            var provider = new Mock<IServiceProvider>();
            provider.Setup(serviceProvider => serviceProvider.GetService(typeof(TenantContext)))
                .Returns(tenantContext);
            provider.Setup(serviceProvider => serviceProvider.GetService(typeof(ISampleDataSeedService)))
                .Returns(seedService);
            _provider = provider.Object;
        }

        public IServiceProvider ServiceProvider => _provider;
        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }

    private sealed class FakeSeedGroup<T> : ISeedGroupContext
    {
        private readonly IReadOnlyCollection<SeedItem<T>> _items;

        public FakeSeedGroup(IReadOnlyCollection<SeedItem<T>> items)
        {
            _items = items;
        }

        public string GroupName => "Deployment";
        public string Path => "IdentitySeeder:Deployment";
        public List<SeedResult> Results { get; } = [];

        public IEnumerable<SeedItem<TItem>> Items<TItem>(string key)
            where TItem : new()
            => typeof(TItem) == typeof(T)
                ? _items.Cast<SeedItem<TItem>>()
                : [];

        public async Task RunAsync(string identifyingKey, string itemKind, string identifyingDescription,
            Func<Task<SeedResult>> operation)
        {
            Results.Add(await operation());
        }

        public async Task RunAsync<TItem>(SeedItem<TItem> item, string itemKind, string identifyingKey,
            Func<Task<SeedResult>> operation)
        {
            Results.Add(await operation());
        }
    }
}
