using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Falcon.Data;
using Microsoft.EntityFrameworkCore;

namespace Falcon.Api;

/// <summary>Plans and Stripe Checkout (test mode only). Inactive until test keys are configured.</summary>
public static class Billing
{
    private static readonly HttpClient Stripe = new() { Timeout = TimeSpan.FromSeconds(20) };

    // A live key is refused on purpose until billing has been reviewed.
    private static bool Configured(AppSettings settings) =>
        settings.StripeSecretKey.StartsWith("sk_test_", StringComparison.Ordinal) && settings.StripePriceId.Length > 0;

    /// <summary>Stripe's signature scheme: HMAC-SHA256 of "timestamp.payload"; old timestamps are replays.</summary>
    public static bool Verify(byte[] payload, string header, string secret, int toleranceSeconds = 300)
    {
        var parts = header.Split(',').Where(p => p.Contains('=')).Select(p => p.Split('=', 2)).ToList();
        var stamp = parts.FirstOrDefault(p => p[0] == "t")?[1] ?? "";
        if (secret.Length == 0 || !long.TryParse(stamp, System.Globalization.NumberStyles.None, null, out var time) ||
            Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - time) > toleranceSeconds)
        {
            return false;
        }
        var signed = Encoding.UTF8.GetBytes($"{stamp}.").Concat(payload).ToArray();
        var expected = Encoding.UTF8.GetBytes(
            Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), signed)));
        return parts.Any(p => p[0] == "v1" &&
                              CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(p[1]), expected));
    }

    public static void MapBilling(this IEndpointRouteBuilder routes)
    {
        var api = routes.MapGroup("/api/billing").WithTags("billing");

        api.MapGet("", (Ctx ctx, AppSettings settings) => Results.Ok(new
        {
            plan = ctx.Org!.Plan,
            plans = new[] { new { key = "free", name = "Free" }, new { key = "pro", name = "Pro" } },
            checkout_available = Configured(settings),
        })).Require("settings");

        api.MapPost("/checkout", async (Ctx ctx, AppSettings settings) =>
        {
            if (!Configured(settings))
            {
                throw new ApiException(503, "Billing is not configured. Set Stripe test keys to enable it.");
            }
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.stripe.com/v1/checkout/sessions")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["mode"] = "subscription",
                    ["line_items[0][price]"] = settings.StripePriceId,
                    ["line_items[0][quantity]"] = "1",
                    ["client_reference_id"] = ctx.OrgId.ToString(),
                    ["success_url"] = $"{settings.AppOrigin}/app/settings?checkout=done",
                    ["cancel_url"] = $"{settings.AppOrigin}/app/settings",
                }),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.ASCII.GetBytes($"{settings.StripeSecretKey}:")));
            using var reply = await Stripe.SendAsync(request);
            if (!reply.IsSuccessStatusCode)
            {
                throw new ApiException(502, "Stripe did not create a checkout session");
            }
            var url = JsonNode.Parse(await reply.Content.ReadAsStringAsync())!["url"]!.GetValue<string>();
            await ctx.AuditAsync("billing.checkout_started");
            return Results.Ok(new { url });
        }).Require("settings", "edit");

        // Called by Stripe, so there is no session; the signature is the authentication.
        api.MapPost("/webhook", async (HttpContext http, AppSettings settings, DbContextOptions<FalconDbContext> options) =>
        {
            using var buffer = new MemoryStream();
            await http.Request.Body.CopyToAsync(buffer);
            var payload = buffer.ToArray();
            if (!Verify(payload, http.Request.Headers["stripe-signature"].ToString(), settings.StripeWebhookSecret))
            {
                throw new ApiException(400, "Bad signature");
            }
            try
            {
                var message = JsonNode.Parse(payload);
                var session = message?["data"]?["object"];
                if (message?["type"]?.GetValue<string>() == "checkout.session.completed" &&
                    session?["payment_status"]?.GetValue<string>() == "paid" &&
                    int.TryParse(session["client_reference_id"]?.GetValue<string>(), out var orgId))
                {
                    await using var tenant = await Tenant.OpenAsync(options, orgId);
                    var org = await tenant.Db.Organizations.FirstOrDefaultAsync(o => o.Id == orgId);
                    if (org is not null)
                    {
                        org.Plan = "pro";
                        await tenant.CommitAsync();
                    }
                }
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException)
            {
                throw new ApiException(400, "Unreadable event");
            }
            return Results.Ok(new { received = true });
        });
    }
}
