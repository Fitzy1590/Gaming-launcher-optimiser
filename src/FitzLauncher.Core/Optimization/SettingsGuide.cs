using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using FitzLauncher.Core.Models;
using FitzLauncher.Core.Storage;

namespace FitzLauncher.Core.Optimization;

public sealed record GuideSetting(string Setting, string Baseline, string Optimized);

/// <summary>A SaveMyFrames guide as last read. An empty list means the site has no readable guide for the game.</summary>
public sealed record GuideCopy(DateTimeOffset FetchedAt, string Url, List<GuideSetting> Settings);

/// <summary>
/// Reads the settings table on a savemyframes.com guide page. The site has no API; its robots.txt allows
/// automated reading (checked 31 Dec 2026). One page per game, cached for a week on this PC only.
/// </summary>
public static partial class SettingsGuide
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);
    private const int MaxPageChars = 1_000_000;

    [GeneratedRegex(@"<table[^>]*>\s*<thead>\s*<tr>\s*<th[^>]*>\s*Setting\s*</th>\s*<th[^>]*>\s*Baseline\s*</th>\s*<th[^>]*>\s*Optimized\s*</th>\s*</tr>\s*</thead>(.*?)</table>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Table();

    [GeneratedRegex(@"<tr[^>]*>\s*<td[^>]*>([^<]{1,80})</td>\s*<td[^>]*>([^<]{1,40})</td>\s*<td[^>]*>([^<]{1,40})</td>\s*</tr>", RegexOptions.IgnoreCase)]
    private static partial Regex Row();

    public static string Slug(string gameName, string exeName)
    {
        // Store names often carry edition suffixes, so the known games are matched by exe.
        if (exeName.Equals("Cyberpunk2077.exe", StringComparison.OrdinalIgnoreCase)) return "cyberpunk-2077";
        if (exeName.Equals("RDR2.exe", StringComparison.OrdinalIgnoreCase)) return "red-dead-redemption-2";
        if (exeName.Equals("witcher3.exe", StringComparison.OrdinalIgnoreCase)) return "the-witcher-3-wild-hunt";

        var slug = new StringBuilder();
        foreach (var c in gameName.Normalize(NormalizationForm.FormD))
        {
            if (char.IsAsciiLetterOrDigit(c)) slug.Append(char.ToLowerInvariant(c));
            else if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark || c is '\'' or '’' or '®' or '™') continue;
            else if (slug.Length > 0 && slug[^1] != '-') slug.Append('-');
        }
        return slug.ToString().TrimEnd('-');
    }

    public static string Url(string slug) => "https://savemyframes.com/guides/" + slug;

    /// <summary>Empty when the page layout is not the one expected, so nothing is ever guessed.</summary>
    public static List<GuideSetting> Parse(string html)
    {
        var table = Table().Match(html);
        if (!table.Success) return [];
        return Row().Matches(table.Groups[1].Value)
            .Select(m => new GuideSetting(Text(m.Groups[1]), Text(m.Groups[2]), Text(m.Groups[3])))
            .ToList();

        static string Text(Group g) => WebUtility.HtmlDecode(g.Value).Trim();
    }

    public static GuideCopy? Cached(string cacheDir, string slug) =>
        slug.Length == 0 ? null : Json.Load<GuideCopy>(Path.Combine(cacheDir, slug + ".json"));

    /// <summary>Fetches the page when the copy on disk is missing or old. Returns true when a new copy was saved.</summary>
    public static async Task<bool> RefreshAsync(HttpClient http, string cacheDir, string slug, CancellationToken ct = default)
    {
        if (slug.Length == 0 || Cached(cacheDir, slug) is { } old && DateTimeOffset.Now - old.FetchedAt < MaxAge) return false;
        using var response = await http.GetAsync(Url(slug), ct);
        if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.NotFound) return false;
        var html = response.IsSuccessStatusCode ? await response.Content.ReadAsStringAsync(ct) : "";
        if (html.Length > MaxPageChars) return false;
        Directory.CreateDirectory(cacheDir);
        Json.Save(Path.Combine(cacheDir, slug + ".json"), new GuideCopy(DateTimeOffset.Now, Url(slug), Parse(html)));
        return true;
    }

    /// <summary>One manual suggestion listing only the settings the guide changes; recommended only when FPS or lows are short.</summary>
    public static Tweak? Suggestion(GuideCopy? guide, bool belowTarget)
    {
        var changes = guide?.Settings.Where(s => !s.Baseline.Equals(s.Optimized, StringComparison.OrdinalIgnoreCase)).ToList();
        if (changes is not { Count: > 0 }) return null;
        var steps = string.Join("; ", changes.Select(s => s.Baseline == "—" ? $"{s.Setting}: {s.Optimized}" : $"{s.Setting}: {s.Baseline} to {s.Optimized}"));
        return new Tweak
        {
            Id = "guide-settings",
            Title = "SaveMyFrames suggested settings",
            Description = $"Community settings for this game, read from SaveMyFrames on {guide!.FetchedAt.ToLocalTime():d MMM yyyy}. They were not tested on your PC, and some may not suit your graphics card. "
                          + (belowTarget ? "Your last session was short of the target, so change these a few at a time and play again." : "Only use them if your FPS or 1% lows fall short."),
            Category = TweakCategory.Graphics,
            VisualImpact = VisualImpact.Medium,
            Risk = TweakRisk.Safe,
            ExpectedGain = "Higher FPS for some loss of detail",
            Recommended = belowTarget,
            Actions = [new ManualStepAction { Instructions = $"In the game's settings menu: {steps}. Source: {guide.Url}" }],
        };
    }
}
