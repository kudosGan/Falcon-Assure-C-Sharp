using Falcon.Data;

namespace Falcon.Tests;

public sealed class SettingsTests
{
    [Fact]
    public void Env_file_allows_comments_and_hashes_inside_values()
    {
        var values = AppSettings.ParseEnv(
            ["# a comment", "DEPLOYMENT_MODE=multi      # single | multi", "APP_DB_PASSWORD=ab#cd", "EMPTY="]);

        Assert.Equal("multi", values["DEPLOYMENT_MODE"]);
        Assert.Equal("ab#cd", values["APP_DB_PASSWORD"]);
        Assert.Equal("", values["EMPTY"]);
        Assert.Equal(3, values.Count);
    }

    [Fact]
    public void Defaults_use_this_projects_ports()
    {
        var settings = new AppSettings(_ => null);

        Assert.Equal(5433, settings.DbPort);
        Assert.Equal("http://localhost:5273", settings.AppOrigin);
        Assert.Equal("http://localhost:4421", settings.AcademyUrl);
    }
}
