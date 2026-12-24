using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Falcon.Data;

namespace Falcon.Tests;

/// <summary>Readiness pack, custom frameworks, billing webhook.</summary>
[Collection("api")]
public sealed class MoreTests(Server server)
{
    [Fact]
    public async Task Cpcsc_level_1_checklist()
    {
        var org = await server.NewOrgAsync();
        var pack = await org.Admin.GetAsync("/api/readiness");
        Assert.Equal(["13", "98", "130+"], pack["levels"]!.AsArray().Select(l => (string)l!["controls"]!));
        var system = (int)(await org.Admin.OkAsync("POST", "/api/systems", new
        {
            name = "Supplier", framework_id = (int)pack["framework_id"]!, baseline_id = (int)pack["baseline_id"]!,
        }))["id"]!;
        var mine = (await org.Admin.GetAsync("/api/readiness"))["systems"]![0]!;
        Assert.Equal(13, (int)mine["total"]!);
        Assert.All(mine["steps"]!.AsObject(), step => Assert.False((bool)step.Value!));
        foreach (var record in await org.AssessmentsAsync(system))
        {
            await org.Admin.OkAsync("PATCH", $"/api/assessments/{record["id"]}",
                new { status = "deficient", statement = "Gap" });
        }
        mine = (await org.Admin.GetAsync("/api/readiness"))["systems"]![0]!;
        Assert.True((bool)mine["steps"]!["assess"]!);
        Assert.False((bool)mine["steps"]!["plan"]!);
        Assert.Equal(0, (int)mine["met"]!);
    }

    [Fact]
    public async Task A_custom_framework_can_be_written_by_hand()
    {
        var org = await server.NewOrgAsync();
        var other = await server.NewOrgAsync();
        var framework = await org.Admin.OkAsync("POST", "/api/frameworks",
            new { key = "house", name = "House rules", version = "1" });
        var url = $"/api/frameworks/{framework["id"]}/controls";
        await org.Admin.OkAsync("POST", url, new { control_id = "H-1", title = "Lock the door" });
        Assert.Equal(HttpStatusCode.Conflict,
            await org.Admin.StatusAsync("POST", url, new { control_id = "H-1", title = "Again" }));
        Assert.Equal(HttpStatusCode.NotFound,
            await other.Admin.StatusAsync("POST", url, new { control_id = "H-2", title = "x" }));
        Assert.Equal(HttpStatusCode.Forbidden, await org.Admin.StatusAsync("POST",
            $"/api/frameworks/{org.FrameworkId}/controls", new { control_id = "X", title = "x" }));
        var found = await org.Admin.GetAsync($"{url}?q=door");
        Assert.Equal(1, (int)found["total"]!);
        Assert.Equal(HttpStatusCode.NoContent,
            await org.Admin.StatusAsync("DELETE", $"/api/frameworks/{framework["id"]}"));
    }

    [Fact]
    public async Task The_framework_csv_has_every_control_and_respects_organizations()
    {
        var org = await server.NewOrgAsync();
        var other = await server.NewOrgAsync();
        var framework = await org.Admin.OkAsync("POST", "/api/frameworks",
            new { key = "csv", name = "CSV set", version = "1" });
        await org.Admin.OkAsync("POST", $"/api/frameworks/{framework["id"]}/controls",
            new { control_id = "C-1", title = "=HYPERLINK(1)", statement = "Say, \"yes\"\nTwice" });
        var url = $"/api/frameworks/{framework["id"]}/controls.csv";
        var reply = await org.Admin.SendAsync("GET", url);
        Assert.Equal("CSV-set-1.csv", reply.Content.Headers.ContentDisposition!.FileName!.Trim('"'));
        var text = await reply.Content.ReadAsStringAsync();
        Assert.Contains("C-1,'=HYPERLINK(1),,\"Say, \"\"yes\"\"\nTwice\"", text);
        Assert.Equal(HttpStatusCode.NotFound, await other.Admin.StatusAsync("GET", url));
    }

    private static string Signed(byte[] payload, string secret, long at)
    {
        var digest = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret),
            (byte[])[.. Encoding.UTF8.GetBytes($"{at}."), .. payload]);
        return $"t={at},v1={Convert.ToHexStringLower(digest)}";
    }

    [Fact]
    public async Task The_stripe_webhook_changes_the_plan_only_when_signed()
    {
        var org = await server.NewOrgAsync();
        var body = Encoding.UTF8.GetBytes(new JsonObject
        {
            ["type"] = "checkout.session.completed",
            ["data"] = new JsonObject
            {
                ["object"] = new JsonObject { ["client_reference_id"] = org.Id.ToString(), ["payment_status"] = "paid" },
            },
        }.ToJsonString());

        Task<HttpResponseMessage> Post(string signature)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/billing/webhook")
            {
                Content = new ByteArrayContent(body),
            };
            request.Headers.Add("stripe-signature", signature);
            return server.NewClient().Http.SendAsync(request);
        }

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(Signed(body, "wrong", now))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(Signed(body, "whsec_test", now - 3600))).StatusCode);
        Assert.Equal("free", (string)(await org.Admin.GetAsync("/api/billing"))["plan"]!);
        Assert.Equal(HttpStatusCode.OK, (await Post(Signed(body, "whsec_test", now))).StatusCode);
        Assert.Equal("pro", (string)(await org.Admin.GetAsync("/api/billing"))["plan"]!);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, await org.Admin.StatusAsync("POST", "/api/billing/checkout"));
    }
}
