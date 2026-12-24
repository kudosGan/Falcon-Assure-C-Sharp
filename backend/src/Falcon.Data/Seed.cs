using System.Text;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;

namespace Falcon.Data;

/// <summary>
/// Demo data: two fictional organizations, clearly marked. Safe to re-run; reset rebuilds them.
/// Demo mode only. The password of every demo account is <see cref="Password"/>.
/// </summary>
public sealed class Seed(AppSettings settings)
{
    public const string Password = "Demo-Falcon-2026!";

    private static readonly (string Name, string Slug, string Domain)[] Orgs =
    [
        ("Northwind Aerospace (Demo)", "demo-northwind", "northwind.example"),
        ("Maple Health Services (Demo)", "demo-maple", "maple.example"),
    ];

    private static readonly (string Key, string Name, string Role)[] People =
    [
        ("admin", "Alex Admin", "Org Admin"), ("manager", "Morgan Manager", "Compliance Manager"),
        ("owner", "Casey Owner", "Control Owner"), ("auditor", "Jordan Auditor", "Auditor"),
    ];

    private static readonly Dictionary<string, string> Statements = new()
    {
        ["compliant"] = "DEMO: The IT operations team performs this monthly and keeps the ticket as a record.",
        ["deficient"] = "DEMO: A procedure exists but has not been followed since the last reorganization.",
    };

    public async Task<string> RunAsync(bool reset = false)
    {
        if (!settings.DemoMode)
        {
            throw new InvalidOperationException("DEMO_MODE is off; demo data was not created.");
        }
        var options = FalconDbContext.Options(settings.OwnerConnectionString);
        await using var db = new FalconDbContext(options);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var storage = new Storage(settings);

        var existing = await db.Organizations.Where(o => o.IsDemo).Select(o => o.Id).ToListAsync();
        if (existing.Count > 0 && !reset)
        {
            return "Demo data already present (use --reset to rebuild).";
        }
        foreach (var id in existing) // the audit log is append-only, so its rows stay
        {
            await db.Tasks.Where(x => x.OrgId == id).ExecuteDeleteAsync();
            await db.Plans.Where(x => x.OrgId == id).ExecuteDeleteAsync();
            await db.Risks.Where(x => x.OrgId == id).ExecuteDeleteAsync();
            await db.Assessments.Where(x => x.OrgId == id).ExecuteDeleteAsync();
            await db.Policies.Where(x => x.OrgId == id).ExecuteDeleteAsync();
            await db.Systems.Where(x => x.OrgId == id).ExecuteDeleteAsync();
            await db.Users.Where(x => x.OrgId == id).ExecuteDeleteAsync();
            await db.Organizations.Where(x => x.Id == id).ExecuteDeleteAsync();
        }

        var password = Security.HashPassword(Password);
        foreach (var (name, slug, domain) in Orgs)
        {
            await Tenant.SetAsync(db, null);
            await SeedOrganizationAsync(db, storage, name, slug, domain, password);
        }
        if (!await db.Users.AnyAsync(u => u.IsPlatformAdmin))
        {
            db.Users.Add(new User
            {
                Email = "platform@falcon.example", Name = "Platform Admin (demo)",
                PasswordHash = password, IsPlatformAdmin = true,
            });
        }
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return $"Demo data ready. Sign in as admin@northwind.example / {Password}";
    }

    private async Task SeedOrganizationAsync(FalconDbContext db, Storage storage, string name, string slug,
        string domain, string password)
    {
        var (orgId, roles) = await Organizations.CreateAsync(db, name, slug);
        var org = await db.Organizations.FirstAsync(o => o.Id == orgId);
        (org.IsDemo, org.AiProvider) = (true, "claude");

        var users = new Dictionary<string, int>();
        foreach (var (key, full, role) in People)
        {
            var user = new User
            {
                OrgId = orgId, Email = $"{key}@{domain}", Name = $"{full} (demo)",
                PasswordHash = password, RoleId = roles[role],
            };
            db.Users.Add(user);
            await db.SaveChangesAsync();
            users[key] = user.Id;
        }

        var compliance = new Compliance(db, new Mail(settings));
        var files = new EvidenceFiles(settings, storage);
        var nist = await new Catalog(settings).ImportNistAsync(db);
        var baseline = await db.Baselines.FirstAsync(b => b.FrameworkId == nist && b.Name == "Low" && b.OrgId == null);
        var pks = await (from member in db.BaselineControls
                         join control in db.Controls on member.ControlPk equals control.Id
                         where member.BaselineId == baseline.Id
                         orderby control.Sort
                         select control.Id).ToListAsync();

        async Task<SystemRecord> AddSystem(string title, string description, bool common = false, int? take = null)
        {
            var record = new SystemRecord
            {
                OrgId = orgId, Name = title, Description = description,
                Scope = "DEMO: all components, users and data of the service.", OwnerId = users["owner"],
                FrameworkId = nist, BaselineId = baseline.Id, IsCommonService = common,
            };
            db.Systems.Add(record);
            await db.SaveChangesAsync();
            await compliance.CreateAssessmentsAsync(record, take is { } n ? pks.Take(n) : pks);
            await Search.IndexAsync(db, orgId, "system", record.Id, title, $"{title}. {description}", record.Id);
            return record;
        }

        var service = await AddSystem("Corporate Identity Service", "DEMO shared sign-in and account management.",
            true, 25);
        var portal = await AddSystem("Supplier Portal", "DEMO web portal where suppliers exchange purchase orders.");
        var payroll = await AddSystem("Payroll System", "DEMO payroll processing for employees.", take: 40);
        foreach (var record in new[] { service, portal, payroll })
        {
            record.Stage = "assess";
        }
        await db.SaveChangesAsync();

        var patterns = new (SystemRecord System, List<string> Statuses)[]
        {
            (service, [.. Enumerable.Repeat("compliant", 8), "deficient", .. Enumerable.Repeat("compliant", 3)]),
            (portal, [.. Enumerable.Repeat("compliant", 6),
                .. Enumerable.Repeat(new[] { "deficient", "compliant", "deficient", "compliant" }, 4).SelectMany(x => x)]),
            (payroll, [.. Enumerable.Repeat(new[] { "compliant", "deficient", "compliant" }, 3).SelectMany(x => x)]),
        };
        foreach (var (system, statuses) in patterns)
        {
            var items = await db.Assessments.Where(a => a.SystemId == system.Id).OrderBy(a => a.Id).ToListAsync();
            foreach (var (item, i) in items.Take(statuses.Count).Select((item, i) => (item, i)))
            {
                var status = statuses[i];
                var done = status == "compliant";
                item.Status = status;
                item.Maturity = done ? 3 : 1;
                item.Statement = Statements[status];
                item.Priority = status == "deficient" && i % 2 == 0;
                item.ReviewState = done ? "approved" : "draft";
                item.ApprovedBy = done ? users["manager"] : null;
                item.ApprovedAt = done ? DateTimeOffset.UtcNow : null;
                await db.SaveChangesAsync();
                await Search.IndexAssessmentAsync(db, item);
                if (done)
                {
                    var note = "DEMO EVIDENCE - fictional\n\nMonthly check completed. Ticket DEMO-100.\n";
                    await files.StoreAsync(db, orgId, item, $"demo-record-{i + 1}.txt",
                        Encoding.UTF8.GetBytes(note), users["owner"]);
                }
                else
                {
                    await compliance.FlagRiskAsync(item);
                }
            }
        }
        await compliance.InheritAsync(payroll, service, users["manager"]);

        const string body = "DEMO POLICY\n\nAccess is granted by role, approved by the data owner and reviewed quarterly.";
        var policy = new Policy
        {
            OrgId = orgId, Name = "Access Control Policy (Demo)", Status = "published", OwnerId = users["manager"],
            ReviewDue = Compliance.Today.AddDays(200), AssessmentStatus = "compliant", Maturity = 3,
        };
        db.Policies.Add(policy);
        await db.SaveChangesAsync();
        db.PolicyVersions.Add(new PolicyVersion
        {
            OrgId = orgId, PolicyId = policy.Id, Version = 1, Body = body, CreatedBy = users["manager"],
        });
        db.PolicyControls.AddRange(pks.Take(3)
            .Select(pk => new PolicyControl { OrgId = orgId, PolicyId = policy.Id, ControlPk = pk }));
        await db.SaveChangesAsync();
        await Search.IndexAsync(db, orgId, "policy", policy.Id, policy.Name, body);

        foreach (var (title, system, likelihood, impact, residualLikelihood, residualImpact, status) in new[]
        {
            ("Supplier phishing leads to stolen credentials", portal, 4, 4, 3, 3, "mitigated"),
            ("Unpatched web server is exploited", portal, 3, 5, 3, 5, "unaddressed"),
            ("Payroll data sent to the wrong recipient", payroll, 2, 4, 2, 4, "accepted"),
            ("Legacy file transfer exposes records", payroll, 3, 4, 1, 2, "avoided"),
        })
        {
            var risk = new Risk
            {
                OrgId = orgId, Title = $"DEMO: {title}", SystemId = system.Id, Likelihood = likelihood,
                Impact = impact, ResidualLikelihood = residualLikelihood, ResidualImpact = residualImpact,
                Status = status, OwnerId = users["manager"], Treatment = "DEMO: tracked in the remediation plan.",
            };
            db.Risks.Add(risk);
            await db.SaveChangesAsync();
            await Search.IndexAsync(db, orgId, "risk", risk.Id, risk.Title, risk.Title, system.Id);
        }

        var plan = new Plan
        {
            OrgId = orgId, SystemId = portal.Id, OwnerId = users["manager"], Name = "Portal remediation (Demo)",
            Description = "DEMO plan to close portal gaps.",
        };
        db.Plans.Add(plan);
        await db.SaveChangesAsync();
        var today = Compliance.Today;
        int? previous = null;
        foreach (var (title, start, length, status, milestone) in new[]
        {
            ("Confirm scope of deficient controls", -20, 7, "done", false),
            ("Update account procedures", -12, 20, "doing", false),
            ("Patch web servers", 3, 14, "todo", false),
            ("Evidence collection", 18, 10, "todo", false),
            ("Ready for review", 30, 0, "todo", true),
        })
        {
            var task = new PlanTask
            {
                OrgId = orgId, PlanId = plan.Id, Title = title, Status = status, StartDate = today.AddDays(start),
                DueDate = today.AddDays(start + length), AssigneeId = users["owner"], IsMilestone = milestone,
                DependsOn = previous,
            };
            db.Tasks.Add(task);
            await db.SaveChangesAsync();
            previous = task.Id;
        }
        db.Tasks.Add(new PlanTask
        {
            OrgId = orgId, PlanId = plan.Id, ParentId = previous, Title = "Send evidence index",
            StartDate = today.AddDays(28), DueDate = today.AddDays(30), AssigneeId = users["manager"],
        });

        // Fictional history so the trend charts have something to show.
        await compliance.TakeSnapshotAsync(orgId);
        var current = (await db.Snapshots.AsNoTracking().FirstAsync(s => s.OrgId == orgId && s.Day == today)).Data;
        for (var back = 30; back > 0; back -= 3)
        {
            var data = current.DeepClone();
            var counts = data["compliance"]!.AsObject();
            counts["compliant"] = Math.Max(counts["compliant"]!.GetValue<int>() - back / 2, 0);
            counts["incomplete"] = counts["incomplete"]!.GetValue<int>() + back / 2;
            data["risk"]!["score"] = data["risk"]!["score"]!.GetValue<int>() + back / 2;
            db.Snapshots.Add(new Snapshot { OrgId = orgId, Day = today.AddDays(-back), Data = data });
        }
        await db.SaveChangesAsync();
    }
}
