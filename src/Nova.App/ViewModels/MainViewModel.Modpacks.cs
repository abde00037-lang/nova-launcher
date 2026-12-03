using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core;

namespace Nova.App.ViewModels;

/// <summary>
/// Modpacks page: browse the Modrinth pack catalog, pick a build, install it as a
/// ready-to-play Nova instance, or just launch it.
/// </summary>
public partial class MainViewModel
{
    private const int ModpackPageSize = 20;
    private ModpackCatalog? _packCatalog;
    private CancellationTokenSource? _packSearchCts;
    private CancellationTokenSource? _packInstallCts;
    private System.Threading.Timer? _packSearchDebounce;
    private int _modpackOffset;
    private bool _modpacksShown;
    private string? _selectedPackSlug;
    private string _modpackQuery = "";
    private string _modpackMcFilter = "any";
    private string _modpackLoaderFilter = "any";
    private string _modpackStatus = "Browse Modrinth modpacks - press a pack to load its builds.";
    private bool _modpackBusy;
    private bool _modpackHasMore;
    private string _modpackInstallStatus = "";
    private string _modpackSearchMode = "downloads";
    private readonly List<ModpackVersion> _modpackVersions = new();
    private readonly Dictionary<string, string> _modpackInstalledVersions = new(StringComparer.OrdinalIgnoreCase);

    public ObservableCollection<ModpackRowVm> Modpacks { get; } = new();

    private RelayCommand? _loadMoreModpacksCommand;
    public RelayCommand LoadMoreModpacksCommand => _loadMoreModpacksCommand ??= new RelayCommand(() => { if (CanLoadMoreModpacks) _ = LoadMoreModpacksAsync(); }, () => CanLoadMoreModpacks);
    public ObservableCollection<ModpackVersionVm> ModpackVersionChoices { get; } = new();
    public ObservableCollection<string> ModpackMinecraftChoices { get; } = new();
    public string[] ModpackLoaderChoices { get; } = { "any", "forge", "fabric", "neoforge", "quilt" };

    public string ModpackQuery
    {
        get => _modpackQuery;
        set { if (Set(ref _modpackQuery, value ?? "", "ModpackQuery")) ScheduleModpackSearch(); }
    }

    public string ModpackMinecraftFilter
    {
        get => _modpackMcFilter;
        set { if (Set(ref _modpackMcFilter, value ?? "", "ModpackMinecraftFilter")) ScheduleModpackSearch(); }
    }

    public string ModpackLoaderFilter
    {
        get => _modpackLoaderFilter;
        set { if (Set(ref _modpackLoaderFilter, value ?? "any", "ModpackLoaderFilter")) ScheduleModpackSearch(); }
    }

    public string ModpackStatus
    {
        get => _modpackStatus;
        private set => Set(ref _modpackStatus, value, "ModpackStatus");
    }

    public string ModpackInstallStatus
    {
        get => _modpackInstallStatus;
        private set => Set(ref _modpackInstallStatus, value, "ModpackInstallStatus");
    }

    public bool IsModpackBusy
    {
        get => _modpackBusy;
        private set { if (Set(ref _modpackBusy, value, "IsModpackBusy")) Raise("CanLoadMoreModpacks"); }
    }

    public bool HasMoreModpacks
    {
        get => _modpackHasMore;
        private set { if (Set(ref _modpackHasMore, value, "HasMoreModpacks")) Raise("CanLoadMoreModpacks"); }
    }

    public bool CanLoadMoreModpacks => _modpackHasMore && !_modpackBusy;

    public string ModpackSortLabel => _modpackSearchMode switch
    {
        "downloads" => "MOST DOWNLOADED",
        "follows" => "MOST FOLLOWED",
        "newest" => "NEWEST",
        "updated" => "RECENTLY UPDATED",
        _ => "BEST MATCH"
    };

    public string ModpackSelectionLabel => _selectedPackSlug == null
        ? "select a pack above"
        : "builds of " + (Modpacks.FirstOrDefault(p => string.Equals(p.Model.Slug, _selectedPackSlug, StringComparison.OrdinalIgnoreCase))?.Title ?? _selectedPackSlug);

    public bool HasModpackSelection => _selectedPackSlug != null;

    /// <summary>Called when the Modpacks page becomes visible.</summary>
    public async void ActivateModpacks()
    {
        if (!_modpacksShown)
        {
            _modpacksShown = true;
            BuildModpackMinecraftChoices();
            await SearchModpacksAsync(append: false);
        }
    }

    private void BuildModpackMinecraftChoices()
    {
        ModpackMinecraftChoices.Clear();
        var previous = _modpackMcFilter;
        var versions = new List<string>();
        foreach (var instance in Instances)
            if (!string.IsNullOrWhiteSpace(instance.McVersion) && instance.McVersion != "—" && !versions.Contains(instance.McVersion))
                versions.Add(instance.McVersion);
        versions.Sort((a, b) => CompareMinecraftVersions(b, a));
        ModpackMinecraftChoices.Add("any");
        foreach (var v in versions.Take(30)) ModpackMinecraftChoices.Add(v);
        // 1.20.1 is the single most common pack target; keep it reachable even with no matching instance.
        if (!versions.Contains("1.20.1")) ModpackMinecraftChoices.Add("1.20.1");
        _modpackMcFilter = ModpackMinecraftChoices.Contains(previous) ? previous : "any";
        Raise("ModpackMinecraftFilter");
        static int CompareMinecraftVersions(string x, string y)
        {
            var a = x.Split('.'); var b = y.Split('.');
            for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
            {
                int ai = i < a.Length && int.TryParse(a[i], out var av) ? av : 0;
                int bi = i < b.Length && int.TryParse(b[i], out var bv) ? bv : 0;
                if (ai != bi) return ai - bi;
            }
            return 0;
        }
    }

    private void TouchModpackSearch()
    {
        if (_modpacksShown) ScheduleModpackSearch();
    }

    private void ScheduleModpackSearch()
    {
        _packSearchDebounce?.Dispose();
        _packSearchDebounce = new System.Threading.Timer(_ =>
        {
            _ = RunOnUiAsync(async () => { try { await SearchModpacksAsync(append: false); } catch { } });
        }, null, 450, Timeout.Infinite);
    }

    public async Task SearchModpacksAsync(bool append)
    {
        if (_packInstallCts != null) return; // never fight an install
        var previous = _packSearchCts;
        _packSearchCts = null;
        if (previous != null)
        {
            // A settled search disposes its CTS but leaves it in the field; Cancel()
            // on a disposed source throws ObjectDisposedException (crashed the app).
            try { previous.Cancel(); } catch (ObjectDisposedException) { }
        }
        var cts = new CancellationTokenSource();
        _packSearchCts = cts;
        var ct = cts.Token;
        if (!append)
        {
            _modpackOffset = 0;
            _selectedPackSlug = null;
            ModpackStatus = "searching the Modrinth catalog…";
        }
        IsModpackBusy = true;
        try
        {
            string query = _modpackQuery.Trim();
            string mc = string.IsNullOrWhiteSpace(_modpackMcFilter) ? "any" : _modpackMcFilter;
            string loader = _modpackLoaderFilter;
            string sortMode = _modpackSearchMode;
            int offset = _modpackOffset;
            var hits = await Task.Run(async () =>
            {
                using var catalog = new ModpackCatalog();
                return await catalog.SearchAsync(query, mc, loader, ModpackPageSize, offset, sortMode, ct).ConfigureAwait(false);
            }, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (!ReferenceEquals(_packSearchCts, cts)) return;
            RunOnUi(() =>
            {
                if (!append) Modpacks.Clear();
                foreach (var hit in hits)
                    if (!append || !Modpacks.Any(r => r.Model.ProjectId == hit.ProjectId))
                        Modpacks.Add(new ModpackRowVm(hit));
                _modpackOffset += hits.Count;
                HasMoreModpacks = hits.Count >= ModpackPageSize;
                var a = string.IsNullOrWhiteSpace(mc) || mc == "any" ? "all versions" : $"MC {mc}";
                ModpackStatus = Modpacks.Count == 0
                    ? $"no modpacks for {a} {(loader == "any" ? "" : loader + " ")}matched{(query.Length > 0 ? " ‘" + query + "’" : "")} - try another filter or ‘any’"
                    : $"{Modpacks.Count} modpacks · {a}{(loader == "any" ? "" : " · " + loader)} · {ModpackSortLabel.ToLowerInvariant()}";
            });
            _ = LoadModpackIconsAsync(ct);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            RunOnUi(() => ModpackStatus = "search failed: " + ex.Message);
        }
        finally
        {
            if (ReferenceEquals(_packSearchCts, cts)) { _packSearchCts = null; IsModpackBusy = false; }
            cts.Dispose(); // safe: either we cleared the field or a newer search owns its own CTS
        }
    }

    public Task LoadMoreModpacksAsync() => SearchModpacksAsync(append: true);

    public void CycleModpackSort()
    {
        string[] modes = { "downloads", "follows", "newest", "updated", "relevance" };
        int i = Array.IndexOf(modes, _modpackSearchMode);
        _modpackSearchMode = modes[(i + 1) % modes.Length];
        Raise("ModpackSortLabel");
        TouchModpackSearch();
    }

    private async Task LoadModpackIconsAsync(CancellationToken ct)
    {
        foreach (var row in Modpacks.ToList())
        {
            if (ct.IsCancellationRequested) return;
            string? path = await IconCache.FetchAsync(row.Model.IconUrl, Path.Combine(Paths.Cache, "modpack-icons"), "pack-" + (row.Model.Slug.Length > 0 ? row.Model.Slug : row.Model.ProjectId), ct).ConfigureAwait(false);
            if (path != null) RunOnUi(() => row.ApplyIcon(path));
        }
    }

    /// <summary>Load the concrete builds of a pack, newest compatible first.</summary>
    public async Task SelectModpackAsync(ModpackRowVm row)
    {
        if (row == null) return;
        _selectedPackSlug = row.Model.Slug.Length > 0 ? row.Model.Slug : row.Model.ProjectId;
        Raise("ModpackSelectionLabel"); Raise("HasModpackSelection");
        ModpackVersionChoices.Clear();
        _modpackVersions.Clear();
        ModpackInstallStatus = "loading builds of " + row.Title + "…";
        try
        {
            string mc = _modpackMcFilter == "any" ? "any" : _modpackMcFilter;
            string loader = _modpackLoaderFilter;
            string slug = _selectedPackSlug!;
            var versions = await Task.Run(async () =>
            {
                using var catalog = new ModpackCatalog();
                return await catalog.VersionsAsync(slug, mc == "any" ? "" : mc, loader == "any" ? "" : loader, CancellationToken.None).ConfigureAwait(false);
            }).ConfigureAwait(false);
            RunOnUi(() =>
            {
                _modpackVersions.AddRange(versions);
                string? preferred = _modpackInstalledVersions.TryGetValue(row.Model.Title, out var installed) ? installed : null;
                foreach (var v in versions.Take(40))
                {
                    var choice = new ModpackVersionVm(v) { IsSelected = preferred != null && v.VersionNumber == preferred };
                    ModpackVersionChoices.Add(choice);
                }
                if (!ModpackVersionChoices.Any(c => c.IsSelected) && ModpackVersionChoices.Count > 0)
                    ModpackVersionChoices[0].IsSelected = true;
                ModpackInstallStatus = versions.Count == 0
                    ? "this pack has no build for the chosen Minecraft version / loader"
                    : $"{versions.Count} builds · {row.Title} · pick one, then INSTALL & PLAY";
            });
        }
        catch (Exception ex)
        {
            RunOnUi(() => ModpackInstallStatus = "could not load builds: " + ex.Message);
        }
    }

    public void PickModpackVersion(ModpackVersionVm row)
    {
        if (row == null) return;
        foreach (var choice in ModpackVersionChoices) choice.IsSelected = ReferenceEquals(choice, row);
        if (row.Model.VersionNumber.Length > 0) ModpackInstallStatus = "selected build " + row.Model.VersionNumber + " — INSTALL & PLAY to install it";
    }

    /// <summary>One-click: resolve the newest compatible build when none is picked, then install (and optionally launch).</summary>
    public async Task QuickInstallModpackAsync(ModpackRowVm row, bool launchAfter)
    {
        if (row == null) return;
        if (_packInstallCts != null) { ModpackInstallStatus = "another install is already running"; return; }
        if (_selectedPackSlug != (row.Model.Slug.Length > 0 ? row.Model.Slug : row.Model.ProjectId) || !ModpackVersionChoices.Any(c => c.IsSelected))
            await SelectModpackAsync(row);
        if (!ModpackVersionChoices.Any(c => c.IsSelected)) { ModpackInstallStatus = "no compatible build was found for this pack"; return; }
        await InstallModpackAsync(launchAfter);
    }

    /// <summary>Download the selected build, import it as a Nova instance, refresh, and optionally launch it.</summary>
    public async Task InstallModpackAsync(bool launchAfter)
    {
        var row = Modpacks.FirstOrDefault(p => p.Model.Slug == _selectedPackSlug || p.Model.ProjectId == _selectedPackSlug);
        if (row == null) { ModpackInstallStatus = "pick a pack first"; return; }
        if (row.IsBusy) return;
        var chosen = ModpackVersionChoices.FirstOrDefault(c => c.IsSelected)?.Model;
        if (chosen == null) { ModpackInstallStatus = "pick a build first"; return; }

        _packInstallCts = new CancellationTokenSource();
        var ct = _packInstallCts.Token;
        row.IsBusy = true;
        row.BusyLabel = "downloading…";
        ModpackInstallStatus = "downloading " + chosen.FileName + " (" + chosen.SizeLabel + ")…";
        AppendConsole("INFO", "modpacks: installing " + row.Title + " " + chosen.VersionNumber);
        try
        {
            int lastPct = -1;
            var progress = new Progress<(long done, long total)>(p =>
            {
                if (p.total <= 0) return;
                int pct = (int)(p.done * 100 / p.total);
                if (pct != lastPct)
                {
                    lastPct = pct;
                    ModpackInstallStatus = $"downloading {chosen.FileName} — {pct}% ({p.done / 1_048_576.0:0.0} / {p.total / 1_048_576.0:0.0} MB)";
                }
            });
            var paths = Paths;
            string zip = await Task.Run(async () =>
            {
                using var catalog = new ModpackCatalog();
                return await catalog.DownloadAsync(chosen, paths, progress, ct).ConfigureAwait(false);
            }, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();

            row.BusyLabel = "installing files…";
            ModpackInstallStatus = "verified · importing " + row.Title + "…";
            var log = new Progress<string>(_ => { });
            var fileProgress = new Progress<PackImportProgress>(p =>
            {
                if (p.Total > 0 && !p.Completed.Equals(p.Total) && p.Completed % 25 != 0) return;
                RunOnUi(() => ModpackInstallStatus = $"installing {p.Completed}/{p.Total} files · {row.Title}");
            });
            var result = await Task.Run(() => PackImporter.ImportAsync(zip, paths, instanceId: null, displayName: row.Title, log: log, ct: ct, progress: fileProgress), ct).ConfigureAwait(false);
            AppendConsole(result.SetupFailed ? "WARN" : "OK", "modpacks: " + row.Title + " - " + result.Summary);
            RunOnUi(() => row.IsInstalled = true);
            _modpackInstalledVersions[row.Title] = chosen.VersionNumber;
            await RefreshAsync().ConfigureAwait(false);
            await RunOnUiAsync(async () =>
            {
                var made = Instances.FirstOrDefault(i => string.Equals(i.Id, result.InstanceId, StringComparison.OrdinalIgnoreCase))
                           ?? Instances.FirstOrDefault(i => string.Equals(i.Name, row.Title, StringComparison.OrdinalIgnoreCase));
                if (made != null) Selected = made;
                ModpackInstallStatus = result.SetupFailed
                    ? "installed with warnings - open Instances and run a health check"
                    : $"ready to play · {row.Title} installed as ‘{result.InstanceId}’" + (result.FilesFailed > 0 ? $" ({result.FilesFailed} file(s) missing)" : "");
            }).ConfigureAwait(false);
            if (result.SetupFailed)
            {
                foreach (var note in result.Notes) AppendConsole("WARN", "modpacks: " + note);
                return;
            }
            if (launchAfter)
            {
                ModpackInstallStatus = "launching " + row.Title + "…";
                await LaunchAsync().ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            RunOnUi(() => ModpackInstallStatus = "install cancelled");
        }
        catch (Exception ex)
        {
            AppendConsole("ERROR", "modpacks: " + ex.Message);
            RunOnUi(() => ModpackInstallStatus = "install failed: " + ex.Message);
        }
        finally
        {
            row.IsBusy = false;
            row.BusyLabel = "";
            var owned = _packInstallCts;
            _packInstallCts = null;
            owned?.Dispose();
        }
    }

    public void CancelModpackOperation()
    {
        try { _packSearchCts?.Cancel(); } catch (ObjectDisposedException) { }
        try { _packInstallCts?.Cancel(); } catch (ObjectDisposedException) { }
    }
}
