using System;
using Nova.Core;

namespace Nova.App.ViewModels;

/// <summary>One browsable modpack card on the Modpacks page.</summary>
public sealed class ModpackRowVm : ObservableObject
{
    private bool _isBusy;
    private bool _isInstalled;
    private string? _iconPath;
    private string _busyLabel = "";

    public ModpackHit Model { get; }

    public ModpackRowVm(ModpackHit model) => Model = model;

    public string Title => Model.Title;
    public string Author => Model.Author;
    public string Summary => Model.Description;
    public bool HasSummary => !string.IsNullOrWhiteSpace(Model.Description);
    public string LoadersLabel => Model.LoadersLabel;
    public string SizeHint => Model.DownloadsLabel + " downloads";
    public string GameLabel => Model.LatestGameVersion;
    public bool HasIcon => !string.IsNullOrWhiteSpace(_iconPath);
    public string? IconPath => _iconPath;
    public string Initials => ComputeInitials(Model.Title);

    public bool IsInstalled
    {
        get => _isInstalled;
        set => Set(ref _isInstalled, value, "IsInstalled");
    }

    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            if (Set(ref _isBusy, value, "IsBusy")) Raise("IsIdle");
        }
    }

    public bool IsIdle => !_isBusy;

    public string BusyLabel
    {
        get => _busyLabel;
        set
        {
            if (Set(ref _busyLabel, value, "BusyLabel")) Raise("HasBusyLabel");
        }
    }

    public bool HasBusyLabel => !string.IsNullOrWhiteSpace(_busyLabel);

    public void ApplyIcon(string? iconPath)
    {
        if (string.Equals(_iconPath, iconPath, StringComparison.Ordinal)) return;
        _iconPath = iconPath;
        Raise("IconPath");
        Raise("HasIcon");
    }

    private static string ComputeInitials(string name)
    {
        var words = name.Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return "?";
        return words.Length >= 2
            ? string.Concat(char.ToUpperInvariant(words[0][0]), char.ToUpperInvariant(words[1][0]))
            : char.ToUpperInvariant(words[0][0]).ToString();
    }
}

/// <summary>One selectable pack build (Minecraft version + loader) in the install footer.</summary>
public sealed class ModpackVersionVm : ObservableObject
{
    private bool _isSelected;
    public ModpackVersion Model { get; }
    public string Label { get; }
    public string Detail { get; }

    public ModpackVersionVm(ModpackVersion model)
    {
        Model = model;
        string loader = model.Loaders.Count > 0 ? char.ToUpperInvariant(model.Loaders[0][0]) + model.Loaders[0].Substring(1) : "—";
        Label = (model.GameVersions.Count > 0 ? "MC " + model.GameVersions[0] : "any version") + " · " + loader;
        Detail = model.VersionNumber + " · " + model.SizeLabel;
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value, "IsSelected");
    }
}
