using System.Xml.Linq;
using Sitemapper.Core.Crawler;

namespace Sitemapper.Core.Sitemap;

/// <summary>
/// Generates W3C-standard sitemap.xml from crawl results.
/// </summary>
public class SitemapGenerator
{
    private static readonly XNamespace SitemapNs = "http://www.sitemaps.org/schemas/sitemap/0.9";

    /// <summary>
    /// Generates sitemap XML from crawl results.
    /// </summary>
    public string Generate(IEnumerable<CrawlResult> results, string baseUrl)
    {
        var doc = new XDocument(
            new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(SitemapNs + "urlset",
                new XAttribute("xmlns", SitemapNs.NamespaceName),
                results
                    .Where(r => r.IsSuccess && !r.IsSitemapExcluded)
                    .Select(r => new XElement(SitemapNs + "url",
                        new XElement(SitemapNs + "loc", r.Url),
                        new XElement(SitemapNs + "lastmod", r.CrawlTime.ToString("yyyy-MM-dd")),
                        new XElement(SitemapNs + "changefreq", GetChangeFreq(r.Depth)),
                        new XElement(SitemapNs + "priority", GetPriority(r.Depth))
                    ))
            )
        );

        return doc.ToStringWithDeclaration();
    }

    /// <summary>
    /// Writes sitemap to file.
    /// </summary>
    public async Task WriteToFileAsync(IEnumerable<CrawlResult> results, string baseUrl, string outputPath)
    {
        var xml = Generate(results, baseUrl);
        await File.WriteAllTextAsync(outputPath, xml);
    }

    private static string GetChangeFreq(int depth)
    {
        return depth switch
        {
            0 => "daily",
            1 => "weekly",
            _ => "monthly"
        };
    }

    private static string GetPriority(int depth)
    {
        // Priority decreases with depth: 1.0, 0.8, 0.6, 0.4, etc.
        var priority = Math.Max(0.1, 1.0 - (depth * 0.2));
        return priority.ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
    }
}

internal static class XDocumentExtensions
{
    public static string ToStringWithDeclaration(this XDocument doc)
    {
        return doc.Declaration?.ToString() + Environment.NewLine + doc.ToString();
    }
}
