using System.Text.RegularExpressions;

namespace Sitemapper.Cli.App;

/// <summary>
/// Parses command-line arguments for the sitemapper tool.
/// </summary>
public class CommandLineParser
{
    /// <summary>
    /// Parsed settings from command-line arguments.
    /// </summary>
    public class CliOptions
    {
        public string? Url { get; set; }
        public int Depth { get; set; } = 3;
        public int Concurrency { get; set; } = 5;
        public string? OutputDir { get; set; }
        public string Format { get; set; } = "table";
        public int Timeout { get; set; } = 30;
        public string UserAgent { get; set; } = "Sitemapper/1.0";
        public bool NoSitemap { get; set; }
        public List<string> Exclude { get; set; } = new();
        public bool Help { get; set; }
        public bool ShowVersion { get; set; }
    }

    /// <summary>
    /// Parses command-line arguments.
    /// </summary>
    public static CliOptions Parse(string[] args)
    {
        var options = new CliOptions();
        var i = 0;

        while (i < args.Length)
        {
            var arg = args[i];

            switch (arg.ToLowerInvariant())
            {
                case "--url":
                case "-u":
                    if (++i < args.Length) options.Url = args[i];
                    break;

                case "--depth":
                case "-d":
                    if (++i < args.Length && int.TryParse(args[i], out var depth))
                        options.Depth = Math.Max(1, depth);
                    break;

                case "--concurrency":
                case "-c":
                    if (++i < args.Length && int.TryParse(args[i], out var concurrency))
                        options.Concurrency = Math.Max(1, Math.Min(50, concurrency));
                    break;

                case "--output":
                case "-o":
                    if (++i < args.Length) options.OutputDir = args[i];
                    break;

                case "--format":
                case "-f":
                    if (++i < args.Length)
                    {
                        var fmt = args[i].ToLowerInvariant();
                        options.Format = fmt switch
                        {
                            "json" => "json",
                            "xml" => "xml",
                            "table" => "table",
                            _ => "table"
                        };
                    }
                    break;

                case "--timeout":
                case "-t":
                    if (++i < args.Length && int.TryParse(args[i], out var timeout))
                        options.Timeout = Math.Max(1, timeout);
                    break;

                case "--user-agent":
                case "-a":
                    if (++i < args.Length) options.UserAgent = args[i];
                    break;

                case "--no-sitemap":
                    options.NoSitemap = true;
                    break;

                case "--exclude":
                case "-e":
                    if (++i < args.Length) options.Exclude.Add(args[i]);
                    break;

                case "--help":
                case "-h":
                    options.Help = true;
                    break;

                case "--version":
                case "-v":
                    options.ShowVersion = true;
                    break;

                default:
                    // Unknown argument, skip
                    break;
            }

            i++;
        }

        return options;
    }

    /// <summary>
    /// Generates the help text.
    /// </summary>
    public static string GetHelpText()
    {
        return @"
Sitemapper - CLI Website Crawler & Sitemap Generator
=====================================================

USAGE:
  sitemapper --url <url> [options]

REQUIRED:
  --url, -u <url>              Starting URL to crawl

OPTIONS:
  --depth, -d <n>              Maximum crawl depth (default: 3)
  --concurrency, -c <n>        Max concurrent requests (default: 5, max: 50)
  --output, -o <dir>           Output directory (default: ./sitemapper-output)
  --format, -f <format>        Output format: table, json, xml (default: table)
  --timeout, -t <s>            Request timeout in seconds (default: 30)
  --user-agent, -a <str>       Custom User-Agent string
  --no-sitemap                 Skip sitemap.xml generation
  --exclude, -e <pattern>      Regex pattern to exclude URLs (can repeat)
  --help, -h                   Show this help message
  --version, -v                Show version information

EXAMPLES:
  sitemapper --url https://example.com
  sitemapper -u https://example.com -d 5 -c 10 -o ./reports -f json
  sitemapper --url https://site.com --exclude ""\.(pdf|zip|jpg)$"" --no-sitemap
  sitemapper --url https://site.com --user-agent ""MyBot/1.0"" --timeout 60

OUTPUT FILES (generated in output directory):
  sitemap.xml           - W3C-standard sitemap
  summary.json          - Crawl summary in JSON format
  broken-links.json     - Broken links report in JSON format
  broken-links.txt      - Broken links report (human-readable)
  summary.txt           - Crawl summary table (human-readable)
";
    }

    /// <summary>
    /// Validates the parsed options.
    /// </summary>
    public static (bool IsValid, string? Error) Validate(CliOptions options)
    {
        if (options.Help || options.ShowVersion)
            return (true, null);

        if (string.IsNullOrWhiteSpace(options.Url))
            return (false, "Error: --url is required. Use --help for usage information.");

        if (!Uri.TryCreate(options.Url, UriKind.Absolute, out var uri))
            return (false, "Error: Invalid URL format. URL must be absolute (e.g., https://example.com).");

        if (uri.Scheme != "http" && uri.Scheme != "https")
            return (false, "Error: URL scheme must be http or https.");

        if (options.Depth < 1 || options.Depth > 100)
            return (false, "Error: Depth must be between 1 and 100.");

        if (options.Timeout < 1 || options.Timeout > 300)
            return (false, "Error: Timeout must be between 1 and 300 seconds.");

        return (true, null);
    }
}
