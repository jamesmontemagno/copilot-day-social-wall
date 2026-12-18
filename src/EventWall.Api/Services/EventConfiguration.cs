using System.Text.RegularExpressions;
using EventWall.Api.Data;
using EventWall.Api.Models;
using System.Globalization;

namespace EventWall.Api.Services;

public enum EventPhase { Upcoming, Live, Ended }

public sealed class EventConfiguration
{
    public const string DefaultSlug = "communityevent";
    public const string DefaultName = "Community Event";
    public const string DefaultQuestionHashtag = "#communityevent";
    public const string DefaultTheme = "copilotday";
    private static readonly string[] SupportedThemes = ["community", "copilotday"];
    public static EventConfiguration Default { get; } = new(null);

    private readonly Regex _eventTerm;
    public string Slug { get; }
    public string Name { get; }
    public string QuestionHashtag { get; }
    public string Theme { get; }
    public DateTime? StartsAtUtc { get; }
    public DateTime? EndsAtUtc { get; }
    public int CollectionLeadDays { get; }
    public int CollectionTrailDays { get; }
    public string? RegistrationUrl { get; }
    public DateTime? CollectionStartsAtUtc => StartsAtUtc?.AddDays(-CollectionLeadDays);
    public DateTime? CollectionEndsAtUtc => EndsAtUtc?.AddDays(CollectionTrailDays);
    public IReadOnlyList<string> AdditionalHashtags { get; }
    public IReadOnlyList<string> Hashtags => [QuestionHashtag, .. AdditionalHashtags];
    public string Hashtag => QuestionHashtag[1..];
    public string XQuery =>
        $"({string.Join(" OR ", Hashtags)} OR \"{Name.Replace("\\", "\\\\").Replace("\"", "\\\"")}\") -is:retweet -is:reply -is:quote";

    public EventConfiguration(IConfiguration? configuration)
    {
        Slug = EventSeeder.NormalizeSlug(configuration?["Event:Slug"] ?? DefaultSlug);
        Name = (configuration?["Event:Name"] ?? DefaultName).Trim();
        if (Name.Length is 0 or > 160 || Name.Any(char.IsControl))
            throw new InvalidOperationException("Event:Name must be nonempty, at most 160 characters, and contain no control characters.");
        QuestionHashtag = configuration?["Event:QuestionHashtag"] ?? DefaultQuestionHashtag;
        if (!IsValidHashtag(QuestionHashtag))
            throw new InvalidOperationException("Event:QuestionHashtag must be # followed by 1-80 letters, digits, or underscores.");
        AdditionalHashtags = ReadAdditionalHashtags(configuration, QuestionHashtag);
        var theme = configuration?["Event:Theme"] ?? DefaultTheme;
        if (!SupportedThemes.Contains(theme, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Event:Theme must be one of: {string.Join(", ", SupportedThemes)}.");
        Theme = theme.ToLowerInvariant();
        StartsAtUtc = ParseUtc(configuration?["Event:StartsAtUtc"], "Event:StartsAtUtc");
        EndsAtUtc = ParseUtc(configuration?["Event:EndsAtUtc"], "Event:EndsAtUtc");
        if (StartsAtUtc is not null && EndsAtUtc is not null && StartsAtUtc >= EndsAtUtc)
            throw new InvalidOperationException("Event:StartsAtUtc must be earlier than Event:EndsAtUtc.");
        CollectionLeadDays = ReadWindowDays(configuration, "Event:CollectionLeadDays");
        CollectionTrailDays = ReadWindowDays(configuration, "Event:CollectionTrailDays");
        var registrationUrl = configuration?["Event:RegistrationUrl"];
        if (!string.IsNullOrWhiteSpace(registrationUrl))
        {
            if (!Uri.TryCreate(registrationUrl.Trim(), UriKind.Absolute, out var url) ||
                url.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(url.UserInfo))
                throw new InvalidOperationException("Event:RegistrationUrl must be an absolute HTTPS URL.");
            RegistrationUrl = url.AbsoluteUri;
        }

        var namePattern = string.Join(@"\s+", Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Regex.Escape));
        _eventTerm = new Regex(
            $@"(?<![\p{{L}}\p{{M}}\p{{N}}_])(?:{string.Join('|', Hashtags.Select(Regex.Escape))}|{namePattern})(?![\p{{L}}\p{{M}}\p{{N}}_])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled,
            TimeSpan.FromMilliseconds(100));
    }

    public bool Matches(string? text) => !string.IsNullOrWhiteSpace(text) && _eventTerm.IsMatch(text);

    public bool IsCollectionOpen(DateTime utcNow)
    {
        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        return (CollectionStartsAtUtc is null || now >= CollectionStartsAtUtc) &&
            (CollectionEndsAtUtc is null || now < CollectionEndsAtUtc);
    }

    public EventPhase Phase(DateTime utcNow)
    {
        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        if (EndsAtUtc is { } end && now >= end) return EventPhase.Ended;
        if (StartsAtUtc is { } start && now >= start) return EventPhase.Live;
        return EventPhase.Upcoming;
    }

    // The next start or end boundary, so long-open pages can switch their event link on time.
    public DateTime? NextPhaseChangeUtc(DateTime utcNow) => Phase(utcNow) switch
    {
        EventPhase.Upcoming => StartsAtUtc,
        EventPhase.Live => EndsAtUtc,
        _ => null,
    };

    public IQueryable<EventPost> FilterPosts(IQueryable<EventPost> posts)
    {
        if (CollectionStartsAtUtc is { } start)
            posts = posts.Where(post => post.ReceivedAtUtc >= start);
        if (CollectionEndsAtUtc is { } end)
            posts = posts.Where(post => post.ReceivedAtUtc < end);
        return posts;
    }

    private static DateTime? ParseUtc(string? value, string key)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
            throw new InvalidOperationException($"{key} must be a valid ISO 8601 date and time.");
        return parsed.UtcDateTime;
    }

    private static bool IsValidHashtag(string value) =>
        value.Length is >= 2 and <= 81 && value[0] == '#' &&
        value.Skip(1).All(character => char.IsLetterOrDigit(character) || character == '_');

    // Accepts a comma-separated value (Event__AdditionalHashtags) or indexed entries (Event__AdditionalHashtags__0).
    private static string[] ReadAdditionalHashtags(IConfiguration? configuration, string primary)
    {
        const string key = "Event:AdditionalHashtags";
        if (configuration is null) return [];
        var values = (configuration[key] ?? "").Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Concat(configuration.GetSection(key).GetChildren().Select(child => child.Value?.Trim() ?? ""))
            .Where(value => value.Length > 0)
            .ToArray();
        if (values.FirstOrDefault(value => !IsValidHashtag(value)) is { } invalid)
            throw new InvalidOperationException($"{key} entries must be # followed by 1-80 letters, digits, or underscores; '{invalid}' is not.");
        var hashtags = values
            .Where(value => !value.Equals(primary, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (hashtags.Length > 5)
            throw new InvalidOperationException($"{key} accepts at most 5 hashtags.");
        return hashtags;
    }

    private static int ReadWindowDays(IConfiguration? configuration, string key)
    {
        var value = configuration?[key];
        if (value is null) return 7;
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var days) || days is < 0 or > 365)
            throw new InvalidOperationException($"{key} must be a whole number from 0 to 365.");
        return days;
    }
}
