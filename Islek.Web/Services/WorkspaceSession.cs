using System.Net;
using Islek.Web.Models;

namespace Islek.Web.Services;

// UI state only. Every business request is still authorized by the API and PostgreSQL RLS.
public sealed class WorkspaceSession
{
    private readonly ApiClient api;
    public UserInfo? User { get; private set; }
    public MembershipInfo? Tenant { get; private set; }
    public IReadOnlyList<MembershipInfo> Memberships { get; private set; } = [];
    public event Action? Changed;

    public WorkspaceSession(ApiClient api)
    {
        this.api = api;
        api.AccessDenied += status =>
        {
            if (status == HttpStatusCode.Unauthorized) Clear();
            else { Tenant = null; Memberships = []; Changed?.Invoke(); }
        };
    }

    public async Task InitializeAsync()
    {
        try { User = await api.GetAsync<UserInfo>("api/v1/auth/me"); }
        catch (ApiException ex) when (ex.Status == HttpStatusCode.Unauthorized) { Clear(); return; }
        await RefreshMembershipsAsync();
    }
    public async Task LoginAsync(LoginInput input)
    {
        await api.PostAsync<object?>("api/v1/auth/login", input);
        await InitializeAsync();
    }
    public async Task RefreshMembershipsAsync()
    {
        Memberships = await api.GetAsync<List<MembershipInfo>>("api/v1/tenants");
        Tenant = Tenant is null ? null : Memberships.SingleOrDefault(x => x.TenantId == Tenant.TenantId);
        Changed?.Invoke();
    }
    public async Task SelectAsync(Guid id)
    {
        await RefreshMembershipsAsync();
        Tenant = Memberships.SingleOrDefault(x => x.TenantId == id) ?? throw new ApiException(HttpStatusCode.Forbidden, "İşletme üyeliğiniz bulunamadı.");
        Changed?.Invoke();
    }
    public async Task LogoutAsync()
    {
        await api.PostAsync<object?>("api/v1/auth/logout", new { });
        Clear();
    }
    private void Clear()
    {
        User = null; Tenant = null; Memberships = []; Changed?.Invoke();
    }
}
