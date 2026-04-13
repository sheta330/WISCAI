using System.Security.Claims;

namespace Wisc.Mind.Services
{
    /// <summary>
    /// تنفيذ سياق المستخدم - يستخرج معلومات المستخدم من HttpContext
    /// Task 7: Tenant Isolation
    /// CRIT-1: Added Roles and TenantId for Row-Level Security
    /// </summary>
    public class UserContext : IUserContext
    {
        private readonly IHttpContextAccessor _httpContextAccessor;

        public UserContext(IHttpContextAccessor httpContextAccessor)
        {
            _httpContextAccessor = httpContextAccessor;
        }

        /// <summary>
        /// معرف المستخدم الحالي (من Claim "sub" أو "UserId")
        /// </summary>
        public Guid? CurrentUserId
        {
            get
            {
                var user = _httpContextAccessor.HttpContext?.User;
                if (user?.Identity?.IsAuthenticated != true)
                    return null;

                // Try to get from different claim types
                var userIdClaim = user.FindFirst(ClaimTypes.NameIdentifier)?.Value
                    ?? user.FindFirst("sub")?.Value
                    ?? user.FindFirst("UserId")?.Value
                    ?? user.FindFirst("user_id")?.Value;

                if (Guid.TryParse(userIdClaim, out var userId))
                    return userId;

                return null;
            }
        }

        /// <summary>
        /// اسم المستخدم الحالي
        /// </summary>
        public string? CurrentUserName
        {
            get
            {
                var user = _httpContextAccessor.HttpContext?.User;
                return user?.Identity?.Name
                    ?? user?.FindFirst(ClaimTypes.Name)?.Value
                    ?? user?.FindFirst("name")?.Value;
            }
        }

        /// <summary>
        /// IP address للمستخدم
        /// </summary>
        public string? ClientIp
        {
            get
            {
                var context = _httpContextAccessor.HttpContext;
                if (context == null) return null;

                // Try X-Forwarded-For first (for proxies/load balancers)
                var forwardedFor = context.Request.Headers["X-Forwarded-For"].FirstOrDefault();
                if (!string.IsNullOrEmpty(forwardedFor))
                {
                    // Take the first IP if multiple are present
                    return forwardedFor.Split(',')[0].Trim();
                }

                return context.Connection.RemoteIpAddress?.ToString();
            }
        }

        /// <summary>
        /// هل المستخدم مسجل دخول
        /// </summary>
        public bool IsAuthenticated =>
            _httpContextAccessor.HttpContext?.User?.Identity?.IsAuthenticated == true;

        /// <summary>
        /// CRIT-1: User roles from Claims (Role claim type)
        /// </summary>
        public List<string> Roles
        {
            get
            {
                var user = _httpContextAccessor.HttpContext?.User;
                if (user?.Identity?.IsAuthenticated != true)
                    return new List<string>();

                // Get all role claims
                var roleClaims = user.FindAll(ClaimTypes.Role)
                    .Select(c => c.Value)
                    .ToList();

                // Also check for "roles" claim (JSON array in some JWT implementations)
                var rolesJson = user.FindFirst("roles")?.Value;
                if (!string.IsNullOrEmpty(rolesJson))
                {
                    try
                    {
                        var additionalRoles = System.Text.Json.JsonSerializer.Deserialize<List<string>>(rolesJson);
                        if (additionalRoles != null)
                            roleClaims.AddRange(additionalRoles);
                    }
                    catch { /* Ignore JSON parse errors */ }
                }

                return roleClaims.Distinct().ToList();
            }
        }

        /// <summary>
        /// CRIT-1: Tenant ID from Claims (TenantId or tenant_id claim)
        /// </summary>
        public Guid? TenantId
        {
            get
            {
                var user = _httpContextAccessor.HttpContext?.User;
                if (user?.Identity?.IsAuthenticated != true)
                    return null;

                // Try different claim types for tenant ID
                var tenantIdClaim = user.FindFirst("TenantId")?.Value
                    ?? user.FindFirst("tenant_id")?.Value
                    ?? user.FindFirst("tenant")?.Value
                    ?? user.FindFirst("tid")?.Value;

                if (Guid.TryParse(tenantIdClaim, out var tenantId))
                    return tenantId;

                return null;
            }
        }

        /// <summary>
        /// الحصول على Claim معين
        /// </summary>
        public string? GetClaim(string claimType)
        {
            var user = _httpContextAccessor.HttpContext?.User;
            return user?.FindFirst(claimType)?.Value;
        }
    }
}
