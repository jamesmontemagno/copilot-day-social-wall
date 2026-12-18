using System.Net;
using System.Text.RegularExpressions;
using EventWall.Api.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace EventWall.Api.Tests;

public sealed class SiteShellTests
{
    private static string Template(string role) => $"""
        <!doctype html>
        <html lang="en">
          <head>
            <meta name="eventwall-role" content="{role}" />
            <meta name="theme-color" content="#101116" />
            <meta name="description" content="Placeholder description." />
            <title>Placeholder title</title>
          </head>
          <body><div id="root"></div></body>
        </html>
        """;

    [Fact]
    public void Copilot_wall_shell_encodes_event_branding_into_social_metadata()
    {
        var metadata = SiteShell.Describe(SiteRole.Public, Configuration("copilotday", "Copilot <Day> & \"Friends\""));

        var html = SiteShell.Render(Template("public"), metadata, "https://wall.example");

        Assert.Contains("<html data-event-theme=\"copilotday\" lang=\"en\">", html);
        Assert.DoesNotContain("<Day>", html);
        Assert.DoesNotContain("Placeholder", html);
        Assert.Equal("Live wall · Copilot <Day> & \"Friends\"", Title(html));
        Assert.Equal("Live wall · Copilot <Day> & \"Friends\"", Meta(html, "property", "og:title"));
        Assert.Equal("Approved questions and moments from Copilot <Day> & \"Friends\".", Meta(html, "name", "description"));
        Assert.Equal("#000000", Meta(html, "name", "theme-color"));
        Assert.Equal("https://wall.example/", Meta(html, "property", "og:url"));
        Assert.Equal("https://wall.example/copilotday/social-card.png", Meta(html, "property", "og:image"));
        Assert.Equal("summary_large_image", Meta(html, "name", "twitter:card"));
        Assert.Contains("<link rel=\"icon\" type=\"image/svg+xml\" href=\"https://wall.example/copilotday/favicon.svg\">", html);
        Assert.Null(Meta(html, "name", "robots"));
    }

    [Fact]
    public void Admin_shell_is_not_indexed_or_shared()
    {
        var html = SiteShell.Render(Template("admin"),
            SiteShell.Describe(SiteRole.Admin, Configuration("copilotday", "GitHub Copilot Day")), "https://admin.example");

        Assert.Equal("Staff console · GitHub Copilot Day", Title(html));
        Assert.Equal("noindex, nofollow", Meta(html, "name", "robots"));
        Assert.DoesNotContain("og:", html);
        Assert.DoesNotContain("twitter:", html);
    }

    [Theory]
    [InlineData("Public")]
    [InlineData("Admin")]
    public async Task React_sites_render_the_shell_for_every_page_route(string role)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"eventwall-shell-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(directory, "copilotday"));
        try
        {
            File.WriteAllText(Path.Combine(directory, "copilotday", "favicon.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\"/>");
            using var factory = new Factory(role, directory);
            using var client = factory.CreateClient();

            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/")).StatusCode);

            File.WriteAllText(Path.Combine(directory, "index.html"), Template(role.ToLowerInvariant()));
            foreach (var path in new[] { "/", "/index.html", "/live/deep-link" })
            {
                var response = await client.GetAsync(path);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.Equal("text/html", response.Content.Headers.ContentType!.MediaType);
                Assert.True(response.Headers.CacheControl!.NoCache);
                Assert.Equal(role == "Admin", response.Headers.Contains("X-Robots-Tag"));
                // X's video host rejects hotlinked playback that carries our referrer.
                Assert.Equal("same-origin", response.Headers.GetValues("Referrer-Policy").Single());
                var html = await response.Content.ReadAsStringAsync();
                Assert.Contains("<html data-event-theme=\"copilotday\"", html);
                Assert.Equal(role == "Admin" ? "noindex, nofollow" : null, Meta(html, "name", "robots"));
                Assert.Equal(role == "Admin" ? null : "http://localhost/copilotday/social-card.png", Meta(html, "property", "og:image"));
            }

            var icon = await client.GetAsync("/copilotday/favicon.svg");
            Assert.Equal(HttpStatusCode.OK, icon.StatusCode);
            Assert.Equal("image/svg+xml", icon.Content.Headers.ContentType!.MediaType);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    private static EventConfiguration Configuration(string theme, string name) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Event:Theme"] = theme,
            ["Event:Name"] = name
        }).Build());

    internal static string? Title(string html) =>
        Regex.Match(html, "<title>(.*?)</title>", RegexOptions.Singleline) is { Success: true } match
            ? WebUtility.HtmlDecode(match.Groups[1].Value)
            : null;

    internal static string? Meta(string html, string kind, string name)
    {
        var matches = Regex.Matches(html, $"<meta {kind}=\"{Regex.Escape(name)}\" content=\"([^\"]*)\"");
        Assert.True(matches.Count <= 1, $"Expected at most one {name} tag.");
        return matches.Count == 0 ? null : WebUtility.HtmlDecode(matches[0].Groups[1].Value);
    }

    private sealed class Factory(string role, string root) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) =>
            builder.UseEnvironment("Development").UseWebRoot(root)
                .UseSetting("Deployment:Role", role)
                .UseSetting("ConnectionStrings:EventWall", $"Data Source={Path.Combine(root, "test.db")};Pooling=False")
                .UseSetting("Database:Provider", "Sqlite")
                .UseSetting("Demo:Enabled", "false")
                .UseSetting("Event:Theme", "copilotday")
                .UseSetting("Logging:LogLevel:Default", "Warning")
                .UseSetting("STAFF_PASSCODE", "test-only-staff-passcode");
    }
}
