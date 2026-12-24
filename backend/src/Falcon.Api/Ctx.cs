using System.Text.Json.Nodes;
using Falcon.Data;
using Microsoft.EntityFrameworkCore;

namespace Falcon.Api;

/// <summary>
/// The signed-in request: its tenant transaction, user, permissions and attribute limits.
/// An endpoint filter fills it in; the transaction commits only when the handler succeeds,
/// before the response is written.
/// </summary>
public sealed class Ctx(DbContextOptions<FalconDbContext> options, Mail mail) : IAsyncDisposable
{
    public const string Cookie = "fa_session";

    private Tenant? _tenant;
    private Compliance? _compliance;

    public FalconDbContext Db => _tenant!.Db;
    public User User { get; private set; } = null!;
    public Organization? Org { get; private set; }
    public Dictionary<string, string[]> Permissions { get; private set; } = [];
    public bool IsOrgAdmin { get; private set; }
    public bool MfaSetupRequired { get; private set; }
    public Session Session { get; private set; } = null!;
    public string Ip { get; private set; } = "";

    public Compliance Compliance => _compliance ??= new Compliance(Db, mail);

    public int OrgId => Org?.Id ?? throw new ApiException(403, "This needs an organization account");

    public bool Can(string feature, string action) =>
        Permissions.TryGetValue(feature, out var actions) && actions.Contains(action);

    public void Need(string feature, string action)
    {
        if (!Can(feature, action))
        {
            throw new ApiException(403, $"You do not have permission to {action} {feature}");
        }
    }

    /// <summary>Who is asking. Throws when there is no usable session.</summary>
    public async Task OpenAsync(HttpContext http)
    {
        var token = http.Request.Cookies[Cookie];
        if (string.IsNullOrEmpty(token))
        {
            throw new ApiException(401, "Sign in required");
        }
        var digest = Security.TokenHash(token);
        Lookups.Found? found;
        await using (var anonymous = await Tenant.OpenAsync(options, null))
        {
            found = await Lookups.FindSessionAsync(anonymous.Db, digest);
        }
        if (found is null)
        {
            throw new ApiException(401, "Your session has ended. Sign in again.");
        }

        _tenant = await Tenant.OpenAsync(options, found.OrgId, found.UserId);
        var session = await Db.Sessions.FirstOrDefaultAsync(s => s.TokenHash == digest);
        var user = await Db.Users.FirstOrDefaultAsync(u => u.Id == found.UserId);
        if (session is null || user is null || !user.Active)
        {
            throw new ApiException(401, "Sign in required");
        }
        if (session.MfaPending)
        {
            throw new ApiException(401, "Enter your authentication code");
        }
        var method = http.Request.Method;
        if (!(HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method)) &&
            http.Request.Headers["x-csrf-token"].ToString() != session.CsrfToken)
        {
            throw new ApiException(403, "Missing or wrong CSRF token");
        }
        var org = user.OrgId is null ? null : await Db.Organizations.FirstOrDefaultAsync(o => o.Id == user.OrgId);
        if (org is not null && org.Status != "active")
        {
            throw new ApiException(403, "This organization is suspended");
        }
        var role = user.RoleId is null ? null : await Db.Roles.FirstOrDefaultAsync(r => r.Id == user.RoleId);

        (User, Session, Org) = (user, session, org);
        Permissions = role?.Permissions ?? [];
        IsOrgAdmin = role is { IsSystem: true, Name: "Org Admin" };
        MfaSetupRequired = role is { RequiresMfa: true } && !user.MfaEnabled;
        Ip = http.Connection.RemoteIpAddress?.ToString() ?? "";
    }

    /// <summary>A refused permission is recorded in its own transaction: the request's one is rolled back.</summary>
    public async Task RequireAsync(string feature, string action)
    {
        if (Org is not null && Can(feature, action))
        {
            return;
        }
        await using (var separate = await Tenant.OpenAsync(options, Org?.Id, User.Id))
        {
            await Audit.WriteAsync(separate.Db, Org?.Id, User.Id, User.Email, "access.denied", feature,
                after: new JsonObject { ["action"] = action }, ip: Ip);
            await separate.CommitAsync();
        }
        throw new ApiException(403, $"You do not have permission to {action} {feature}");
    }

    public Task CommitAsync() => _tenant!.CommitAsync();

    // ---------- attribute limits: a user must hold every tag on a system to see it ----------

    /// <summary>The systems this user may see; apply to every system-linked query.</summary>
    public IQueryable<SystemRecord> VisibleSystems()
    {
        if (IsOrgAdmin)
        {
            return Db.Systems;
        }
        var held = User.Attributes;
        return Db.Systems.Where(s => s.Attributes.All(a => held.Contains(a)));
    }

    public Task<bool> SeesAsync(int systemId) => VisibleSystems().AnyAsync(s => s.Id == systemId);

    public async Task<SystemRecord> SystemAsync(int systemId) =>
        await VisibleSystems().FirstOrDefaultAsync(s => s.Id == systemId)
        ?? throw new ApiException(404, "System not found");

    /// <summary>Fetch under row-level security; rows of other organizations do not exist for us.</summary>
    public async Task<T> RowAsync<T>(int id, string label = "Record") where T : class, IRow
    {
        var row = await Db.Set<T>().FirstOrDefaultAsync(x => x.Id == id);
        if (row is null || (row is ISystemRow { LinkedSystemId: { } system } && !await SeesAsync(system)))
        {
            throw new ApiException(404, $"{label} not found");
        }
        return row;
    }

    /// <summary>Ids to names, for owner and author columns.</summary>
    public Task<Dictionary<int, string>> NamesAsync() => Db.Users.ToDictionaryAsync(u => u.Id, u => u.Name);

    public Task AuditAsync(string action, string? entityType = null, object? entityId = null, object? before = null,
        object? after = null) =>
        Audit.WriteAsync(Db, Org?.Id, User.Id, User.Email, action, entityType, entityId, before, after, Ip);

    public ValueTask DisposeAsync() => _tenant?.DisposeAsync() ?? ValueTask.CompletedTask;
}

public static class Access
{
    /// <summary>Signed in; may still need to enrol MFA or change the password.</summary>
    public static RouteHandlerBuilder SignedIn(this RouteHandlerBuilder route) => route.Guard(_ => Task.CompletedTask);

    /// <summary>A fully set up member.</summary>
    public static RouteHandlerBuilder Member(this RouteHandlerBuilder route) => route.Guard(ctx =>
    {
        SetUp(ctx);
        return Task.CompletedTask;
    });

    public static RouteHandlerBuilder Require(this RouteHandlerBuilder route, string feature, string action = "read") =>
        route.Guard(ctx =>
        {
            SetUp(ctx);
            return ctx.RequireAsync(feature, action);
        });

    private static void SetUp(Ctx ctx)
    {
        if (ctx.MfaSetupRequired)
        {
            throw new ApiException(403, "Set up multi-factor authentication to continue");
        }
        if (ctx.User.MustReset)
        {
            throw new ApiException(403, "Change your password to continue");
        }
    }

    private static RouteHandlerBuilder Guard(this RouteHandlerBuilder route, Func<Ctx, Task> check) =>
        route.AddEndpointFilter(async (invocation, next) =>
        {
            var ctx = invocation.HttpContext.RequestServices.GetRequiredService<Ctx>();
            await ctx.OpenAsync(invocation.HttpContext);
            await check(ctx);
            var result = await next(invocation);
            await ctx.CommitAsync(); // before the response is written
            return result;
        });
}
