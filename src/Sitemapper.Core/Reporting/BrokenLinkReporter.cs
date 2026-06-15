using System.Text;
using Sitemapper.Core.Crawler;

namespace Sitemapper.Core.Reporting;

/// <summary>
/// Generates broken link reports grouped by status code.
/// </summary>
public class BrokenLinkReporter
{
    /// <summary>
    /// Generates a human-readable broken link report.
    /// </summary>
    public string GenerateReport(CrawlSummary summary)
    {
        var sb = new StringBuilder();

        if (summary.BrokenCount == 0 && summary.ErrorCount == 0)
        {
            sb.AppendLine("✅ No broken links or errors found.");
            return sb.ToString();
        }

        sb.AppendLine("🔗 Broken Links Report");
        sb.AppendLine(new string('=', 70));

        if (summary.BrokenCount > 0)
        {
            sb.AppendLine($"\n📊 Total broken links: {summary.BrokenCount} ({summary.BrokenPercent}% of all URLs)");
            sb.AppendLine();

            foreach (var kvp in summary.BrokenByStatus.OrderBy(k => k.Key))
            {
                sb.AppendLine($"  [{kvp.Key}] ({(HttpStatusDescription(kvp.Key))}) — {kvp.Value.Count} URL(s):");
                foreach (var url in kvp.Value.Take(20))
                {
                    sb.AppendLine($"    - {url}");
                }
                if (kvp.Value.Count > 20)
                {
                    sb.AppendLine($"    ... and {kvp.Value.Count - 20} more");
                }
                sb.AppendLine();
            }
        }

        if (summary.ErrorCount > 0)
        {
            sb.AppendLine($"\n❌ Errors ({summary.ErrorCount}):");
            foreach (var kvp in summary.ErrorsByType)
            {
                sb.AppendLine($"  {kvp.Key}: {kvp.Value.Count} URL(s)");
                foreach (var url in kvp.Value.Take(10))
                {
                    sb.AppendLine($"    - {url}");
                }
                if (kvp.Value.Count > 10)
                {
                    sb.AppendLine($"    ... and {kvp.Value.Count - 10} more");
                }
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// Generates JSON output for broken links.
    /// </summary>
    public string GenerateJsonReport(CrawlSummary summary)
    {
        var brokenData = new
        {
            total_broken = summary.BrokenCount,
            total_errors = summary.ErrorCount,
            broken_percent = summary.BrokenPercent,
            by_status = summary.BrokenByStatus.ToDictionary(
                kvp => kvp.Key.ToString(),
                kvp => new { count = kvp.Value.Count, urls = kvp.Value }),
            by_error = summary.ErrorsByType.ToDictionary(
                kvp => kvp.Key,
                kvp => new { count = kvp.Value.Count, urls = kvp.Value })
        };

        return System.Text.Json.JsonSerializer.Serialize(brokenData, new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true
        });
    }

    private static string HttpStatusDescription(int code)
    {
        return code switch
        {
            400 => "Bad Request",
            401 => "Unauthorized",
            403 => "Forbidden",
            404 => "Not Found",
            405 => "Method Not Allowed",
            408 => "Request Timeout",
            410 => "Gone",
            429 => "Too Many Requests",
            500 => "Internal Server Error",
            502 => "Bad Gateway",
            503 => "Service Unavailable",
            504 => "Gateway Timeout",
            _ => "Unknown"
        };
    }
}
