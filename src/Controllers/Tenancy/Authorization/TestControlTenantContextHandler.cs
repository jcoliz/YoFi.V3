using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace YoFi.V3.Controllers.Tenancy.Authorization;

/// <summary>
/// Authorization handler that establishes tenant context for Test Control endpoints.
/// </summary>
/// <param name="httpContextAccessor">Accessor for the current HTTP context.</param>
/// <param name="logger">Logger for diagnostic output.</param>
/// <remarks>
/// This handler extracts the tenant key from the route and stores it in
/// <see cref="HttpContext.Items"/>.
/// The downstream <see cref="Context.TenantContextMiddleware"/> will pick up
/// the tenant key and set the tenant context normally.
///
/// <para><strong>SECURITY:</strong></para>
/// <para>
/// This handler only establishes tenant context from the route. The controller's
/// authentication and Functional Tests role policy remain in force, and endpoints
/// must also validate test-resource prefixes and workspace access.
/// </para>
/// </remarks>
public partial class TestControlTenantContextHandler(
    IHttpContextAccessor httpContextAccessor,
    ILogger<TestControlTenantContextHandler> logger)
    : AuthorizationHandler<TestControlTenantContextRequirement>
{
    /// <summary>
    /// Handles the authorization requirement by extracting and storing the tenant key.
    /// </summary>
    /// <param name="context">The authorization context.</param>
    /// <param name="requirement">The Test Control tenant-context requirement.</param>
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        TestControlTenantContextRequirement requirement)
    {
        LogHandlerCalled(context.User.Identity?.IsAuthenticated ?? false);

        var httpContext = httpContextAccessor.HttpContext;

        if (httpContext == null)
        {
            LogNoHttpContext();
            return Task.CompletedTask;
        }

        // Extract tenant key from route (same as TenantRoleHandler)
        var tenantKeyString = httpContext.Request.RouteValues["tenantKey"]?.ToString();

        if (string.IsNullOrEmpty(tenantKeyString))
        {
            LogNoTenantKey();
            return Task.CompletedTask; // Fail - no tenant key in route
        }

        if (!Guid.TryParse(tenantKeyString, out var tenantKey))
        {
            LogInvalidTenantKey(tenantKeyString);
            return Task.CompletedTask; // Fail - invalid GUID format
        }

        LogSettingTenantKey(tenantKey);

        // Store tenant key in HttpContext.Items for TenantContextMiddleware
        // (same location as TenantRoleHandler uses)
        httpContext.Items["TenantKey"] = tenantKey;

        // Succeed - establish route-derived tenant context
        context.Succeed(requirement);

        LogAuthorizationSuccess(tenantKey);
        return Task.CompletedTask;
    }

    [LoggerMessage(1, LogLevel.Debug, "{Location}: Handler called. IsAuthenticated={IsAuthenticated}")]
    private partial void LogHandlerCalled(bool isAuthenticated, [CallerMemberName] string? location = null);

    [LoggerMessage(2, LogLevel.Warning, "{Location}: No HttpContext available")]
    private partial void LogNoHttpContext([CallerMemberName] string? location = null);

    [LoggerMessage(3, LogLevel.Warning, "{Location}: No tenant key in route")]
    private partial void LogNoTenantKey([CallerMemberName] string? location = null);

    [LoggerMessage(4, LogLevel.Warning, "{Location}: Invalid tenant key format: {TenantKeyString}")]
    private partial void LogInvalidTenantKey(string tenantKeyString, [CallerMemberName] string? location = null);

    [LoggerMessage(5, LogLevel.Debug, "{Location}: Setting tenant key {TenantKey}")]
    private partial void LogSettingTenantKey(Guid tenantKey, [CallerMemberName] string? location = null);

    [LoggerMessage(6, LogLevel.Information, "{Location}: Test Control tenant context established for tenant {TenantKey}")]
    private partial void LogAuthorizationSuccess(Guid tenantKey, [CallerMemberName] string? location = null);
}
