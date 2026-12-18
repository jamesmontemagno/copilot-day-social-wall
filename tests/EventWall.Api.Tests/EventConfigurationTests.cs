using EventWall.Api.Services;
using EventWall.Api.Data;
using EventWall.Api.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace EventWall.Api.Tests;

public class EventConfigurationTests
{
    [Fact]
    public async Task Branding_updates_preserve_intake_state_and_reject_a_second_event()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var database = new EventWallDbContext(
            new DbContextOptionsBuilder<EventWallDbContext>().UseSqlite(connection).Options);
        await database.Database.EnsureCreatedAsync();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Event:Slug"] = "my-event",
            ["Event:Name"] = "Original name"
        }).Build();
        await EventSeeder.SeedAsync(database, configuration);
        var settings = await database.Events.SingleAsync();
        settings.SubmissionsOpen = true;
        await database.SaveChangesAsync();
        configuration["Event:Name"] = "Updated name";
        await EventSeeder.SeedAsync(database, configuration);
        Assert.Equal("Updated name", settings.Name);
        Assert.True(settings.SubmissionsOpen);
        configuration["Event:Slug"] = "another-event";
        await Assert.ThrowsAsync<InvalidOperationException>(() => EventSeeder.SeedAsync(database, configuration));
        Assert.Single(await database.Events.ToListAsync());
    }

    [Theory]
    [InlineData("Hello #My_Event!", true)]
    [InlineData("See you at C++ Days", true)]
    [InlineData("See you at c++   days", true)]
    [InlineData("#My_Event_extra", false)]
    [InlineData("#My_Event\u0301", false)]
    [InlineData("Ccc Days", false)]
    [InlineData("#communityevent", false)]
    public void Matching_uses_configured_literal_terms_and_tag_boundaries(string text, bool matches)
    {
        var configuration = new EventConfiguration(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Event:Name"] = "C++ Days",
            ["Event:QuestionHashtag"] = "#My_Event"
        }).Build());
        Assert.Equal(matches, configuration.Matches(text));
        Assert.Equal("(#My_Event OR \"C++ Days\") -is:retweet -is:reply -is:quote", configuration.XQuery);
        Assert.Equal("My_Event", configuration.Hashtag);
    }

    [Fact]
    public void Additional_hashtags_extend_matching_and_X_query()
    {
        var configuration = new EventConfiguration(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Event:Name"] = "GitHub Copilot Day",
            ["Event:QuestionHashtag"] = "#GitHubCopilotDay",
            ["Event:AdditionalHashtags"] = "#CopilotFusionSweepstakes, #githubcopilotday",
            ["Event:AdditionalHashtags:0"] = "#copilotfusionsweepstakes",
        }).Build());

        Assert.Equal(["#GitHubCopilotDay", "#CopilotFusionSweepstakes"], configuration.Hashtags);
        Assert.Equal("(#GitHubCopilotDay OR #CopilotFusionSweepstakes OR \"GitHub Copilot Day\") -is:retweet -is:reply -is:quote", configuration.XQuery);
        Assert.True(configuration.Matches("Entered the #copilotfusionsweepstakes!"));
        Assert.False(configuration.Matches("#CopilotFusionSweepstakes2027"));
        Assert.Throws<InvalidOperationException>(() => new EventConfiguration(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Event:AdditionalHashtags"] = "#ok, not-a-tag" }).Build()));
    }

    [Theory]
    [InlineData("Event:Name", " ")]
    [InlineData("Event:Name", "event\nname")]
    [InlineData("Event:QuestionHashtag", "#")]
    [InlineData("Event:QuestionHashtag", "#event OR #other")]
    [InlineData("Event:Slug", "two events")]
    public void Invalid_event_configuration_fails_explicitly(string key, string value)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { [key] = value }).Build();
        Assert.Throws<InvalidOperationException>(() => new EventConfiguration(configuration));
    }

    [Fact]
    public void Event_theme_defaults_to_copilotday_and_validates_case_insensitively()
    {
        Assert.Equal("copilotday", new EventConfiguration(null).Theme);
        var configuration = new EventConfiguration(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Event:Theme"] = "CopilotDay" }).Build());
        Assert.Equal("copilotday", configuration.Theme);

        var invalid = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Event:Theme"] = "unknown" }).Build();
        Assert.Throws<InvalidOperationException>(() => new EventConfiguration(invalid));
    }

    [Fact]
    public void Collection_window_expands_event_bounds_and_filters_received_posts()
    {
        var configuration = new EventConfiguration(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Event:StartsAtUtc"] = "2026-12-15T16:00:00Z",
            ["Event:EndsAtUtc"] = "2026-12-15T20:00:00Z",
            ["Event:CollectionLeadDays"] = "7",
            ["Event:CollectionTrailDays"] = "7"
        }).Build());
        var start = new DateTime(2026, 12, 8, 16, 0, 0, DateTimeKind.Utc);
        var end = new DateTime(2026, 12, 22, 20, 0, 0, DateTimeKind.Utc);
        Assert.Equal(start, configuration.CollectionStartsAtUtc);
        Assert.Equal(end, configuration.CollectionEndsAtUtc);
        Assert.False(configuration.IsCollectionOpen(start.AddTicks(-1)));
        Assert.True(configuration.IsCollectionOpen(start));
        Assert.True(configuration.IsCollectionOpen(end.AddTicks(-1)));
        Assert.False(configuration.IsCollectionOpen(end));

        EventPost Post(DateTime receivedAtUtc) => new()
        {
            Id = Guid.NewGuid(), EventSlug = "event", ExternalId = Guid.NewGuid().ToString(),
            Text = "text", AuthorName = "author", ReceivedAtUtc = receivedAtUtc
        };
        var visible = configuration.FilterPosts(new[]
        {
            Post(start.AddTicks(-1)), Post(start), Post(end.AddTicks(-1)), Post(end)
        }.AsQueryable()).ToList();
        Assert.Equal(2, visible.Count);
    }

    [Fact]
    public void Event_times_without_an_offset_are_interpreted_as_utc()
    {
        var configuration = new EventConfiguration(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Event:StartsAtUtc"] = "2026-12-15T16:00:00" }).Build());

        Assert.Equal(new DateTime(2026, 12, 15, 16, 0, 0, DateTimeKind.Utc), configuration.StartsAtUtc);
    }

    [Theory]
    [InlineData("Event:Theme", "copilot-night")]
    [InlineData("Event:StartsAtUtc", "not-a-date")]
    [InlineData("Event:CollectionLeadDays", "-1")]
    [InlineData("Event:RegistrationUrl", "http://gh.io/event")]
    [InlineData("Event:RegistrationUrl", "/register")]
    public void Unsupported_theme_and_invalid_window_settings_fail_explicitly(string key, string value)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { [key] = value }).Build();
        Assert.Throws<InvalidOperationException>(() => new EventConfiguration(configuration));
    }

    [Fact]
    public void Event_phase_switches_at_start_and_end_boundaries()
    {
        var configuration = new EventConfiguration(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Event:StartsAtUtc"] = "2026-12-15T16:00:00Z",
            ["Event:EndsAtUtc"] = "2026-12-15T20:00:00Z",
            ["Event:RegistrationUrl"] = "https://gh.io/githubcopilotday"
        }).Build());
        var start = new DateTime(2026, 12, 15, 16, 0, 0, DateTimeKind.Utc);
        var end = start.AddHours(4);

        Assert.Equal("https://gh.io/githubcopilotday", configuration.RegistrationUrl);
        Assert.Equal(EventPhase.Upcoming, configuration.Phase(start.AddTicks(-1)));
        Assert.Equal(start, configuration.NextPhaseChangeUtc(start.AddTicks(-1)));
        Assert.Equal(EventPhase.Live, configuration.Phase(start));
        Assert.Equal(end, configuration.NextPhaseChangeUtc(start));
        Assert.Equal(EventPhase.Ended, configuration.Phase(end));
        Assert.Null(configuration.NextPhaseChangeUtc(end));
    }

    [Fact]
    public void X_query_escapes_quoted_event_names_without_adding_operators()
    {
        var configuration = new EventConfiguration(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Event:Name"] = "The \"Community\" Event"
        }).Build());
        Assert.Equal("(#communityevent OR \"The \\\"Community\\\" Event\") -is:retweet -is:reply -is:quote", configuration.XQuery);
    }
}
