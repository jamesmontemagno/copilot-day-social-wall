using System.Text.Json;
using EventWall.Api.Data;
using EventWall.Api.Models;
using EventWall.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace EventWall.Api.Tests;

public sealed class PostMediaTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Reads_bluesky_photos_in_direct_and_quote_media_embeds(bool quote)
    {
        var images = """{"images":[{"fullsize":"https://cdn.bsky.app/photo.jpg","alt":"A stage"}]}""";
        using var document = JsonDocument.Parse(quote ? "{\"embed\":{\"media\":" + images + "}}" : "{\"embed\":" + images + "}");
        var photo = Assert.Single(PostMedia.BlueskyImages(document.RootElement));
        Assert.Equal("https://cdn.bsky.app/photo.jpg", photo.Url);
        Assert.Equal("A stage", photo.Alt);
    }

    [Fact]
    public void Reads_bluesky_record_blob_photos_as_safe_cdn_urls()
    {
        using var document = JsonDocument.Parse("""
            {"embed":{"$type":"app.bsky.embed.images","images":[
              {"alt":"A stage","image":{"$type":"blob","ref":{"$link":"bafk-image"},"mimeType":"image/jpeg","size":1000}}]}}
            """);

        var photo = Assert.Single(PostMedia.BlueskyRecordImages(document.RootElement, "did:plc:viewer"));

        Assert.Equal(
            "https://cdn.bsky.app/img/feed_fullsize/plain/did%3Aplc%3Aviewer/bafk-image@jpeg",
            photo.Url);
        Assert.Equal("A stage", photo.Alt);
    }

    [Fact]
    public void X_includes_only_attached_photos_and_capped_mp4_video_variants()
    {
        using var document = JsonDocument.Parse("""
            {"data":[{"attachments":{"media_keys":["one","two","gif","hls"]}}],"includes":{"media":[
              {"media_key":"one","type":"photo","url":"https://pbs.twimg.com/media/photo.jpg","alt_text":"A room"},
              {"media_key":"two","type":"video","preview_image_url":"https://pbs.twimg.com/video.jpg","alt_text":"Teaser","variants":[
                {"content_type":"application/x-mpegURL","url":"https://video.twimg.com/pl.m3u8"},
                {"bit_rate":256000,"content_type":"video/mp4","url":"https://video.twimg.com/low.mp4"},
                {"bit_rate":2176000,"content_type":"video/mp4","url":"https://video.twimg.com/720.mp4"},
                {"bit_rate":10368000,"content_type":"video/mp4","url":"https://video.twimg.com/1080.mp4"}]},
              {"media_key":"gif","type":"animated_gif","preview_image_url":"https://pbs.twimg.com/gif.jpg","variants":[
                {"bit_rate":0,"content_type":"video/mp4","url":"https://video.twimg.com/gif.mp4"}]},
              {"media_key":"hls","type":"video","preview_image_url":"https://pbs.twimg.com/hls.jpg","variants":[
                {"content_type":"application/x-mpegURL","url":"https://video.twimg.com/only.m3u8"}]},
              {"media_key":"unrelated","type":"photo","url":"https://pbs.twimg.com/media/other.jpg"}]}}
            """);
        var media = PostMedia.XImages(document.RootElement.GetProperty("data")[0], document.RootElement);
        Assert.Equal(
            [
                new PostImage("https://pbs.twimg.com/media/photo.jpg", "A room"),
                new PostImage("https://pbs.twimg.com/video.jpg", "Teaser", "https://video.twimg.com/720.mp4", PostImage.Mp4),
                new PostImage("https://pbs.twimg.com/gif.jpg", null, "https://video.twimg.com/gif.mp4", PostImage.Mp4)
            ],
            media);
    }

    [Fact]
    public void X_uses_the_smallest_mp4_when_every_variant_exceeds_the_bitrate_cap()
    {
        using var document = JsonDocument.Parse("""
            {"data":[{"attachments":{"media_keys":["v"]}}],"includes":{"media":[
              {"media_key":"v","type":"video","preview_image_url":"https://pbs.twimg.com/v.jpg","variants":[
                {"bit_rate":10368000,"content_type":"video/mp4","url":"https://video.twimg.com/1080.mp4"},
                {"bit_rate":5000000,"content_type":"video/mp4","url":"https://video.twimg.com/mid.mp4"}]}]}}
            """);
        var video = Assert.Single(PostMedia.XImages(document.RootElement.GetProperty("data")[0], document.RootElement));
        Assert.Equal("https://video.twimg.com/mid.mp4", video.VideoUrl);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Reads_bluesky_record_videos_as_hls_playlists_with_thumbnails(bool quote)
    {
        var video = """{"$type":"app.bsky.embed.video","alt":"Demo","video":{"$type":"blob","ref":{"$link":"bafk-video"},"mimeType":"video/mp4","size":1000}}""";
        using var document = JsonDocument.Parse(quote ? "{\"embed\":{\"media\":" + video + "}}" : "{\"embed\":" + video + "}");

        var item = Assert.Single(PostMedia.BlueskyRecordImages(document.RootElement, "did:plc:viewer"));

        Assert.Equal("https://video.bsky.app/watch/did%3Aplc%3Aviewer/bafk-video/thumbnail.jpg", item.Url);
        Assert.Equal("https://video.bsky.app/watch/did%3Aplc%3Aviewer/bafk-video/playlist.m3u8", item.VideoUrl);
        Assert.Equal(PostImage.Hls, item.VideoKind);
        Assert.Equal("Demo", item.Alt);
    }

    [Fact]
    public void Reads_bluesky_hydrated_video_views()
    {
        using var document = JsonDocument.Parse("""
            {"embed":{"$type":"app.bsky.embed.video#view","playlist":"https://video.bsky.app/watch/d/c/playlist.m3u8","thumbnail":"https://video.bsky.app/watch/d/c/thumbnail.jpg","alt":"Clip"}}
            """);
        Assert.Equal(new PostImage("https://video.bsky.app/watch/d/c/thumbnail.jpg", "Clip", "https://video.bsky.app/watch/d/c/playlist.m3u8", PostImage.Hls),
            Assert.Single(PostMedia.BlueskyImages(document.RootElement)));
    }

    [Fact]
    public void Reads_mastodon_video_and_gifv_attachments_with_previews()
    {
        using var document = JsonDocument.Parse("""
            {"media_attachments":[
              {"type":"image","url":"https://files.example/p.png","description":"Photo"},
              {"type":"video","url":"https://files.example/v.mp4","preview_url":"https://files.example/v.png","description":"Talk"},
              {"type":"gifv","url":"https://files.example/g.mp4","preview_url":"https://files.example/g.png"},
              {"type":"video","url":"https://files.example/no-preview.mp4"},
              {"type":"audio","url":"https://files.example/a.mp3","preview_url":"https://files.example/a.png"}]}
            """);
        Assert.Equal(
            [
                new PostImage("https://files.example/p.png", "Photo"),
                new PostImage("https://files.example/v.png", "Talk", "https://files.example/v.mp4", PostImage.Mp4),
                new PostImage("https://files.example/g.png", null, "https://files.example/g.mp4", PostImage.Mp4)
            ],
            MastodonStatus.Images(document.RootElement));
    }

    [Fact]
    public void Photo_only_media_json_keeps_its_original_shape()
    {
        Assert.Equal("""[{"Url":"https://cdn.bsky.app/a.jpg","Alt":"A"}]""",
            JsonSerializer.Serialize(new[] { new PostImage("https://cdn.bsky.app/a.jpg", "A") }));
    }

    [Fact]
    public async Task Keeps_only_videos_with_safe_posters_and_streams_and_requires_review_when_video_changes()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var factory = new DatabaseFactory(connection);
        await using (var database = factory.CreateDbContext())
        {
            await database.Database.EnsureCreatedAsync();
            await EventSeeder.SeedAsync(database, new ConfigurationBuilder().Build());
        }
        var ingestor = new EventPostIngestor(factory);
        await ingestor.IngestAsync(PostSource.X, "tweet", "Watch the new launch teaser #communityevent", "Viewer", "id", null, null, default, images:
        [
            new("https://pbs.twimg.com/ok.jpg", "Safe", "https://video.twimg.com/ok.mp4", PostImage.Mp4),
            new("https://pbs.twimg.com/bad-host.jpg", "Unsafe stream", "https://evil.example/v.mp4", PostImage.Mp4),
            new("https://pbs.twimg.com/hls.jpg", "X never sends HLS here", "https://video.twimg.com/v.m3u8", PostImage.Hls),
            new("https://evil.example/poster.jpg", "Unsafe poster", "https://video.twimg.com/other.mp4", PostImage.Mp4),
            new("https://pbs.twimg.com/kind.jpg", "Unknown kind", "https://video.twimg.com/k.mp4", "webm")
        ]);
        await using (var database = factory.CreateDbContext())
        {
            var post = await database.Posts.SingleAsync();
            Assert.Equal(new PostImage("https://pbs.twimg.com/ok.jpg", "Safe", "https://video.twimg.com/ok.mp4", PostImage.Mp4), Assert.Single(post.Images));
            Assert.Equal("https://video.twimg.com/ok.mp4", Assert.Single(PublicPostDto.From(post).Images!).VideoUrl);
            post.Status = PostStatus.Live;
            post.PublishedRevision = 1;
            (await database.Events.SingleAsync()).Revision = 1;
            await database.SaveChangesAsync();
        }

        await ingestor.IngestAsync(PostSource.X, "tweet", "Watch the new launch teaser #communityevent", "Viewer", "id", null, null, default, images:
            [new("https://pbs.twimg.com/ok.jpg", "Safe", "https://video.twimg.com/replaced.mp4", PostImage.Mp4)]);

        await using var verify = factory.CreateDbContext();
        Assert.Equal(PostStatus.Pending, (await verify.Posts.SingleAsync()).Status);
    }

    [Fact]
    public async Task Persists_four_safe_photos_with_bounded_alt_text_and_requires_review_for_image_changes()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var factory = new DatabaseFactory(connection);
        await using (var database = factory.CreateDbContext())
        {
            await database.Database.EnsureCreatedAsync();
            await EventSeeder.SeedAsync(database, new ConfigurationBuilder().Build());
        }
        var ingestor = new EventPostIngestor(factory);
        var photos = new List<PostImage>
        {
            new("http://cdn.bsky.app/insecure.jpg", "Unsafe"),
            new("https://untrusted.example/tracker.jpg", "Unsafe"),
            new("https://cdn.bsky.app/one.jpg", new string('a', 1500)),
            new("https://cdn.bsky.app/one.jpg", "Duplicate")
        };
        photos.AddRange(Enumerable.Range(2, 6).Select(number => new PostImage($"https://cdn.bsky.app/{number}.jpg", "Photo")));
        await ingestor.IngestAsync(PostSource.Bluesky, "message", "A useful question #communityevent", "Viewer", "id", null, null, default, images: photos);
        await using (var database = factory.CreateDbContext())
        {
            var post = await database.Posts.SingleAsync();
            Assert.Equal(4, post.Images.Count);
            Assert.Equal(1000, post.Images[0].Alt!.Length);
            Assert.All(post.Images, image => Assert.StartsWith("https://cdn.bsky.app/", image.Url));
            Assert.Equal(4, PublicPostDto.From(post).Images!.Count);
            Assert.Equal(4, StaffPostDto.From(post).Images.Count);
            post.Status = PostStatus.Live;
            post.PublishedRevision = 1;
            (await database.Events.SingleAsync()).Revision = 1;
            await database.SaveChangesAsync();
        }
        await ingestor.IngestAsync(PostSource.Bluesky, "message", "A useful question #communityevent", "Viewer", "id", null, null, default,
            images: [new("https://cdn.bsky.app/changed.jpg", "Changed")]);
        await using var verify = factory.CreateDbContext();
        var updated = await verify.Posts.SingleAsync();
        Assert.Equal(PostStatus.Pending, updated.Status);
        Assert.Null(updated.PublishedRevision);
        Assert.Equal(1, updated.Version);
        Assert.Equal(2, (await verify.Events.SingleAsync()).Revision);
        Assert.Equal("Changed", Assert.Single(updated.Images).Alt);
        Assert.Single(await verify.ModerationActions.ToListAsync());
    }

    private sealed class DatabaseFactory(SqliteConnection connection) : IDbContextFactory<EventWallDbContext>
    {
        public EventWallDbContext CreateDbContext() =>
            new(new DbContextOptionsBuilder<EventWallDbContext>().UseSqlite(connection).Options);
    }
}
