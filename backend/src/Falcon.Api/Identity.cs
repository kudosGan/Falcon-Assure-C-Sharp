using Falcon.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Falcon.Api;

/// <summary>ASP.NET Core Identity uses Argon2id instead of its default PBKDF2.</summary>
public sealed class Argon2PasswordHasher : IPasswordHasher<User>
{
    public string HashPassword(User user, string password) => Security.HashPassword(password);

    public PasswordVerificationResult VerifyHashedPassword(User user, string hashedPassword, string providedPassword) =>
        Security.VerifyPassword(hashedPassword, providedPassword)
            ? PasswordVerificationResult.Success
            : PasswordVerificationResult.Failed;
}

/// <summary>Identity's view of the users table, on the current tenant transaction.</summary>
public sealed class UserStore(FalconDbContext db) : IUserPasswordStore<User>, IUserLockoutStore<User>
{
    public Task<string> GetUserIdAsync(User user, CancellationToken cancel) => Task.FromResult(user.Id.ToString());
    public Task<string?> GetUserNameAsync(User user, CancellationToken cancel) => Task.FromResult<string?>(user.Email);
    public Task<string?> GetNormalizedUserNameAsync(User user, CancellationToken cancel) =>
        Task.FromResult<string?>(user.Email.ToLowerInvariant());

    public Task SetUserNameAsync(User user, string? userName, CancellationToken cancel) => Task.CompletedTask;
    public Task SetNormalizedUserNameAsync(User user, string? name, CancellationToken cancel) => Task.CompletedTask;

    public async Task<IdentityResult> CreateAsync(User user, CancellationToken cancel)
    {
        db.Users.Add(user);
        await db.SaveChangesAsync(cancel);
        return IdentityResult.Success;
    }

    public async Task<IdentityResult> UpdateAsync(User user, CancellationToken cancel)
    {
        await db.SaveChangesAsync(cancel);
        return IdentityResult.Success;
    }

    public async Task<IdentityResult> DeleteAsync(User user, CancellationToken cancel)
    {
        db.Users.Remove(user);
        await db.SaveChangesAsync(cancel);
        return IdentityResult.Success;
    }

    public Task<User?> FindByIdAsync(string userId, CancellationToken cancel) =>
        db.Users.FirstOrDefaultAsync(u => u.Id == int.Parse(userId), cancel);

    public Task<User?> FindByNameAsync(string normalizedUserName, CancellationToken cancel) =>
        db.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == normalizedUserName.ToLower(), cancel);

    public Task SetPasswordHashAsync(User user, string? passwordHash, CancellationToken cancel)
    {
        user.PasswordHash = passwordHash ?? "";
        return Task.CompletedTask;
    }

    public Task<string?> GetPasswordHashAsync(User user, CancellationToken cancel) =>
        Task.FromResult<string?>(user.PasswordHash);

    public Task<bool> HasPasswordAsync(User user, CancellationToken cancel) =>
        Task.FromResult(user.PasswordHash.Length > 0);

    public Task<DateTimeOffset?> GetLockoutEndDateAsync(User user, CancellationToken cancel) =>
        Task.FromResult(user.LockedUntil);

    public Task SetLockoutEndDateAsync(User user, DateTimeOffset? lockoutEnd, CancellationToken cancel)
    {
        user.LockedUntil = lockoutEnd?.ToUniversalTime();
        return Task.CompletedTask;
    }

    public Task<int> IncrementAccessFailedCountAsync(User user, CancellationToken cancel) =>
        Task.FromResult(++user.FailedLogins);

    public Task ResetAccessFailedCountAsync(User user, CancellationToken cancel)
    {
        user.FailedLogins = 0;
        return Task.CompletedTask;
    }

    public Task<int> GetAccessFailedCountAsync(User user, CancellationToken cancel) =>
        Task.FromResult(user.FailedLogins);

    public Task<bool> GetLockoutEnabledAsync(User user, CancellationToken cancel) => Task.FromResult(true);
    public Task SetLockoutEnabledAsync(User user, bool enabled, CancellationToken cancel) => Task.CompletedTask;

    public void Dispose()
    {
    }
}

/// <summary>A UserManager bound to the transaction of the sign-in being handled.</summary>
public sealed class UserManagers(IPasswordHasher<User> hasher, IServiceProvider services, ILoggerFactory logs)
{
    public const int LockAfter = 5;
    public static readonly TimeSpan LockFor = TimeSpan.FromMinutes(15);

    private static readonly IOptions<IdentityOptions> Policy = Options.Create(new IdentityOptions
    {
        Lockout = { MaxFailedAccessAttempts = LockAfter, DefaultLockoutTimeSpan = LockFor, AllowedForNewUsers = true },
    });

    public UserManager<User> For(FalconDbContext db) => new(
        new UserStore(db), Policy, hasher, [], [], new UpperInvariantLookupNormalizer(), new IdentityErrorDescriber(),
        services, logs.CreateLogger<UserManager<User>>());
}
