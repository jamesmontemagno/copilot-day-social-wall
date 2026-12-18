using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace EventWall.Api.Services;

public sealed record SubmissionSite(string? CanonicalOrigin);

public sealed record SiteMetadata(
    string Theme,
    string Title,
    string Description,
    string ThemeColor,
    string? IconPath,
    bool NoIndex,
    string? SocialImagePath,
    string? SocialImageAlt);

public static partial class SiteShell
{
    public static SiteMetadata Describe(SiteRole role, EventConfiguration configuration)
    {
        var copilot = configuration.Theme == "copilotday";
        var name = configuration.Name;
        var themeColor = copilot ? "#000000" : role == SiteRole.Submission ? "#0d0628" : "#101116";
        // The question site only ships the Copilot Day brand assets; the React builds ship favicon.svg.
        var icon = copilot ? "copilotday/favicon.svg" : role == SiteRole.Submission ? null : "favicon.svg";
        var socialImage = copilot ? "copilotday/social-card.png" : null;
        var socialAlt = copilot ? "GitHub Copilot Day logo above the Copilot duck on a staircase of green tiles." : null;
        return role switch
        {
            SiteRole.Admin => new(configuration.Theme,
                copilot ? $"Staff console · {name}" : $"{name} | PRIVATE CONTROL ROOM",
                $"Private staff console for {name}.", themeColor, icon, NoIndex: true, null, null),
            SiteRole.Submission => new(configuration.Theme,
                copilot ? $"Ask a question · {name}" : $"{name} Questions",
                "Ask the event team a question. Every question is reviewed before publication.",
                copilot ? "#ffffff" : themeColor, icon, NoIndex: false, socialImage, socialAlt),
            _ => new(configuration.Theme,
                copilot ? $"Live wall · {name}" : $"{name} | COMMUNITY WALL",
                $"Approved questions and moments from {name}.", themeColor, icon, NoIndex: false, socialImage, socialAlt),
        };
    }

    // App Service terminates TLS before Kestrel, so hosted links always use HTTPS.
    public static string Origin(HttpRequest request, bool isDevelopment) =>
        $"{(isDevelopment ? request.Scheme : Uri.UriSchemeHttps)}://{request.Host}{request.PathBase}";

    // Metadata only; requests stay on whichever host served them.
    public static string Origin(HttpRequest request, bool isDevelopment, string? canonicalOrigin) =>
        canonicalOrigin ?? Origin(request, isDevelopment);

    public static string Render(string template, SiteMetadata metadata, string origin)
    {
        var html = HtmlTag().Replace(template, $"<html data-event-theme=\"{Encode(metadata.Theme)}\"", 1);
        html = TitleTag().Replace(html, $"<title>{Encode(metadata.Title)}</title>", 1);
        html = DescriptionTag().Replace(html, Meta("name", "description", metadata.Description), 1);
        html = ThemeColorTag().Replace(html, Meta("name", "theme-color", metadata.ThemeColor), 1);
        var close = html.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
        return close < 0 ? html : html.Insert(close, HeadTags(metadata, origin));
    }

    // assetPath maps a web-root path to its served URL path, such as a fingerprinted Blazor asset.
    public static string HeadTags(SiteMetadata metadata, string origin, Func<string, string>? assetPath = null)
    {
        string Url(string path) => $"{origin}/{(assetPath is null ? path : assetPath(path))}";
        var head = new StringBuilder();
        if (metadata.IconPath is { } icon)
        {
            head.Append($"<link rel=\"icon\" type=\"image/svg+xml\" href=\"{Encode(Url(icon))}\">");
        }
        if (metadata.NoIndex)
        {
            return head.Append(Meta("name", "robots", "noindex, nofollow")).ToString();
        }
        head.Append(Meta("property", "og:type", "website"))
            .Append($"<link rel=\"canonical\" href=\"{Encode(origin + "/")}\">")
            .Append(Meta("property", "og:title", metadata.Title))
            .Append(Meta("property", "og:description", metadata.Description))
            .Append(Meta("property", "og:url", origin + "/"));
        if (metadata.SocialImagePath is { } image)
        {
            head.Append(Meta("property", "og:image", Url(image)))
                .Append(Meta("property", "og:image:width", "1200"))
                .Append(Meta("property", "og:image:height", "630"))
                .Append(Meta("property", "og:image:alt", metadata.SocialImageAlt ?? metadata.Title))
                .Append(Meta("name", "twitter:card", "summary_large_image"));
        }
        else
        {
            head.Append(Meta("name", "twitter:card", "summary"));
        }
        return head.ToString();
    }

    private static string Meta(string kind, string name, string content) =>
        $"<meta {kind}=\"{Encode(name)}\" content=\"{Encode(content)}\">";

    private static string Encode(string value) => WebUtility.HtmlEncode(value);

    [GeneratedRegex(@"<html\b", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlTag();

    [GeneratedRegex(@"<title>.*?</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex TitleTag();

    [GeneratedRegex(@"<meta\s+name=""description""[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex DescriptionTag();

    [GeneratedRegex(@"<meta\s+name=""theme-color""[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex ThemeColorTag();
}

public sealed class SiteShellRenderer(string webRoot, SiteMetadata metadata, bool isDevelopment)
{
    private readonly Lock gate = new();
    private string? template;
    private DateTime templateWrittenAtUtc;

    public async Task WriteAsync(HttpContext context)
    {
        var template = ReadTemplate();
        if (template is null)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
        var html = SiteShell.Render(template, metadata, SiteShell.Origin(context.Request, isDevelopment));
        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.Headers.CacheControl = "no-cache";
        await context.Response.WriteAsync(html, context.RequestAborted);
    }

    private string? ReadTemplate()
    {
        var path = Path.Combine(webRoot, "index.html");
        if (!File.Exists(path)) return null;
        var writtenAtUtc = File.GetLastWriteTimeUtc(path);
        lock (gate)
        {
            if (template is null || writtenAtUtc != templateWrittenAtUtc)
            {
                template = File.ReadAllText(path);
                templateWrittenAtUtc = writtenAtUtc;
            }
            return template;
        }
    }
}
