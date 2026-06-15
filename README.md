  <img src="cover.png" alt="sitemapper — CLI Website Crawler & Sitemap Generator" width="100%">

# sitemapper

> Crawl, Map, Report — Website Intelligence at Your Fingertips

[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
[![.NET](https://img.shields.io/badge/.NET-9.0-512BD4)](https://dotnet.microsoft.com/)
[![CLI](https://img.shields.io/badge/CLI-C%23-blueviolet)](https://github.com/AFS-Agentics/sitemapper)

**sitemapper** is a fast, cross-platform CLI website crawler written in C#. It recursively crawls websites, generates standard `sitemap.xml` files, finds broken links, and produces detailed reports in JSON, XML, and human-readable table formats.

## Features

- 🚀 **Async concurrent crawling** — configurable depth, concurrency, and timeouts
- 🗺️ **W3C-standard sitemap.xml generation** — with lastmod, changefreq, and priority
- 🔗 **Broken link detection** — 4xx/5xx URLs grouped by status code
- 📊 **Multi-format reporting** — table (human-readable), JSON, and XML
- ⏱️ **Redirect following** — up to 5 hops, with chain tracking
- 🤖 **robots.txt respect** — honors Disallow/Allow directives
- 🎯 **URL filtering** — exclude by regex pattern or domain whitelist
- 🛡️ **Graceful error handling** — timeouts, DNS failures, SSL errors
- 💻 **Cross-platform** — runs on macOS, Linux, and Windows (.NET 9.0)

## Installation

### Prerequisites

- [.NET 9.0 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)

### From source

```bash
git clone https://github.com/AFS-Agentics/sitemapper.git
cd sitemapper
dotnet build -c Release
dotnet run --project src/Sitemapper.Cli -- --url https://example.com
```

### Install as a global tool

```bash
# After cloning and building
dotnet pack -c Release
dotnet tool install --global --add-source ./nupkg Sitemapper.Cli
sitemapper --url https://example.com
```

## Usage

### Quick start

```bash
sitemapper --url https://example.com
```

This crawls `https://example.com` with default settings and outputs results to `./sitemapper-output/`.

### Options

```
--url, -u <url>              Starting URL to crawl (required)
--depth, -d <n>              Maximum crawl depth (default: 3)
--concurrency, -c <n>        Max concurrent requests (default: 5, max: 50)
--output, -o <dir>           Output directory (default: ./sitemapper-output)
--format, -f <format>        Output format: table, json, xml (default: table)
--timeout, -t <s>            Request timeout in seconds (default: 30)
--user-agent, -a <str>       Custom User-Agent string
--no-sitemap                 Skip sitemap.xml generation
--exclude, -e <pattern>      Regex pattern to exclude URLs (can repeat)
--help, -h                   Show help message
--version, -v                Show version information
```

### Examples

**Basic crawl:**
```bash
sitemapper --url https://example.com
```

**Deep crawl with high concurrency:**
```bash
sitemapper -u https://example.com -d 5 -c 10 -o ./reports -f json
```

**Exclude file types and skip sitemap:**
```bash
sitemapper --url https://site.com --exclude "\.(pdf|zip|jpg)$" --no-sitemap
```

**Custom timeout and user agent:**
```bash
sitemapper --url https://site.com --user-agent "MyBot/1.0" --timeout 60
```

**JSON output for scripting:**
```bash
sitemapper -u https://example.com -f json | jq '.stats'
```

## Output Files

All files are written to the specified output directory (default: `./sitemapper-output/`):

| File | Description |
|------|-------------|
| `sitemap.xml` | W3C-standard XML sitemap |
| `summary.json` | Crawl summary statistics in JSON |
| `summary.txt` | Human-readable crawl summary table |
| `broken-links.json` | Broken links report in JSON |
| `broken-links.txt` | Broken links report (human-readable) |

## Project Structure

```
sitemapper/
├── src/
│   ├── Sitemapper.Cli/          # CLI entry point & argument parsing
│   │   ├── Program.cs
│   │   └── App/
│   │       ├── CommandLineParser.cs
│   │       └── ConsoleRenderer.cs
│   └── Sitemapper.Core/         # Core crawling & reporting engine
│       ├── Crawler/
│       │   ├── WebCrawler.cs
│       │   ├── CrawlResult.cs
│       │   └── UrlNormalizer.cs
│       ├── Sitemap/
│       │   └── SitemapGenerator.cs
│       └── Reporting/
│           ├── BrokenLinkReporter.cs
│           └── SummaryReport.cs
├── tests/
│   └── Sitemapper.Tests/        # xUnit test suite (32 tests)
│       ├── UrlNormalizerTests.cs
│       └── CrawlerTests.cs
└── Sitemapper.sln
```

## Test Suite

```bash
dotnet test
```

32 tests covering:
- URL normalization (relative, absolute, fragments, ports, case)
- Crawler logic (simple sites, broken links, redirects, depth limits)
- Error handling (timeouts, exclude patterns, robots.txt)
- Domain matching and link extraction

## API

### Core Library

The `Sitemapper.Core` library provides a reusable crawling API:

```csharp
using Sitemapper.Core.Crawler;

// Configure
var settings = new CrawlerSettings
{
    StartUrl = "https://example.com",
    MaxDepth = 3,
    Concurrency = 5
};

// Create HttpClientFactory
var handler = new HttpClientHandler();
var client = new HttpClient(handler);
var factory = new SimpleHttpClientFactory(client);

// Crawl
var crawler = new WebCrawler(factory, settings);
CrawlSummary summary = await crawler.CrawlAsync();

// Results
Console.WriteLine($"Total URLs: {summary.TotalUrls}");
Console.WriteLine($"Broken: {summary.BrokenCount}");
```

## License

MIT License — see [LICENSE](LICENSE) for details.

---

Built with ❤️ by [AFS Agentics](https://github.com/AFS-Agentics)
