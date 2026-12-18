using System.Text.Json;
using EventWall.Api.Models;

namespace EventWall.Api.Services;

public static class PostMedia
{
    public static IReadOnlyList<PostImage> BlueskyRecordImages(JsonElement record, string did)
    {
        if (!record.TryGetProperty("embed", out var embed) || embed.ValueKind != JsonValueKind.Object) return [];
        if (embed.TryGetProperty("media", out var media) && media.ValueKind == JsonValueKind.Object) embed = media;
        if (BlueskyRecordVideo(embed, did) is { } video) return [video];
        if (!embed.TryGetProperty("images", out var images) || images.ValueKind != JsonValueKind.Array) return [];

        var result = new List<PostImage>();
        foreach (var image in images.EnumerateArray().Take(4))
        {
            if (image.ValueKind != JsonValueKind.Object ||
                !image.TryGetProperty("image", out var blob) ||
                blob.ValueKind != JsonValueKind.Object ||
                !blob.TryGetProperty("ref", out var reference) ||
                reference.ValueKind != JsonValueKind.Object ||
                !reference.TryGetProperty("$link", out var cidValue) ||
                cidValue.ValueKind != JsonValueKind.String ||
                !blob.TryGetProperty("mimeType", out var mimeTypeValue) ||
                mimeTypeValue.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            var extension = mimeTypeValue.GetString() switch
            {
                "image/jpeg" => "jpeg",
                "image/png" => "png",
                "image/webp" => "webp",
                _ => null
            };
            if (extension is null) continue;

            var cid = cidValue.GetString();
            if (string.IsNullOrWhiteSpace(cid)) continue;
            var url = $"https://cdn.bsky.app/img/feed_fullsize/plain/{Uri.EscapeDataString(did)}/{Uri.EscapeDataString(cid)}@{extension}";
            var alt = image.TryGetProperty("alt", out var altValue) && altValue.ValueKind == JsonValueKind.String
                ? altValue.GetString()
                : null;
            result.Add(new PostImage(url, alt));
        }

        return result;
    }

    public static IReadOnlyList<PostImage> BlueskyImages(JsonElement post)
    {
        if (!post.TryGetProperty("embed", out var embed)) return [];
        if (embed.TryGetProperty("media", out var media)) embed = media;
        if (ReadString(embed, "playlist") is { } playlist && ReadString(embed, "thumbnail") is { } thumbnail)
            return [new PostImage(thumbnail, ReadString(embed, "alt"), playlist, PostImage.Hls)];
        if (!embed.TryGetProperty("images", out var images) || images.ValueKind != JsonValueKind.Array) return [];
        return images.EnumerateArray()
            .Where(image => image.TryGetProperty("fullsize", out var url) && url.ValueKind == JsonValueKind.String)
            .Select(image => new PostImage(image.GetProperty("fullsize").GetString()!,
                image.TryGetProperty("alt", out var alt) && alt.ValueKind == JsonValueKind.String ? alt.GetString() : null))
            .Take(4).ToList();
    }

    public static IReadOnlyList<PostImage> XImages(JsonElement post, JsonElement root)
    {
        if (!post.TryGetProperty("attachments", out var attachments) ||
            !attachments.TryGetProperty("media_keys", out var keys) ||
            !root.TryGetProperty("includes", out var includes) ||
            !includes.TryGetProperty("media", out var media) ||
            keys.ValueKind != JsonValueKind.Array || media.ValueKind != JsonValueKind.Array) return [];
        var attached = keys.EnumerateArray().Where(key => key.ValueKind == JsonValueKind.String)
            .Select(key => key.GetString()).ToHashSet();
        var result = new List<PostImage>();
        foreach (var item in media.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || !attached.Contains(ReadString(item, "media_key"))) continue;
            var alt = ReadString(item, "alt_text");
            switch (ReadString(item, "type"))
            {
                case "photo" when ReadString(item, "url") is { } url:
                    result.Add(new PostImage(url, alt));
                    break;
                case "video" or "animated_gif" when ReadString(item, "preview_image_url") is { } poster &&
                    XVideoVariant(item) is { } video:
                    result.Add(new PostImage(poster, alt, video, PostImage.Mp4));
                    break;
            }
            if (result.Count == 4) break;
        }
        return result;
    }

    // Venue networks drive many walls at once, so prefer the best MP4 at or below roughly 720p bitrates.
    private const long MaxXVideoBitRate = 2_200_000;

    private static string? XVideoVariant(JsonElement media)
    {
        if (!media.TryGetProperty("variants", out var variants) || variants.ValueKind != JsonValueKind.Array) return null;
        var mp4 = variants.EnumerateArray()
            .Where(variant => variant.ValueKind == JsonValueKind.Object &&
                ReadString(variant, "content_type") == "video/mp4" && ReadString(variant, "url") is not null)
            .Select(variant => (
                Url: ReadString(variant, "url")!,
                BitRate: variant.TryGetProperty("bit_rate", out var rate) && rate.TryGetInt64(out var value) ? value : 0))
            .ToList();
        if (mp4.Count == 0) return null;
        var withinCap = mp4.Where(variant => variant.BitRate <= MaxXVideoBitRate).ToList();
        return withinCap.Count > 0
            ? withinCap.MaxBy(variant => variant.BitRate).Url
            : mp4.MinBy(variant => variant.BitRate).Url;
    }

    private static PostImage? BlueskyRecordVideo(JsonElement embed, string did)
    {
        if (!embed.TryGetProperty("video", out var blob) || blob.ValueKind != JsonValueKind.Object ||
            !blob.TryGetProperty("ref", out var reference) || reference.ValueKind != JsonValueKind.Object ||
            ReadString(reference, "$link") is not { } cid || string.IsNullOrWhiteSpace(cid))
        {
            return null;
        }

        var root = $"https://video.bsky.app/watch/{Uri.EscapeDataString(did)}/{Uri.EscapeDataString(cid)}";
        return new PostImage($"{root}/thumbnail.jpg", ReadString(embed, "alt"), $"{root}/playlist.m3u8", PostImage.Hls);
    }

    private static string? ReadString(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
