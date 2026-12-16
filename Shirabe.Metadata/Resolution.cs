using System.Text.Json.Nodes;

namespace Shirabe.Metadata;

/// <summary>What a song shows about itself, taken from documents. A null member means "no document says": the tags fill it.</summary>
/// <param name="CoverSha256">The lowercase hex hash the cover link promises, when it has a well-formed one.</param>
/// <param name="AlbumArtist">The <c>album-artist</c> credits, else the main artists; featured artists are left out.</param>
/// <param name="Year">The year of the date of the release that names <paramref name="Album"/>.</param>
/// <param name="Disc">The disc number on that release.</param>
/// <param name="Track">The track number on that release.</param>
public sealed record Resolved(
    string? Title, string? Artist, string? Album, string? CoverUrl, string? LinkUrl, string? LinkLabel, string? CoverSha256 = null,
    string? AlbumArtist = null, int? Year = null, int? Disc = null, int? Track = null)
{
    // Lists compare by reference, so two results with the same names are not Equal; compare the lists themselves.

    /// <summary>The credits <see cref="Artist"/> joins: main and featured artists in the order written.</summary>
    public IReadOnlyList<CreditedArtist> Artists { get; init; } = [];

    /// <summary>The credits <see cref="AlbumArtist"/> joins.</summary>
    public IReadOnlyList<CreditedArtist> AlbumArtists { get; init; } = [];

    /// <summary>The <c>https</c> video links, in the order written: a player takes the first one it can play.</summary>
    public IReadOnlyList<VideoLink> Videos { get; init; } = [];
}

/// <summary>One video of a recording (section 7).</summary>
/// <param name="Sha256">The lowercase hex hash the link promises, when it has a well-formed one.</param>
/// <param name="Mime">The expected media type, when the link names one.</param>
public sealed record VideoLink(string Url, string Label, string? Sha256 = null, string? Mime = null);

/// <summary>One artist of a credit list.</summary>
/// <param name="Role">The role of the credit (section 6): <c>artist</c>, <c>featured</c>, <c>album-artist</c>...</param>
public sealed record CreditedArtist(string Name, string Role);

/// <summary>Finds a field's value among several documents (standard, section 10.3).</summary>
public static class Resolution
{
    /// <param name="inOrder">Documents, most preferred first.</param>
    public static Resolved Resolve(IEnumerable<MetadataDocument> inOrder)
    {
        var documents = inOrder.ToList();

        var title = documents.Select(d => Text(Field(d, "title"))).FirstOrDefault(t => t is not null);

        // A list comes whole from the first document that has one, never mixed from several.
        var credits = Items(documents, "credits");
        var artists = WithRoles(credits, "artist", "featured");
        var albumArtists = WithRoles(credits, "album-artist");
        if (albumArtists.Length == 0) albumArtists = WithRoles(credits, "artist");
        var release = Items(documents, "releases").FirstOrDefault(r => Text(r["title"]) is not null);
        var cover = Items(documents, "artwork").Where(a => Text(a["role"]) == "front" && Https(Text(a["url"])) is not null).FirstOrDefault();
        var link = Items(documents, "links").Select(l => (Url: Https(Text(l["url"])), Label: Text(l["label"]))).FirstOrDefault(l => l.Url is not null && l.Label is not null);

        // ToArray for the same reason as in WithRoles.
        var videos = Items(documents, "video")
            .Where(v => Https(Text(v["url"])) is not null && Text(v["label"]) is not null)
            .Select(v => new VideoLink(Text(v["url"])!, Text(v["label"])!, Sha256(v["sha256"]), Text(v["mime"])))
            .ToArray();

        return new Resolved(title, Join(artists), Text(release?["title"]), Text(cover?["url"]), link.Url, link.Label, Sha256(cover?["sha256"]),
            Join(albumArtists), YearOf(Text(release?["date"])), Number(release?["disc"]), Number(release?["track"]))
        {
            Artists = artists,
            AlbumArtists = albumArtists,
            Videos = videos,
        };
    }

    private static string? Sha256(JsonNode? node) =>
        Text(node) is { Length: 64 } sha && sha.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f')) ? sha : null;

    // ToArray: an empty result is the shared empty array, so results that say nothing stay Equal.
    private static CreditedArtist[] WithRoles(List<JsonObject> credits, params string[] roles) =>
        credits.Where(c => roles.Contains(Text(c["role"])) && Text(c["artist"]?["name"]) is not null)
            .Select(c => new CreditedArtist(Text(c["artist"]!["name"])!, Text(c["role"])!))
            .ToArray();

    private static int? YearOf(string? date) => FieldDefinition.IsValidDate(date) ? int.Parse(date.AsSpan(0, 4)) : null;

    private static int? Number(JsonNode? node) =>
        node is JsonValue v && v.TryGetValue<int>(out var number) && number >= 1 ? number : null;

    /// <summary>Names as one line, in the order given: "A", "A &amp; B", "A, B &amp; C". Null when there are none.</summary>
    public static string? Join(IReadOnlyList<CreditedArtist> artists) => artists.Count switch
    {
        0 => null,
        1 => artists[0].Name,
        _ => $"{string.Join(", ", artists.Take(artists.Count - 1).Select(a => a.Name))} & {artists[^1].Name}",
    };

    private static JsonNode? Field(MetadataDocument document, string name) =>
        document.Root["fields"] is JsonObject fields ? fields[name] : null;

    private static List<JsonObject> Items(List<MetadataDocument> documents, string name) =>
        documents.Select(d => Field(d, name) as JsonArray).FirstOrDefault(a => a is { Count: > 0 })?.OfType<JsonObject>().ToList() ?? [];

    private static string? Text(JsonNode? node) =>
        node is JsonValue v && v.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text : null;

    // Only https is ever shown or fetched (section 7.2); a stored document that is valid already has it, this is the second lock.
    private static string? Https(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? url : null;
}
