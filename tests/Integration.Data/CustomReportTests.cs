using Microsoft.EntityFrameworkCore;
using Npgsql;
using YoFi.V3.Entities.Models;
using YoFi.V3.Entities.Tenancy.Models;

namespace YoFi.V3.Tests.Integration.Data;

/// <summary>
/// Integration tests for custom report entity and tenant-scoped data operations.
/// </summary>
public class CustomReportTests : PostgreSqlTestBase
{
    private Tenant _tenant1 = null!;
    private Tenant _tenant2 = null!;

    [SetUp]
    public async Task Setup()
    {
        // Given: two workspaces for tenant isolation tests
        _tenant1 = new Tenant
        {
            Name = "Tenant 1",
            Description = "First test tenant",
            CreatedAt = DateTimeOffset.UtcNow
        };
        _tenant2 = new Tenant
        {
            Name = "Tenant 2",
            Description = "Second test tenant",
            CreatedAt = DateTimeOffset.UtcNow
        };
        _context.Tenants.AddRange(_tenant1, _tenant2);
        await _context.SaveChangesAsync();
    }

    /// <summary>
    /// Verifies the schema and round-trips every custom report definition field.
    /// </summary>
    [Test]
    public async Task CustomReportSchema_RoundTripsAllDefinitionFields()
    {
        // Given: a complete custom report definition
        var createdAt = new DateTimeOffset(2032, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var modifiedAt = new DateTimeOffset(2032, 1, 3, 4, 5, 6, TimeSpan.Zero);
        var report = new CustomReport
        {
            TenantId = _tenant1.Id,
            ReportId = "c-expenses-1",
            Name = "Household Expenses",
            CategoryScope = "Home",
            CategoryColumnHeader = "Household",
            DefaultDepth = 3,
            HasMonthColumns = true,
            IncludesUncategorized = true,
            SortDescending = true,
            CreatedAt = createdAt,
            ModifiedAt = modifiedAt
        };

        // When: it is persisted and reloaded
        _context.CustomReports.Add(report);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
        var reloaded = await _context.CustomReports.SingleAsync(item =>
            item.TenantId == _tenant1.Id && item.ReportId == "c-expenses-1");

        // Then: every definition field, key, and UTC offset round-trips
        using (Assert.EnterMultipleScope())
        {
            Assert.That(reloaded.Id, Is.GreaterThan(0));
            Assert.That(reloaded.Key, Is.EqualTo(report.Key));
            Assert.That(reloaded.TenantId, Is.EqualTo(_tenant1.Id));
            Assert.That(reloaded.ReportId, Is.EqualTo("c-expenses-1"));
            Assert.That(reloaded.Name, Is.EqualTo("Household Expenses"));
            Assert.That(reloaded.CategoryScope, Is.EqualTo("Home"));
            Assert.That(reloaded.CategoryColumnHeader, Is.EqualTo("Household"));
            Assert.That(reloaded.DefaultDepth, Is.EqualTo(3));
            Assert.That(reloaded.HasMonthColumns, Is.True);
            Assert.That(reloaded.IncludesUncategorized, Is.True);
            Assert.That(reloaded.SortDescending, Is.True);
            Assert.That(reloaded.CreatedAt, Is.EqualTo(createdAt));
            Assert.That(reloaded.ModifiedAt, Is.EqualTo(modifiedAt));
        }

        var connection = _context.Database.GetDbConnection();
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT column_name, character_maximum_length, is_nullable
            FROM information_schema.columns
            WHERE table_schema = 'public' AND table_name = 'CustomReports'
            """;
        await using var reader = await command.ExecuteReaderAsync();
        var columns = new Dictionary<string, (int? Length, string Nullable)>(StringComparer.Ordinal);
        while (await reader.ReadAsync())
        {
            int? length = await reader.IsDBNullAsync(1)
                ? (int?)null
                : reader.GetInt32(1);
            columns.Add(reader.GetString(0), (length, reader.GetString(2)));
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(columns["ReportId"].Length, Is.EqualTo(100));
            Assert.That(columns["Name"].Length, Is.EqualTo(100));
            Assert.That(columns["CategoryScope"].Length, Is.EqualTo(200));
            Assert.That(columns["CategoryColumnHeader"].Length, Is.EqualTo(100));
            Assert.That(columns["ReportId"].Nullable, Is.EqualTo("NO"));
            Assert.That(columns["Name"].Nullable, Is.EqualTo("NO"));
            Assert.That(columns["CategoryScope"].Nullable, Is.EqualTo("NO"));
            Assert.That(columns["CategoryColumnHeader"].Nullable, Is.EqualTo("NO"));
        }
    }

    /// <summary>
    /// Verifies tenant reuse and database uniqueness for custom report IDs.
    /// </summary>
    [Test]
    public async Task CustomReportIndexes_AllowTenantReuseAndRejectTenantDuplicateReportId()
    {
        // Given: the same custom report ID in two workspaces
        _context.CustomReports.AddRange(
            CreateReport(_tenant1.Id, "c-expenses-1", "Personal"),
            CreateReport(_tenant2.Id, "c-expenses-1", "Shared"));
        await _context.SaveChangesAsync();

        // When: querying for each workspace
        var tenant1Reports = await _context.CustomReports
            .Where(report => report.TenantId == _tenant1.Id)
            .ToListAsync();
        var tenant2Reports = await _context.CustomReports
            .Where(report => report.TenantId == _tenant2.Id)
            .ToListAsync();

        // Then: cross-tenant reuse succeeds
        using (Assert.EnterMultipleScope())
        {
            Assert.That(tenant1Reports, Has.Count.EqualTo(1));
            Assert.That(tenant2Reports, Has.Count.EqualTo(1));
            Assert.That(tenant1Reports[0].ReportId, Is.EqualTo("c-expenses-1"));
            Assert.That(tenant2Reports[0].ReportId, Is.EqualTo("c-expenses-1"));
        }

        // When: a duplicate is added to one workspace
        _context.CustomReports.Add(CreateReport(_tenant1.Id, "c-expenses-1", "Duplicate"));
        var exception = await Assert.ThrowsAsync<DbUpdateException>(
            async () => await _context.SaveChangesAsync());

        // Then: PostgreSQL rejects the composite unique constraint
        var postgresException = exception?.InnerException as PostgresException;
        Assert.That(postgresException?.SqlState,
            Is.EqualTo(PostgresErrorCodes.UniqueViolation));
    }

    /// <summary>
    /// Verifies the database check constraint rejects IDs outside the custom namespace.
    /// </summary>
    [TestCase("expenses-1")]
    [TestCase("C-expenses-1")]
    [TestCase("c-expenses-")]
    [TestCase("c-Expenses")]
    public async Task CustomReportConstraint_RejectsIdOutsideCustomNamespace(string reportId)
    {
        // Given: a custom report with an invalid route ID
        _context.CustomReports.Add(CreateReport(_tenant1.Id, reportId, "Invalid"));

        // When/Then: PostgreSQL rejects the row
        var exception = await Assert.ThrowsAsync<DbUpdateException>(
            async () => await _context.SaveChangesAsync());
        var postgresException = exception?.InnerException as PostgresException;
        Assert.That(postgresException?.SqlState,
            Is.EqualTo(PostgresErrorCodes.CheckViolation));
    }

    /// <summary>
    /// Verifies tenant deletion cascades to custom report definitions.
    /// </summary>
    [Test]
    public async Task CustomReportForeignKey_CascadesWhenTenantIsDeleted()
    {
        // Given: a custom report owned by a tenant
        var report = CreateReport(_tenant1.Id, "c-expenses-1", "Household");
        _context.CustomReports.Add(report);
        await _context.SaveChangesAsync();
        var reportId = report.Id;

        // When: the tenant is deleted
        _context.Tenants.Remove(_tenant1);
        await _context.SaveChangesAsync();

        // Then: the custom report is deleted with it
        Assert.That(await _context.CustomReports.FindAsync(reportId), Is.Null);
    }

    /// <summary>
    /// Verifies custom report queries are tenant-isolated.
    /// </summary>
    [Test]
    public async Task CustomReportQuery_ReturnsOnlyCurrentTenantDefinitions()
    {
        // Given: custom reports in two workspaces
        _context.CustomReports.AddRange(
            CreateReport(_tenant1.Id, "c-expenses-1", "Personal"),
            CreateReport(_tenant2.Id, "c-expenses-1", "Shared"));
        await _context.SaveChangesAsync();

        // When: querying by one tenant
        var reports = await _context.CustomReports
            .Where(report => report.TenantId == _tenant1.Id)
            .ToListAsync();

        // Then: another tenant's definition is not returned
        using (Assert.EnterMultipleScope())
        {
            Assert.That(reports, Has.Count.EqualTo(1));
            Assert.That(reports[0].TenantId, Is.EqualTo(_tenant1.Id));
            Assert.That(reports[0].Name, Is.EqualTo("Personal"));
        }
    }

    private static CustomReport CreateReport(long tenantId, string reportId, string name)
        => new()
        {
            TenantId = tenantId,
            ReportId = reportId,
            Name = name,
            CategoryScope = "Expenses",
            CategoryColumnHeader = "Expenses",
            DefaultDepth = 1,
            HasMonthColumns = false,
            IncludesUncategorized = true,
            SortDescending = false,
            CreatedAt = DateTimeOffset.UtcNow,
            ModifiedAt = DateTimeOffset.UtcNow
        };
}
