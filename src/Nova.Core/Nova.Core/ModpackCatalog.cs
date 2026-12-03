using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core;

namespace Nova.Core
{
    /// <summary>One modpack in the browsable catalog.</summary>
    public sealed class ModpackHit
    {
        public string ProjectId { get; init; } = "";
        public string Slug { get; init; } = "";
        public string Title { get; init; } = "";
        public string Author { get; init; } = "";
        public string Description { get; init; } = "";
        public string IconUrl { get; init; } = "";
        public long Downloads { get; init; }
        public long Follows { get; init; }
        public List<string> Loaders { get; init; } = new();
        public List<string> GameVersions { get; init; } = new();
        public string LicenseLabel { get; init; } = "";
        public bool IsFeatured { get; init; }

        public string LoadersLabel => string.Join(" · ", Loaders.Where(l => l is "forge" or "fabric" or "neoforge" or "quilt").Select(Capitalize).DefaultIfEmpty("—"));
        public string DownloadsLabel => Downloads >= 1_000_000 ? (Downloads / 1_000_000.0).ToString("0.#") + "M" : Downloads >= 1_000 ? (Downloads / 1_000.0).ToString("0.#") + "K" : Downloads.ToString();
        public string LatestGameVersion => GameVersions.FirstOrDefault() ?? "";
        private static string Capitalize(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
    }

    /// <summary>A concrete downloadable file version of a modpack.</summary>
    public sealed class ModpackVersion
    {
        public string VersionNumber { get; init; } = "";
        public string Name { get; init; } = "";
        public string DownloadUrl { get; init; } = "";
        public string FileName { get; init; } = "";
        public long FileSize { get; init; }
        public string Sha512 { get; init; } = "";
        public List<string> Loaders { get; init; } = new();
        public List<string> GameVersions { get; init; } = new();
        public string DatePublished { get; init; } = "";

        public string SizeLabel => FileSize >= 1_048_576 ? (FileSize / 1_048_576.0).ToString("0.0") + " MB" : Math.Max(1, FileSize / 1024) + " KB";
        public string GameLabel => GameVersions.Count == 0 ? "any version" : GameVersions[0] + (GameVersions.Count > 1 ? " (+" + (GameVersions.Count - 1) + ")" : "");
    }

    /// <summary>
    /// Browses the Modrinth modpack catalog and resolves a concrete version for the
    /// requested Minecraft version + loader. Downloads are verified by SHA-512 before
    /// PackImporter is allowed to touch them.
    /// </summary>
    public sealed class ModpackCatalog : IDisposable
    {
        private const string Api = "https://api.modrinth.com/v2";
        private readonly HttpClient _http;

        public ModpackCatalog()
        {
            var handler = new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, PooledConnectionLifetime = TimeSpan.FromMinutes(5) };
            _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("NovaLauncher/0.2 (minecraft modpack launcher)");
        }

        public void Dispose() => _http.Dispose();

        public static readonly string[] Loaders = { "any", "forge", "fabric", "neoforge", "quilt" };

        /// <summary>Server-side filtered catalog page. Empty query browses by downloads.</summary>
        public async Task<List<ModpackHit>> SearchAsync(string query, string mcVersion, string loader, int limit, int offset, string sort, CancellationToken ct)
        {
            var facets = new List<string> { "[\"project_type:modpack\"]" };
            if (!string.IsNullOrWhiteSpace(mcVersion) && mcVersion != "any")
                facets.Add("[\"versions:" + mcVersion + "\"]");
            if (!string.IsNullOrWhiteSpace(loader) && loader != "any")
                facets.Add("[\"categories:" + loader + "\"]");
            string index = sort switch { "newest" => "newest", "updated" => "updated", "downloads" => "downloads", "follows" => "follows", _ => "relevance" };
            string url = $"{Api}/search?query={Uri.EscapeDataString(query ?? "")}&index={index}&limit={Math.Clamp(limit, 1, 50)}&offset={Math.Max(0, offset)}&facets={Uri.EscapeDataString("[" + string.Join(",", facets) + "]")}";
            using var stream = await _http.GetStreamAsync(url, ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, default, ct).ConfigureAwait(false);
            var hits = new List<ModpackHit>();
            if (!doc.RootElement.TryGetProperty("hits", out var arr)) return hits;
            foreach (var item in arr.EnumerateArray())
            {
                var cats = item.TryGetProperty("categories", out var c) && c.ValueKind == JsonValueKind.Array
                    ? c.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList()
                    : new List<string>();
                var versions = item.TryGetProperty("versions", out var v) && v.ValueKind == JsonValueKind.Array
                    ? v.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList()
                    : new List<string>();
                hits.Add(new ModpackHit
                {
                    ProjectId = Str(item, "project_id"),
                    Slug = Str(item, "slug"),
                    Title = Str(item, "title"),
                    Author = Str(item, "author"),
                    Description = Str(item, "description"),
                    IconUrl = Str(item, "icon_url"),
                    Downloads = item.TryGetProperty("downloads", out var d) && d.TryGetInt64(out var dl) ? dl : 0,
                    Follows = item.TryGetProperty("follows", out var f) && f.TryGetInt64(out var fl) ? fl : 0,
                    Loaders = cats.Where(x => x is "forge" or "fabric" or "neoforge" or "quilt").ToList(),
                    GameVersions = versions,
                    LicenseLabel = Str(item, "license"),
                    IsFeatured = item.TryGetProperty("featured_gallery", out _) && false
                });
            }
            return hits;
        }

        /// <summary>All versions of one pack, newest first, server-filtered where possible.</summary>
        public async Task<List<ModpackVersion>> VersionsAsync(string slugOrId, string mcVersion, string loader, CancellationToken ct)
        {
            var q = new List<string>();
            if (!string.IsNullOrWhiteSpace(mcVersion) && mcVersion != "any") q.Add("game_versions=" + Uri.EscapeDataString("[\"" + mcVersion + "\"]"));
            if (!string.IsNullOrWhiteSpace(loader) && loader != "any") q.Add("loaders=" + Uri.EscapeDataString("[\"" + loader + "\"]"));
            string url = $"{Api}/project/{Uri.EscapeDataString(slugOrId)}/version" + (q.Count > 0 ? "?" + string.Join("&", q) : "");
            using var stream = await _http.GetStreamAsync(url, ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, default, ct).ConfigureAwait(false);
            var list = new List<ModpackVersion>();
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                var files = item.TryGetProperty("files", out var f) && f.ValueKind == JsonValueKind.Array
                    ? f.EnumerateArray().ToList() : new List<JsonElement>();
                if (files.Count == 0) continue;
                var primary = files.FirstOrDefault(x => x.TryGetProperty("primary", out var p) && p.ValueKind == JsonValueKind.True);
                if (primary.ValueKind == JsonValueKind.Undefined) primary = files[0];
                if (!primary.TryGetProperty("url", out var u)) continue;
                var loaders = item.TryGetProperty("loaders", out var l) && l.ValueKind == JsonValueKind.Array
                    ? l.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList() : new List<string>();
                var gv = item.TryGetProperty("game_versions", out var g) && g.ValueKind == JsonValueKind.Array
                    ? g.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList() : new List<string>();
                list.Add(new ModpackVersion
                {
                    VersionNumber = Str(item, "version_number"),
                    Name = Str(item, "name"),
                    DownloadUrl = u.GetString() ?? "",
                    FileName = Str(primary, "filename"),
                    FileSize = primary.TryGetProperty("size", out var sz) && sz.TryGetInt64(out var szv) ? szv : 0,
                    Sha512 = (primary.TryGetProperty("hashes", out var h) && h.TryGetProperty("sha512", out var s5)) ? (s5.GetString() ?? "") : "",
                    Loaders = loaders,
                    GameVersions = gv,
                    DatePublished = Str(item, "date_published")
                });
            }
            return list.OrderByDescending(x => x.DatePublished, StringComparer.Ordinal).ToList();
        }

        /// <summary>
        /// Pick the best file for (mcVersion, loader): exact loader match first, then the
        /// newest compatible release. Returns null when the pack has nothing compatible.
        /// </summary>
        public static ModpackVersion? Choose(IEnumerable<ModpackVersion> versions, string mcVersion, string loader)
        {
            var viable = versions.Where(v => v.DownloadUrl.Length > 0 && (v.FileName.EndsWith(".mrpack", StringComparison.OrdinalIgnoreCase) || v.FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)))
                .Where(v => mcVersion is "any" or "" || v.GameVersions.Count == 0 || v.GameVersions.Contains(mcVersion))
                .ToList();
            if (viable.Count == 0) return null;
            if (!string.IsNullOrWhiteSpace(loader) && loader != "any")
            {
                var exact = viable.Where(v => v.Loaders.Contains(loader, StringComparer.OrdinalIgnoreCase)).ToList();
                if (exact.Count > 0) return exact[0];
                return null; // pack has no build for this loader
            }
            return viable[0];
        }

        /// <summary>Download one pack file into the cache with a hard size cap and SHA-512 verification.</summary>
        public async Task<string> DownloadAsync(ModpackVersion version, LauncherPaths paths, IProgress<(long done, long total)>? progress, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(version.DownloadUrl)) throw new InvalidOperationException("this pack version has no download link");
            string safe = PackImporter.MakeId(version.FileName.Length > 0 ? Path.GetFileNameWithoutExtension(version.FileName) : "modpack");
            string ext = version.FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && !version.FileName.EndsWith(".mrpack", StringComparison.OrdinalIgnoreCase) ? ".zip" : ".mrpack";
            string target = Path.Combine(paths.Cache, "modpacks", safe + "-" + version.VersionNumber.Replace(' ', '_') + ext);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);

            if (File.Exists(target) && (version.FileSize == 0 || new FileInfo(target).Length == version.FileSize))
            {
                // A finished file from an earlier install: reuse it only if the hash still matches.
                if (version.Sha512.Length == 0 || await VerifyAsync(target, version.Sha512, ct).ConfigureAwait(false))
                {
                    progress?.Report((new FileInfo(target).Length, new FileInfo(target).Length));
                    return target;
                }
                TryDelete(target); // corrupted cache entry - rebuild it
            }
            // A leftover partial from a previous install is resumed, not thrown away:
            // that is exactly what makes flaky links survivable here.

            long cap = Math.Max(version.FileSize > 0 ? version.FileSize * 2 : 0, 512L * 1024 * 1024); // Modrinth files are much smaller than this
            string temp = target + ".part";

            // This machine's network (and many home connections / CDN edges) drops long
            // HTTPS streams: WinHTTP reports 0x80090330 or the peer resets the socket after
            // 10-30 MB. Nova's own Downloader handles this with byte-range resume, so the
            // catalog does the same: keep the partial file and continue from where it died.
            var started = DateTime.UtcNow;
            var deadline = started + TimeSpan.FromMinutes(30);
            int failures = 0;
            int restarts = 0;
            while (DateTime.UtcNow < deadline)
            {
                ct.ThrowIfCancellationRequested();
                long have = File.Exists(temp) ? new FileInfo(temp).Length : 0;
                if (version.FileSize > 0 && have > version.FileSize) { TryDelete(temp); have = 0; } // stale/corrupt partial
                if (version.FileSize > 0 && have == version.FileSize) break; // already complete
                if (have > cap) throw new InvalidDataException("pack file is larger than the safety limit");
                try
                {
                    bool done = await DownloadRangeAsync(version, temp, have, cap, progress, ct).ConfigureAwait(false);
                    if (done) break;
                    failures++;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or TaskCanceledException)
                {
                    failures++;
                    long nowHave = File.Exists(temp) ? new FileInfo(temp).Length : 0;
                    if (ex is InvalidDataException && nowHave > have) { TryDelete(temp); restarts++; } // size guard tripped: start over
                    if (nowHave <= have)
                    {
                        // No progress at all - the origin may refuse ranges or the link is fully down.
                        if (++restarts > 6) throw new IOException("download keeps failing without progress: " + ex.Message, ex);
                        TryDelete(temp);
                        await Task.Delay(TimeSpan.FromSeconds(Math.Min(2 * restarts, 10)), ct).ConfigureAwait(false);
                    }
                    else
                    {
                        progress?.Report((nowHave, version.FileSize > 0 ? version.FileSize : nowHave));
                        await Task.Delay(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
                    }
                }
                if (failures > 200) throw new IOException("too many download interruptions - check the connection and try again");
            }

            long final = File.Exists(temp) ? new FileInfo(temp).Length : 0;
            if (version.FileSize > 0 && final != version.FileSize)
                throw new IOException($"download incomplete ({final / 1_048_576.0:0.0} / {version.FileSize / 1_048_576.0:0.0} MB) - press install again, Nova resumes from here");
            if (version.Sha512.Length > 0 && !await VerifyAsync(temp, version.Sha512, ct).ConfigureAwait(false))
            {
                TryDelete(temp);
                throw new InvalidDataException("checksum mismatch after download - the file was corrupted in transit, press install again");
            }
            progress?.Report((final, final));
            if (File.Exists(target)) File.Delete(target);
            File.Move(temp, target);
            return target;
        }

        /// <summary>One HTTP request that appends to the partial file. Returns true when the file is complete.</summary>
        private async Task<bool> DownloadRangeAsync(ModpackVersion version, string temp, long offset, long cap, IProgress<(long done, long total)>? progress, CancellationToken ct)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, version.DownloadUrl);
            request.Version = System.Net.HttpVersion.Version11;
            request.VersionPolicy = HttpVersionPolicy.RequestVersionOrLower;
            if (offset > 0) request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(offset, null);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (offset > 0 && response.StatusCode == System.Net.HttpStatusCode.OK)
            {
                TryDelete(temp); // server ignored Range: restart cleanly
                offset = 0;
            }
            response.EnsureSuccessStatusCode();
            long total = version.FileSize > 0
                ? version.FileSize
                : (response.Content.Headers.ContentRange?.Length ?? (response.Content.Headers.ContentLength ?? 0) + offset);
            if (total > cap) throw new InvalidDataException("pack file is larger than the safety limit");
            await using var input = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using var output = new FileStream(temp, offset > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
            var buffer = new byte[81920];
            long done = offset, last = 0;
            int read;
            while ((read = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                done += read;
                if (done > cap) throw new InvalidDataException("pack file is larger than the safety limit");
                await output.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                if (done - last > 1_000_000) { progress?.Report((done, total)); last = done; }
            }
            progress?.Report((done, total));
            return total > 0 ? done >= total : false; // unknown size: caller loops until Content-Length matches
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        private static async Task<bool> VerifyAsync(string path, string expectedSha512, CancellationToken ct)
        {
            using var sha = System.Security.Cryptography.SHA512.Create();
            await using var stream = File.OpenRead(path);
            byte[] hash;
            try { hash = await sha.ComputeHashAsync(stream, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { throw; }
            catch { return false; }
            return Convert.ToHexString(hash).Equals(expectedSha512, StringComparison.OrdinalIgnoreCase);
        }

        private static string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "") : "";
    }
}
