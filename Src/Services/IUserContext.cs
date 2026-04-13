namespace Wisc.Mind.Services
{
    /// <summary>
    /// خدمة سياق المستخدم الحالي - للحصول على معرف المستخدم من HttpContext
    /// Task 7: Tenant Isolation
    /// CRIT-1: Added Roles and TenantId for Row-Level Security
    /// </summary>
    public interface IUserContext
    {
        /// <summary>
        /// معرف المستخدم الحالي (من JWT أو Claims)
        /// </summary>
        Guid? CurrentUserId { get; }

        /// <summary>
        /// اسم المستخدم الحالي
        /// </summary>
        string? CurrentUserName { get; }

        /// <summary>
        /// IP address للمستخدم
        /// </summary>
        string? ClientIp { get; }

        /// <summary>
        /// هل المستخدم مسجل دخول
        /// </summary>
        bool IsAuthenticated { get; }

        /// <summary>
        /// CRIT-1: User roles for RLS bypass check
        /// </summary>
        List<string> Roles { get; }

        /// <summary>
        /// CRIT-1: Tenant ID for row-level security filtering
        /// </summary>
        Guid? TenantId { get; }

        /// <summary>
        /// الحصول على Claim معين
        /// </summary>
        string? GetClaim(string claimType);
    }
}
