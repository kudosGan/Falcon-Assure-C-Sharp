using System.Text.Json.Nodes;

namespace Falcon.Data;

/// <summary>
/// score            = likelihood x impact                       (1 to 25)
/// level            = Low 1-4, Medium 5-9, High 10-16, Critical 17-25
/// cumulative score = sum of residual scores of risks not avoided
/// maximum possible = 25 x number of risks not avoided
/// </summary>
public static class RiskScoring
{
    public static readonly string[] Likelihood = ["Rare", "Unlikely", "Possible", "Likely", "Highly Probable"];
    public static readonly string[] Impact = ["Insignificant", "Minor", "Moderate", "Major", "Severe"];
    public static readonly string[] Levels = ["Low", "Medium", "High", "Critical"];
    public static readonly string[] Statuses = ["unaddressed", "accepted", "avoided", "mitigated"];

    public static string Level(int score) =>
        score >= 17 ? "Critical" : score >= 10 ? "High" : score >= 5 ? "Medium" : "Low";

    public static int Residual(Risk risk) => risk.ResidualLikelihood * risk.ResidualImpact;

    public static JsonObject Decorate(Risk risk) => Json.Row(risk)
        .With("inherent_score", risk.Likelihood * risk.Impact)
        .With("residual_score", Residual(risk))
        .With("level", Level(Residual(risk)));

    public static JsonObject Summary(IReadOnlyCollection<Risk> risks)
    {
        var live = risks.Where(r => r.Status != "avoided").ToList();
        var byLevel = new JsonObject();
        foreach (var name in Levels)
        {
            byLevel[name] = live.Count(r => Level(Residual(r)) == name);
        }
        var byStatus = new JsonObject();
        foreach (var name in Statuses)
        {
            byStatus[name] = risks.Count(r => r.Status == name);
        }
        return new JsonObject
        {
            ["score"] = live.Sum(Residual),
            ["max_score"] = 25 * live.Count,
            ["by_level"] = byLevel,
            ["by_status"] = byStatus,
        };
    }

    /// <summary>matrix[likelihood-1][impact-1] = number of risks (residual rating).</summary>
    public static int[][] Matrix(IEnumerable<Risk> risks)
    {
        var grid = Enumerable.Range(0, 5).Select(_ => new int[5]).ToArray();
        foreach (var risk in risks.Where(r => r.Status != "avoided"))
        {
            grid[risk.ResidualLikelihood - 1][risk.ResidualImpact - 1]++;
        }
        return grid;
    }
}
