using Microsoft.AspNetCore.Authorization;

namespace YoFi.V3.Controllers.Tenancy.Authorization;

/// <summary>
/// Authorization requirement that establishes tenant context for Test Control endpoints.
/// </summary>
/// <remarks>
/// This requirement is used by tenant-scoped Test Control endpoints that run for
/// the authenticated Functional Tests role. The handler validates that a tenant
/// key exists in the route and sets it in HttpContext.Items for downstream
/// middleware.
///
/// <para><strong>SECURITY WARNING:</strong></para>
/// <para>
/// This requirement establishes tenant context only. Test Control endpoints must
/// retain their own authentication, Functional Tests role, and test-resource
/// validation.
/// </para>
/// </remarks>
public class TestControlTenantContextRequirement : IAuthorizationRequirement
{
    // Marker class - no properties needed
}
