using System.Text;
using Sitemapper.Core.Crawler;

namespace Sitemapper.Core.Reporting;

/// <summary>
/// Generates summary reports for crawl results.
/// </summary>
public class SummaryReport
{
    /// <summary>
    /// Generates a human-readable summary table.
    /// </summary>
    public string GenerateTable(CrawlSummary summary)
    {
        var sb = new StringBuilder();

        sb.AppendLine("╔══════════════════════════════════════════════╗");
        sb.AppendLine("║           Sitemapper Crawl Summary          ║");
        sb.AppendLine("╠══════════════════════════════════════════════╣");
        sb.AppendLine($"║  Start URL:   {PadRight(summary.StartUrl, 33)} ║");
        sb.AppendLine($"║  Crawled at:  {PadRight(summary.CrawledAt.ToString("yyyy-MM-dd HH:mm:ss UTC"), 33)} ║");
        var timeStr = summary.TimeTaken.TotalSeconds.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + "s";
        sb.AppendLine($"║  Time taken:  {PadRight(timeStr, 33)} ║");
        sb.AppendLine("╠══════════════════════════════════════════════╣");
        sb.AppendLine($"║  Total URLs:  {PadRight(summary.TotalUrls.ToString("N0"), 33)} ║");
        sb.AppendLine($"║  Success:     {PadRight(summary.SuccessCount.ToString("N0"), 33)} ║");
        sb.AppendLine($"║  Redirects:   {PadRight(summary.RedirectCount.ToString("N0"), 33)} ║");
        sb.AppendLine($"║  Broken:      {PadRight(summary.BrokenCount.ToString("N0"), 33)} ║");
        sb.AppendLine($"║  Errors:      {PadRight(summary.ErrorCount.ToString("N0"), 33)} ║");
        sb.AppendLine($"║  Broken %:    {PadRight(summary.BrokenPercent.ToString("F2") + "%", 33)} ║");
        sb.AppendLine("╠══════════════════════════════════════════════╣");
        sb.AppendLine($"║  Max depth:   {PadRight(summary.MaxDepth.ToString(), 33)} ║");
        sb.AppendLine($"║  Concurrency: {PadRight(summary.Concurrency.ToString(), 33)} ║");
        sb.AppendLine("╚══════════════════════════════════════════════╝");

        if (summary.BrokenByStatus.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Broken Links by Status:");
            sb.AppendLine(new string('-', 50));
            foreach (var kvp in summary.BrokenByStatus.OrderBy(k => k.Key))
            {
                sb.AppendLine($"  {kvp.Key}: {kvp.Value.Count} URL(s)");
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// Generates JSON summary.
    /// </summary>
    public string GenerateJson(CrawlSummary summary)
    {
        var data = new
        {
            start_url = summary.StartUrl,
            crawled_at = summary.CrawledAt.ToString("O"),
            time_taken_seconds = Math.Round(summary.TimeTaken.TotalSeconds, 2),
            stats = new
            {
                total_urls = summary.TotalUrls,
                success = summary.SuccessCount,
                redirects = summary.RedirectCount,
                broken = summary.BrokenCount,
                errors = summary.ErrorCount,
                broken_percent = summary.BrokenPercent
            },
            config = new
            {
                max_depth = summary.MaxDepth,
                concurrency = summary.Concurrency
            },
            broken_by_status = summary.BrokenByStatus.ToDictionary(
                kvp => kvp.Key.ToString(),
                kvp => new { count = kvp.Value.Count, urls = kvp.Value.Take(100).ToList() }),
            errors_by_type = summary.ErrorsByType.ToDictionary(
                kvp => kvp.Key,
                kvp => new { count = kvp.Value.Count, urls = kvp.Value.Take(100).ToList() })
        };

        return System.Text.Json.JsonSerializer.Serialize(data, new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true
        });
    }

    private static string PadRight(string text, int width)
    {
        if (text.Length > width)
            return text[..width];
        return text + new string(' ', width - text.Length);
    }
}
