using Microsoft.EntityFrameworkCore;

namespace Falcon.Data;

public static class Permissions
{
    public static readonly string[] Actions = ["read", "create", "edit", "delete"];

    public static readonly string[] Features =
    [
        "frameworks", "systems", "assessments", "evidence", "policies", "risks",
        "plans", "reports", "ai", "users", "settings", "audit",
    ];

    /// <summary>Letters: r read, c create, e edit, d delete.</summary>
    private static Dictionary<string, string[]> Of(params (string Feature, string Letters)[] grants) =>
        grants.ToDictionary(g => g.Feature, g => g.Letters.Select(c => Actions["rced".IndexOf(c)]).ToArray());

    public static IEnumerable<(string Name, Dictionary<string, string[]> Permissions)> DefaultRoles()
    {
        yield return ("Org Admin", Features.ToDictionary(f => f, _ => Actions.ToArray()));

        var manager = Features.ToDictionary(f => f, _ => Actions.ToArray());
        foreach (var feature in new[] { "users", "settings", "audit" })
        {
            manager[feature] = ["read"];
        }
        yield return ("Compliance Manager", manager);

        yield return ("Control Owner", Of(("frameworks", "r"), ("systems", "r"), ("assessments", "re"),
            ("evidence", "rc"), ("policies", "r"), ("risks", "r"), ("plans", "re"), ("reports", "r"), ("ai", "rc")));

        yield return ("Auditor", Features.ToDictionary(f => f, _ => new[] { "read" }));
    }
}

public static class Organizations
{
    /// <summary>
    /// Creates an organization with its default roles and leaves the transaction scoped to it.
    /// Returns the organization id and the role ids by name.
    /// </summary>
    public static async Task<(int OrgId, Dictionary<string, int> Roles)> CreateAsync(FalconDbContext db,
        string name, string slug)
    {
        var id = (await db.Database.SqlQuery<int>($"SELECT org_create({name}, {slug}) AS \"Value\"").ToListAsync())[0];
        await Tenant.SetAsync(db, id);
        var roles = Permissions.DefaultRoles()
            .Select(r => new Role { OrgId = id, Name = r.Name, Permissions = r.Permissions, IsSystem = true })
            .ToList();
        db.Roles.AddRange(roles);
        await db.SaveChangesAsync();
        return (id, roles.ToDictionary(r => r.Name, r => r.Id));
    }
}
