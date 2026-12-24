using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Falcon.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Falcon.Api;

/// <summary>Sign-up, sign-in, MFA, users, roles, organization settings, audit log, notifications.</summary>
public static class Accounts
{
    private const string Slow = "Too many attempts. Try again in a minute.";
    private const string Wrong = "Wrong email or password";
    private const string BadCode = "That code is not valid";

    private static string ClientIp(HttpContext http) => http.Connection.RemoteIpAddress?.ToString() ?? "";

    private static async Task<string> StartSessionAsync(FalconDbContext db, HttpContext http, AppSettings settings,
        User user, bool mfaPending)
    {
        var (token, csrf) = (Security.NewToken(), Security.NewToken());
        db.Sessions.Add(new Session
        {
            TokenHash = Security.TokenHash(token),
            UserId = user.Id,
            OrgId = user.OrgId,
            CsrfToken = csrf,
            MfaPending = mfaPending,
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(settings.SessionHours),
        });
        await db.SaveChangesAsync();
        http.Response.Cookies.Append(Ctx.Cookie, token, new CookieOptions
        {
            HttpOnly = true,
            Secure = settings.CookieSecure,
            SameSite = SameSiteMode.Lax,
            MaxAge = TimeSpan.FromHours(settings.SessionHours),
            Path = "/",
        });
        return csrf;
    }

    public static void MapAccounts(this IEndpointRouteBuilder routes)
    {
        var api = routes.MapGroup("/api").WithTags("accounts");
        MapSignIn(api);
        MapUsers(api);
        MapRoles(api);
        MapOrganization(api);
        MapPlatform(api);
    }

    // ---------- sign-up and sign-in ----------

    private static void MapSignIn(IEndpointRouteBuilder api)
    {
        api.MapPost("/auth/signup", async (HttpContext http, DbContextOptions<FalconDbContext> options,
            AppSettings settings, RateLimiter limiter) =>
        {
            var body = await Body.ReadAsync(http.Request);
            var organization = body.Str("organization", min: 2, max: 100);
            var name = body.Str("name", min: 1, max: 100);
            var email = body.Email("email");
            var password = body.Str("password", min: Security.MinPassword, max: 200);
            body.Check();
            if (!limiter.Allow($"signup:{ClientIp(http)}"))
            {
                throw new ApiException(429, Slow);
            }
            var slug = Regex.Replace(organization.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
            try
            {
                await using var tenant = await Tenant.OpenAsync(options, null);
                var db = tenant.Db;
                if (settings.DeploymentMode == "single" && await Lookups.OrgCountAsync(db) > 0)
                {
                    throw new ApiException(403, "This installation already has its organization");
                }
                var (orgId, roles) = await Organizations.CreateAsync(db, organization, slug.Length > 0 ? slug : "org");
                var user = new User
                {
                    OrgId = orgId, Email = email.ToLowerInvariant(), Name = name,
                    PasswordHash = Security.HashPassword(password), RoleId = roles["Org Admin"],
                };
                db.Users.Add(user);
                await db.SaveChangesAsync();
                await Audit.WriteAsync(db, orgId, user.Id, user.Email, "org.create", "organization", orgId,
                    ip: ClientIp(http));
                var csrf = await StartSessionAsync(db, http, settings, user, false);
                await tenant.CommitAsync();
                return Results.Json(new { csrf_token = csrf }, statusCode: 201);
            }
            catch (Exception e) when (Lookups.IsConflict(e))
            {
                throw new ApiException(409, "That organization name or email is already in use");
            }
        });

        api.MapPost("/auth/login", async (HttpContext http, DbContextOptions<FalconDbContext> options,
            AppSettings settings, RateLimiter limiter, UserManagers managers) =>
        {
            var body = await Body.ReadAsync(http.Request);
            var email = body.Str("email", max: 254);
            var password = body.Str("password", max: 200);
            body.Check();
            var ip = ClientIp(http);
            if (!limiter.Allow($"login:{ip}:{email.ToLowerInvariant()}"))
            {
                throw new ApiException(429, Slow);
            }
            Lookups.Found? found;
            await using (var anonymous = await Tenant.OpenAsync(options, null))
            {
                found = await Lookups.FindUserAsync(anonymous.Db, email);
                if (found is null)
                {
                    Security.VerifyPassword(Security.DummyHash, password);
                    await Audit.WriteAsync(anonymous.Db, null, null, email, "auth.failed", ip: ip);
                    await anonymous.CommitAsync();
                }
            }
            if (found is null)
            {
                throw new ApiException(401, Wrong);
            }

            // Failures are committed (they count towards the lockout) before they are reported.
            await using var tenant = await Tenant.OpenAsync(options, found.OrgId, found.UserId);
            var db = tenant.Db;
            var users = managers.For(db);
            var user = await db.Users.FirstAsync(u => u.Id == found.UserId);
            if (!user.Active)
            {
                throw new ApiException(401, Wrong);
            }
            if (await users.IsLockedOutAsync(user))
            {
                throw new ApiException(423, "Account locked after failed attempts. Try again later.");
            }
            if (!await users.CheckPasswordAsync(user, password))
            {
                await users.AccessFailedAsync(user);
                await Audit.WriteAsync(db, user.OrgId, user.Id, user.Email,
                    await users.IsLockedOutAsync(user) ? "auth.locked" : "auth.failed", ip: ip);
                await tenant.CommitAsync();
                throw new ApiException(401, Wrong);
            }
            if (!user.MfaEnabled) // with MFA the counter clears after the code
            {
                (user.FailedLogins, user.LockedUntil) = (0, null);
            }
            var csrf = await StartSessionAsync(db, http, settings, user, user.MfaEnabled);
            await Audit.WriteAsync(db, user.OrgId, user.Id, user.Email, "auth.password_ok", ip: ip);
            await tenant.CommitAsync();
            return Results.Ok(new { mfa_required = user.MfaEnabled, csrf_token = csrf });
        });

        api.MapPost("/auth/mfa/verify", async (HttpContext http, DbContextOptions<FalconDbContext> options,
            RateLimiter limiter, UserManagers managers) =>
        {
            var digest = Security.TokenHash(http.Request.Cookies[Ctx.Cookie] ?? "");
            if (!limiter.Allow($"mfa:{digest}"))
            {
                throw new ApiException(429, Slow);
            }
            Lookups.Found? found;
            await using (var anonymous = await Tenant.OpenAsync(options, null))
            {
                found = await Lookups.FindSessionAsync(anonymous.Db, digest);
            }
            if (found is null)
            {
                throw new ApiException(401, "Sign in again");
            }
            var body = await Body.ReadAsync(http.Request); // after the session check: strangers get 401
            var code = body.Str("code", max: 20);
            body.Check();
            await using var tenant = await Tenant.OpenAsync(options, found.OrgId, found.UserId);
            var db = tenant.Db;
            var users = managers.For(db);
            var session = await db.Sessions.FirstAsync(s => s.TokenHash == digest);
            var user = await db.Users.FirstAsync(u => u.Id == found.UserId);
            var locked = await users.IsLockedOutAsync(user);
            var ok = !locked && Security.VerifyTotp(user.MfaSecret ?? "", code);
            if (!ok && !locked)
            {
                await users.AccessFailedAsync(user);
            }
            if (ok)
            {
                (user.FailedLogins, user.LockedUntil, session.MfaPending) = (0, null, false);
            }
            await Audit.WriteAsync(db, user.OrgId, user.Id, user.Email, ok ? "auth.signed_in" : "auth.mfa_failed",
                ip: ClientIp(http));
            await tenant.CommitAsync();
            return ok ? Results.Ok(new { csrf_token = session.CsrfToken }) : throw new ApiException(401, BadCode);
        });

        api.MapPost("/auth/mfa/setup", async (Ctx ctx, AppSettings settings) =>
        {
            if (ctx.User.MfaEnabled)
            {
                throw new ApiException(409, "MFA is already on");
            }
            var secret = Security.NewTotpSecret();
            ctx.User.MfaSecret = secret;
            await ctx.Db.SaveChangesAsync();
            return Results.Ok(new { secret, uri = Security.TotpUri(secret, ctx.User.Email, settings.ProductName) });
        }).SignedIn();

        api.MapPost("/auth/mfa/enable", async (HttpContext http, Ctx ctx) =>
        {
            var body = await Body.ReadAsync(http.Request);
            var code = body.Str("code", max: 20);
            body.Check();
            if (ctx.User.MfaSecret is null || !Security.VerifyTotp(ctx.User.MfaSecret, code))
            {
                throw new ApiException(400, BadCode);
            }
            ctx.User.MfaEnabled = true;
            await ctx.Db.SaveChangesAsync();
            await ctx.AuditAsync("auth.mfa_enabled", "user", ctx.User.Id);
            return Results.Ok(new { mfa_enabled = true });
        }).SignedIn();

        api.MapPost("/auth/logout", async (HttpContext http, Ctx ctx) =>
        {
            ctx.Db.Sessions.Remove(ctx.Session);
            await ctx.Db.SaveChangesAsync();
            await ctx.AuditAsync("auth.signed_out");
            http.Response.Cookies.Delete(Ctx.Cookie, new CookieOptions { Path = "/" });
            return Results.NoContent();
        }).SignedIn();

        api.MapGet("/me", (Ctx ctx) => Results.Ok(new
        {
            id = ctx.User.Id,
            name = ctx.User.Name,
            email = ctx.User.Email,
            language = ctx.User.Language,
            is_platform_admin = ctx.User.IsPlatformAdmin,
            mfa_enabled = ctx.User.MfaEnabled,
            mfa_setup_required = ctx.MfaSetupRequired,
            must_reset = ctx.User.MustReset,
            permissions = ctx.Permissions,
            csrf_token = ctx.Session.CsrfToken,
            organization = ctx.Org is null ? null : new { id = ctx.Org.Id, name = ctx.Org.Name, is_demo = ctx.Org.IsDemo },
        })).SignedIn();

        api.MapPatch("/me", async (HttpContext http, Ctx ctx) =>
        {
            var body = await Body.ReadAsync(http.Request);
            var language = body.StrOpt("language", pattern: "^(en|fr)$");
            var current = body.StrOpt("current_password", max: 200);
            var replacement = body.StrOpt("new_password", min: Security.MinPassword, max: 200);
            body.Check();
            if (language is not null)
            {
                ctx.User.Language = language;
            }
            if (replacement is not null)
            {
                if (!Security.VerifyPassword(ctx.User.PasswordHash, current ?? ""))
                {
                    throw new ApiException(400, "Current password is wrong");
                }
                (ctx.User.PasswordHash, ctx.User.MustReset) = (Security.HashPassword(replacement), false);
                await ctx.Db.Sessions
                    .Where(s => s.UserId == ctx.User.Id && s.TokenHash != ctx.Session.TokenHash).ExecuteDeleteAsync();
                await ctx.AuditAsync("auth.password_changed", "user", ctx.User.Id);
            }
            await ctx.Db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        }).SignedIn();
    }

    // ---------- users ----------

    private static JsonObject PublicUser(User u, IReadOnlyDictionary<int, string> roles) => new JsonObject
    {
        ["id"] = u.Id,
        ["name"] = u.Name,
        ["email"] = u.Email,
        ["role_id"] = u.RoleId,
        ["active"] = u.Active,
        ["mfa_enabled"] = u.MfaEnabled,
        ["must_reset"] = u.MustReset,
    }
        .With("attributes", u.Attributes)
        .With("role", u.RoleId is { } id ? roles.GetValueOrDefault(id, "") : "")
        .With("locked", u.LockedUntil > DateTimeOffset.UtcNow);

    private static Task<Dictionary<int, string>> RoleNamesAsync(Ctx ctx) =>
        ctx.Db.Roles.ToDictionaryAsync(r => r.Id, r => r.Name);

    /// <summary>Nobody can hand out, or manage an account holding, more access than they have.</summary>
    private static void WithinOwn(Ctx ctx, Dictionary<string, string[]> permissions)
    {
        if (permissions.Any(p => p.Value.Any(action => !ctx.Can(p.Key, action))))
        {
            throw new ApiException(403, "That role has permissions you do not hold yourself");
        }
    }

    private static void MapUsers(IEndpointRouteBuilder api)
    {
        // Every member needs names for owner pickers; the rest needs users:read.
        api.MapGet("/users", async (Ctx ctx) =>
        {
            _ = ctx.OrgId;
            var names = await RoleNamesAsync(ctx);
            var users = await ctx.Db.Users.OrderBy(u => u.Name).ToListAsync();
            return Results.Ok(ctx.Can("users", "read")
                ? users.Select(u => PublicUser(u, names))
                : users.Select(u => new JsonObject { ["id"] = u.Id, ["name"] = u.Name }));
        }).Member();

        api.MapGet("/users/{user_id:int}", async (int user_id, Ctx ctx) =>
        {
            var user = await ctx.RowAsync<User>(user_id, "User");
            var role = await ctx.Db.Roles.FirstOrDefaultAsync(r => r.Id == user.RoleId);
            var tasks = await ctx.Db.Tasks.Where(t => t.AssigneeId == user_id).OrderBy(t => t.DueDate).ToListAsync();
            var activity = await ctx.Db.AuditLog.AsNoTracking().Where(a => a.UserId == user_id)
                .OrderByDescending(a => a.Id).Take(50).ToListAsync();
            return Results.Ok(PublicUser(user, await RoleNamesAsync(ctx))
                .With("tasks", tasks)
                .With("activity", activity)
                .With("permissions", role?.Permissions ?? [])
                .With("counts", new { tasks = tasks.Count, roles = role is null ? 0 : 1, attributes = user.Attributes.Length }));
        }).Require("users");

        api.MapPost("/users", async (HttpContext http, Ctx ctx, AppSettings settings) =>
        {
            var body = await Body.ReadAsync(http.Request);
            var name = body.Str("name", min: 1, max: 100);
            var email = body.Email("email");
            var roleId = body.Int("role_id");
            var password = body.Str("password", min: Security.MinPassword, max: 200);
            var attributes = body.StrList("attributes");
            body.Check();
            WithinOwn(ctx, (await ctx.RowAsync<Role>(roleId, "Role")).Permissions);
            var user = new User
            {
                OrgId = ctx.OrgId, Email = email.ToLowerInvariant(), Name = name, RoleId = roleId,
                Attributes = attributes, MustReset = !settings.DemoMode,
                PasswordHash = Security.HashPassword(password),
            };
            ctx.Db.Users.Add(user);
            try
            {
                await ctx.Db.SaveChangesAsync();
            }
            catch (DbUpdateException e) when (Lookups.IsConflict(e))
            {
                throw new ApiException(409, "That email is already in use");
            }
            await ctx.AuditAsync("user.create", "user", user.Id, after: user);
            return Results.Json(PublicUser(user, await RoleNamesAsync(ctx)), statusCode: 201);
        }).Require("users", "create");

        api.MapPatch("/users/{user_id:int}", async (int user_id, HttpContext http, Ctx ctx) =>
        {
            var body = await Body.ReadAsync(http.Request);
            var name = body.StrOpt("name", max: 100);
            var roleId = body.IntOpt("role_id");
            var active = body.BoolOpt("active");
            var attributes = body.StrListOpt("attributes");
            var mustReset = body.BoolOpt("must_reset");
            var unlock = body.Bool("unlock");
            body.Check();
            var user = await ctx.RowAsync<User>(user_id, "User");
            var before = Json.Row(user);
            var previousRole = user.RoleId;
            if (previousRole is { } held)
            {
                WithinOwn(ctx, (await ctx.RowAsync<Role>(held, "Role")).Permissions);
            }
            if (roleId is { } wanted)
            {
                WithinOwn(ctx, (await ctx.RowAsync<Role>(wanted, "Role")).Permissions);
            }
            if (user_id == ctx.User.Id && (active == false || (roleId is not null && roleId != previousRole)))
            {
                throw new ApiException(400, "You cannot disable yourself or change your own role");
            }
            user.Name = name ?? user.Name;
            user.RoleId = roleId ?? user.RoleId;
            user.Active = active ?? user.Active;
            user.Attributes = attributes ?? user.Attributes;
            user.MustReset = mustReset ?? user.MustReset;
            if (unlock)
            {
                (user.LockedUntil, user.FailedLogins) = (null, 0);
            }
            await ctx.Db.SaveChangesAsync();
            if (active == false)
            {
                await ctx.Db.Sessions.Where(s => s.UserId == user_id).ExecuteDeleteAsync();
            }
            await ctx.AuditAsync("user.edit", "user", user_id, before, user);
            return Results.Ok(PublicUser(user, await RoleNamesAsync(ctx)));
        }).Require("users", "edit");
    }

    // ---------- roles ----------

    private sealed record RoleInput(string Name, Dictionary<string, string[]> Permissions, bool RequiresMfa)
    {
        public static async Task<RoleInput> ReadAsync(HttpContext http)
        {
            var body = await Body.ReadAsync(http.Request);
            var name = body.Str("name", min: 1, max: 60);
            var permissions = body.MapOpt<string[]>("permissions");
            var requiresMfa = body.Bool("requires_mfa");
            body.Check();
            if (permissions is null)
            {
                throw new ValidationException([new(["body", "permissions"], "Field required")]);
            }
            foreach (var (feature, actions) in permissions)
            {
                if (!Falcon.Data.Permissions.Features.Contains(feature) ||
                    actions.Except(Falcon.Data.Permissions.Actions).Any())
                {
                    throw new ApiException(422, $"Unknown permission: {feature} [{string.Join(", ", actions)}]");
                }
            }
            return new RoleInput(name, permissions, requiresMfa);
        }
    }

    private static void MapRoles(IEndpointRouteBuilder api)
    {
        api.MapGet("/roles", async (Ctx ctx) => Results.Ok(await ctx.Db.Roles.OrderBy(r => r.Id).ToListAsync()))
            .Require("users");

        api.MapPost("/roles", async (HttpContext http, Ctx ctx) =>
        {
            var input = await RoleInput.ReadAsync(http);
            WithinOwn(ctx, input.Permissions);
            var role = new Role
            {
                OrgId = ctx.OrgId, Name = input.Name, Permissions = input.Permissions, RequiresMfa = input.RequiresMfa,
            };
            ctx.Db.Roles.Add(role);
            try
            {
                await ctx.Db.SaveChangesAsync();
            }
            catch (DbUpdateException e) when (Lookups.IsConflict(e))
            {
                throw new ApiException(409, "A role with that name exists");
            }
            await ctx.AuditAsync("role.create", "role", role.Id, after: role);
            return Results.Json(role, Json.Options, statusCode: 201);
        }).Require("users", "create");

        api.MapPut("/roles/{role_id:int}", async (int role_id, HttpContext http, Ctx ctx) =>
        {
            var input = await RoleInput.ReadAsync(http);
            var role = await ctx.RowAsync<Role>(role_id, "Role");
            var before = Json.Row(role);
            WithinOwn(ctx, role.Permissions);
            WithinOwn(ctx, role.IsSystem ? [] : input.Permissions);
            // Built-in roles keep their name and permissions; only the MFA requirement changes.
            role.RequiresMfa = input.RequiresMfa;
            if (!role.IsSystem)
            {
                (role.Name, role.Permissions) = (input.Name, input.Permissions);
            }
            await ctx.Db.SaveChangesAsync();
            await ctx.AuditAsync("role.edit", "role", role_id, before, role);
            return Results.Ok(role);
        }).Require("users", "edit");
    }

    // ---------- organization settings, audit log, notifications ----------

    private static void MapOrganization(IEndpointRouteBuilder api)
    {
        api.MapGet("/organization", (Ctx ctx) => Results.Ok(ctx.Org)).Require("settings");

        api.MapPatch("/organization", async (HttpContext http, Ctx ctx) =>
        {
            var body = await Body.ReadAsync(http.Request);
            var name = body.StrOpt("name", min: 2, max: 100);
            var aiEnabled = body.BoolOpt("ai_enabled");
            var provider = body.StrOpt("ai_provider", pattern: "^(claude|ollama|mock)$");
            var limit = body.IntOpt("ai_token_limit", min: 0);
            var workflow = body.MapOpt<bool>("workflow");
            body.Check();
            var org = await ctx.Db.Organizations.FirstAsync(o => o.Id == ctx.OrgId);
            var before = Json.Row(org);
            org.Name = name ?? org.Name;
            org.AiEnabled = aiEnabled ?? org.AiEnabled;
            org.AiProvider = provider ?? org.AiProvider;
            org.AiTokenLimit = limit ?? org.AiTokenLimit;
            if (workflow is not null)
            {
                org.Workflow = org.Workflow.ToDictionary(p => p.Key, p => workflow.GetValueOrDefault(p.Key, p.Value));
            }
            await ctx.Db.SaveChangesAsync();
            await ctx.AuditAsync("organization.edit", "organization", ctx.OrgId, before, org);
            return Results.Ok(org);
        }).Require("settings", "edit");

        api.MapGet("/audit", async (Ctx ctx, int limit = 200, string action = "") =>
        {
            var query = ctx.Db.AuditLog.AsNoTracking();
            if (action.Length > 0)
            {
                query = query.Where(a => a.Action.StartsWith(action));
            }
            return Results.Ok(await query.OrderByDescending(a => a.Id).Take(Math.Clamp(limit, 0, 1000)).ToListAsync());
        }).Require("audit");

        api.MapGet("/notifications", async (Ctx ctx) => Results.Ok(await ctx.Db.Notifications
            .Where(n => n.UserId == ctx.User.Id).OrderByDescending(n => n.Id).Take(50).ToListAsync())).Member();

        api.MapPost("/notifications/read", async (Ctx ctx) =>
        {
            await ctx.Db.Notifications.Where(n => n.UserId == ctx.User.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(n => n.IsRead, true));
            return Results.NoContent();
        }).Member();
    }

    // ---------- platform administration (organization metadata only) ----------

    public sealed record PlatformOrganization(int Id, string Name, string Slug, string Status, string Plan, long Users,
        DateTimeOffset CreatedAt);

    private static void PlatformOnly(Ctx ctx)
    {
        if (!ctx.User.IsPlatformAdmin)
        {
            throw new ApiException(403, "Platform administrators only");
        }
    }

    private static void MapPlatform(IEndpointRouteBuilder api)
    {
        api.MapGet("/platform/organizations", async (Ctx ctx) =>
        {
            PlatformOnly(ctx);
            var user = ctx.User.Id;
            return Results.Ok(await ctx.Db.Database.SqlQuery<PlatformOrganization>(
                $"""
                SELECT id AS "Id", name AS "Name", slug AS "Slug", status AS "Status", plan AS "Plan",
                       users AS "Users", created_at AS "CreatedAt" FROM platform_orgs({user})
                """).ToListAsync());
        }).Member();

        api.MapPatch("/platform/organizations/{org_id:int}", async (int org_id, HttpContext http, Ctx ctx) =>
        {
            var body = await Body.ReadAsync(http.Request);
            var status = body.Str("status", pattern: "^(active|suspended)$");
            body.Check();
            PlatformOnly(ctx);
            var user = ctx.User.Id;
            var found = await ctx.Db.Database
                .SqlQuery<bool>($"SELECT platform_set_org_status({user}, {org_id}, {status}) AS \"Value\"")
                .ToListAsync();
            if (!found[0])
            {
                throw new ApiException(404, "Organization not found");
            }
            await ctx.AuditAsync("platform.org_status", "organization", org_id, after: new { status });
            return Results.Ok(new { ok = true });
        }).Member();
    }
}
