using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using RoundsModLoader.Core;

namespace RoundsModLoader;

/// <summary>One line in the panel: a mark (+, ↑, ×, …), what it is about, and an optional detail.</summary>
public sealed record Line(string Mark, string Text, string Detail, IBrush MarkBrush)
{
    public bool HasDetail => !string.IsNullOrEmpty(Detail);
}

/// <summary>A mod in the game's list.</summary>
public sealed record ModRow(InstalledMod Mod, string Name, string Subtitle);

public partial class MainWindow : Window
{
    static readonly IBrush Green = new SolidColorBrush(Color.Parse("#2E9E5B"));
    static readonly IBrush Blue = new SolidColorBrush(Color.Parse("#3B82F6"));
    static readonly IBrush Red = new SolidColorBrush(Color.Parse("#D64545"));
    static readonly IBrush Orange = new SolidColorBrush(Color.Parse("#D98A00"));
    static readonly IBrush Gray = new SolidColorBrush(Color.Parse("#8A8F98"));

    readonly string[] _startupFiles;
    readonly string? _fixedGamePath; // set by the tests: then settings are neither read nor saved
    readonly Settings _settings;
    readonly bool _mac;
    GameInstall? _game;
    Staging? _staging;
    InstallPlan? _plan;
    List<InstalledMod> _toRemove = new();
    bool _busy;
    Func<Task>? _primary;
    Func<Task>? _secondary;
    IBrush? _dropBorder;

    public MainWindow() : this(Array.Empty<string>()) { }

    /// <param name="mac">The tests set it to see the Mac version of the window on any computer.</param>
    public MainWindow(string[] startupFiles, string? gamePath = null, bool? mac = null)
    {
        _startupFiles = startupFiles;
        _fixedGamePath = gamePath;
        _settings = gamePath == null ? Settings.Load() : new Settings();
        _mac = mac ?? OperatingSystem.IsMacOS();
        InitializeComponent();

        MacBox.IsVisible = _mac;
        MacBox.IsChecked = _settings.ClearMacDownloadMark;
        MacBox.IsCheckedChanged += (_, _) =>
        {
            _settings.ClearMacDownloadMark = MacBox.IsChecked == true;
            if (_fixedGamePath == null) _settings.Save();
        };

        PlayButton.Click += async (_, _) => await Run(PlayAsync);
        ChangeGameButton.Click += async (_, _) => await Run(PickGameAsync);
        ChooseFilesButton.Click += async (_, _) => await Run(ChooseFilesAsync);
        ExportButton.Click += async (_, _) => await Run(ExportAsync);
        RemoveButton.Click += (_, _) => AskRemove();
        PrimaryButton.Click += async (_, _) => { if (_primary != null) await Run(_primary); };
        SecondaryButton.Click += async (_, _) => { if (_secondary != null) await Run(_secondary); };
        RemoveExtrasBox.IsCheckedChanged += async (_, _) => await Run(ReplanAsync);
        IncludeRiskyBox.IsCheckedChanged += async (_, _) => await Run(ReplanAsync);
        InstalledList.SelectionChanged += (_, _) => UpdateListButtons();

        AddHandler(DragDrop.DragEnterEvent, OnDragOver);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, (_, _) => Highlight(false));
        AddHandler(DragDrop.DropEvent, OnDrop);

        Opened += async (_, _) => await StartAsync();
        Closed += (_, _) => DropStaging();
    }

    // ---- Start and the game folder ----

    async Task StartAsync()
    {
        string? problem = null;
        var path = _fixedGamePath ?? _settings.GamePath;
        if (path != null) _game = GameInstall.TryOpen(path, out problem);
        if (_game == null && _fixedGamePath == null) _game = await Task.Run(GameFinder.FindFirst);
        if (_game != null) problem = null;
        ShowGame(problem);
        await RefreshInstalledAsync();
        if (_startupFiles.Length > 0) await Run(() => AddFilesAsync(_startupFiles));
    }

    void ShowGame(string? problem)
    {
        if (_game == null)
        {
            GamePath.Text = "No modded ROUNDS found.";
            GameStatus.Text = problem ?? "Click \"Change game folder…\" and pick the folder with your modded ROUNDS (the one with the BepInEx folder).";
            GameStatus.Foreground = Orange;
            return;
        }
        GamePath.Text = _game.Root;
        if (problem != null) GameStatus.Foreground = Orange;
        else GameStatus.ClearValue(TextBlock.ForegroundProperty); // back to the theme's colour
        GameStatus.Text = problem ?? (_game.Managed != null
            ? "Mods go into BepInEx/plugins in this folder."
            : "Mods go into BepInEx/plugins in this folder. (The game's own code wasn't found, so mods can't be checked before they go in.)");
    }

    async Task PickGameAsync()
    {
        var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Pick the folder with your modded ROUNDS",
            AllowMultiple = false,
        });
        var path = picked.FirstOrDefault()?.TryGetLocalPath();
        if (path == null) return;
        var game = GameInstall.TryOpen(path, out var problem);
        if (game == null)
        {
            ShowMessage("That folder can't be used", new Line("!", problem, path, Orange));
            return;
        }
        DropStaging();
        HidePanel();
        _game = game;
        if (_fixedGamePath == null)
        {
            _settings.GamePath = game.Root;
            _settings.Save();
        }
        ShowGame(null);
        await RefreshInstalledAsync();
    }

    async Task RefreshInstalledAsync()
    {
        if (_game == null)
        {
            InstalledList.ItemsSource = Array.Empty<ModRow>();
            InstalledTitle.Text = "Mods in the game";
            UpdateListButtons();
            return;
        }
        var game = _game;
        var mods = await Task.Run(() => InstalledMods.Scan(game));
        InstalledList.ItemsSource = mods.Select(m => new ModRow(m, m.DisplayName, Subtitle(m))).ToList();
        InstalledTitle.Text = $"Mods in the game ({mods.Count(m => !m.Disabled)} on{(mods.Any(m => m.Disabled) ? $", {mods.Count(m => m.Disabled)} switched off" : "")})";
        UpdateListButtons();
    }

    static string Subtitle(InstalledMod m)
    {
        var parts = new List<string> { m.IsFolder ? m.FolderName : Path.GetFileName(m.Path) };
        if (m.Version.Length > 0) parts.Add(m.Version);
        if (m.Plugins.Count > 1) parts.Add($"{m.Plugins.Count} plugins");
        if (m.Disabled) parts.Add("switched off");
        return string.Join("  ·  ", parts);
    }

    List<InstalledMod> SelectedMods() =>
        InstalledList.SelectedItems?.OfType<ModRow>().Select(r => r.Mod).ToList() ?? new List<InstalledMod>();

    void UpdateListButtons()
    {
        var n = SelectedMods().Count;
        ExportButton.Content = n == 0 ? "Make a zip of all mods…" : $"Make a zip of {n} mod{(n == 1 ? "" : "s")}…";
        RemoveButton.Content = n == 0 ? "Take out…" : $"Take out {n}…";
        RemoveButton.IsEnabled = n > 0 && !_busy;
        ExportButton.IsEnabled = _game != null && !_busy && (InstalledList.ItemCount > 0);
        PlayButton.IsEnabled = _game != null && !_busy;
    }

    // ---- Playing ----

    /// <summary>Starts the game with its mods (Steam's Play button starts it without them), then follows
    /// BepInEx's log until the mods have loaded or something went wrong.</summary>
    async Task PlayAsync()
    {
        if (_game == null) return;
        DropStaging();
        var game = _game;
        var command = GameLauncher.CommandFor(game, _mac, out var problem);
        if (command == null)
        {
            ShowMessage("This ROUNDS can't be started from here", new Line("!", problem, game.Root, Orange));
            return;
        }
        if (Installer.IsGameRunning())
        {
            ShowMessage("ROUNDS is already open", new Line("!", "Quit it first, then click Play again.",
                IsSteamCopy(game) ? "" : "A ROUNDS started from Steam has no mods.", Orange));
            return;
        }

        if (_mac)
        {
            if (MacBox.IsChecked == true)
            {
                await Task.Run(() => MacDownloadMark.Clear(game.Root));
            }
            else if (await Task.Run(() => MacDownloadMark.IsOn(game.Root)))
            {
                ShowPanel(new List<Line>
                {
                    new("!", "macOS would stop the mod loader: this game's files came from a download.",
                        "It would say libdoorstop.dylib “can't be opened”, and ROUNDS would close.", Orange),
                    new("i", "“Let it through and play” ticks “Get past macOS's block” at the top: the download mark comes off this game's files, like “Open Anyway” in System Settings › Privacy & Security would do.", "", Gray),
                }, "Let it through and play", async () => { MacBox.IsChecked = true; await PlayAsync(); },
                "Cancel", CancelAsync, "macOS would block the mods");
                return;
            }
        }

        if (!GameLauncher.IsSteamRunning())
        {
            var started = await Task.Run(GameLauncher.StartSteam);
            ShowPanel(new List<Line>
            {
                started
                    ? new("i", "Steam wasn't running, so it is starting now.", "Online play and your Steam name need it.", Gray)
                    : new("!", "Steam isn't running, and it couldn't be started from here. Start Steam yourself.", "Online play and your Steam name need it.", Orange),
                new("i", "Once Steam has finished logging in, click Play.", "", Gray),
            }, "Play", PlayAsync, "Cancel", CancelAsync, "Steam first");
            return;
        }

        GameLauncher.EnsureSteamAppId(game);
        ShowBusy("Starting ROUNDS…");
        var startedAt = DateTime.UtcNow;
        var running = GameLauncher.Start(command);
        var watch = new LaunchWatch(GameLauncher.LogPath(game), startedAt);
        LaunchOutcome? outcome = null;
        while (outcome == null)
        {
            await Task.Delay(GameLauncher.PollInterval);
            outcome = await Task.Run(() => watch.Check(running(), DateTime.UtcNow - startedAt));
            if (outcome == null && watch.Started)
                PanelTitle.Text = $"Starting ROUNDS… {watch.Loaded} mod plugin{(watch.Loaded == 1 ? "" : "s")} loaded so far";
        }
        ShowLaunch(outcome.Value, watch, game);
    }

    void ShowLaunch(LaunchOutcome outcome, LaunchWatch watch, GameInstall game)
    {
        var log = GameLauncher.LogPath(game);
        Func<Task> showLog = async () => { await Launcher.LaunchFileInfoAsync(new FileInfo(log)); };
        var lines = new List<Line>();
        switch (outcome)
        {
            case LaunchOutcome.Loaded:
                lines.Add(new Line("✓", "ROUNDS is running with its mods.", $"{watch.Loaded} mod plugin{(watch.Loaded == 1 ? "" : "s")} loaded", Green));
                if (!IsSteamCopy(game))
                    lines.Add(new Line("i", "Next time, start it here too: Steam's own Play button starts ROUNDS without mods.", "", Gray));
                ShowPanel(lines, null, null, "OK", CancelAsync, "Have fun!");
                return;

            case LaunchOutcome.LoadedWithProblems:
                lines.Add(new Line("!", "ROUNDS is running, but these mods didn't load:", "", Orange));
                lines.AddRange(watch.Failures.Take(6).Select(f => new Line("×", f, "", Red)));
                if (watch.Failures.Count > 6) lines.Add(new Line("×", $"… and {watch.Failures.Count - 6} more", "", Red));
                lines.Add(new Line("i", "BepInEx's log has the details:", log, Gray));
                ShowPanel(lines, "Show the log", showLog, "OK", CancelAsync, "Some mods didn't load");
                return;

            case LaunchOutcome.TooSlow:
                lines.Add(new Line("!", $"The mods still hadn't finished loading after {LaunchWatch.GiveUpAfter.TotalMinutes:0} minutes ({watch.Loaded} so far).",
                    "ROUNDS may still be starting: have a look at it.", Orange));
                lines.Add(new Line("i", "BepInEx's log shows how far it got:", log, Gray));
                ShowPanel(lines, "Show the log", showLog, "OK", CancelAsync, "Still starting?");
                return;
        }

        lines.Add(outcome == LaunchOutcome.ClosedEarly
            ? new Line("!", "ROUNDS closed before its mods had loaded.", "", Red)
            : new Line("!", "ROUNDS started without its mods: the mod loader didn't start.", "Quit that ROUNDS: it has no mods.", Red));
        if (_mac && MacBox.IsChecked != true)
        {
            lines.Add(new Line("i", "Did macOS say ROUNDS or libdoorstop.dylib “can't be opened”? Then macOS blocked it. Either:", "", Gray));
            lines.Add(new Line("1", "Tick “Get past macOS's block” at the top and click Play again, or", "", Gray));
            lines.Add(new Line("2", "click “Open Privacy & Security”, scroll down, click “Open Anyway”, then click Play again.", "", Gray));
            ShowPanel(lines, "Open Privacy & Security", OpenPrivacySettingsAsync, "OK", CancelAsync, "ROUNDS didn't start with its mods");
            return;
        }
        if (watch.Started)
        {
            lines.Add(new Line("i", "BepInEx's log may say why:", log, Gray));
            ShowPanel(lines, "Show the log", showLog, "OK", CancelAsync, "ROUNDS didn't start with its mods");
        }
        else
        {
            lines.Add(new Line("i", "BepInEx didn't get as far as writing its log. A screenshot of this window helps whoever set up your mods.", game.Root, Gray));
            ShowPanel(lines, null, null, "OK", CancelAsync, "ROUNDS didn't start with its mods");
        }
    }

    /// <summary>Whether this is the Steam copy itself, with BepInEx put straight into it (rather than a
    /// separate "ROUNDS Modded" copy, which Steam's Play button doesn't start).</summary>
    static bool IsSteamCopy(GameInstall game) =>
        game.Root.Contains("steamapps", StringComparison.OrdinalIgnoreCase);

    /// <summary>System Settings at Privacy &amp; Security (System Preferences → Security &amp; Privacy before macOS 13).</summary>
    static async Task OpenPrivacySettingsAsync()
    {
        using var open = System.Diagnostics.Process.Start("/usr/bin/open", new[] { "x-apple.systempreferences:com.apple.preference.security?General" });
        await open.WaitForExitAsync();
    }

    // ---- Dropping and choosing files ----

    void OnDragOver(object? sender, DragEventArgs e)
    {
#pragma warning disable CS0618 // Data/GetFiles: the drag-and-drop API of Avalonia 11
        var files = e.Data.Contains(DataFormats.Files);
#pragma warning restore CS0618
        e.DragEffects = files && !_busy ? DragDropEffects.Copy : DragDropEffects.None;
        Highlight(files && !_busy);
    }

    async void OnDrop(object? sender, DragEventArgs e)
    {
        Highlight(false);
#pragma warning disable CS0618
        var paths = e.Data.GetFiles()?.Select(f => f.TryGetLocalPath()).OfType<string>().ToList() ?? new List<string>();
#pragma warning restore CS0618
        if (paths.Count > 0) await Run(() => AddFilesAsync(paths));
    }

    void Highlight(bool on)
    {
        _dropBorder ??= DropZone.BorderBrush;
        DropZone.BorderBrush = on ? Blue : _dropBorder;
        DropTitle.Text = on ? "Let go to add them" : "Drop mod files here";
    }

    async Task ChooseFilesAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose mod files",
            AllowMultiple = true,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Mod files (.zip, .dll)") { Patterns = new[] { "*.zip", "*.dll" } },
                FilePickerFileTypes.All,
            },
        });
        var paths = files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
        if (paths.Count > 0) await AddFilesAsync(paths);
    }

    /// <summary>Unpacks and checks what was dropped, then shows what would change.</summary>
    public async Task AddFilesAsync(IReadOnlyList<string> paths)
    {
        if (_game == null)
        {
            ShowMessage("First pick your game", new Line("!", "Click \"Change game folder…\" and pick the folder with your modded ROUNDS.", "", Orange));
            return;
        }
        DropStaging();
        ShowBusy(paths.Count == 1 ? $"Looking at {Path.GetFileName(paths[0].TrimEnd('/', '\\'))}…" : $"Looking at {paths.Count} files…");
        var game = _game;
        var (staging, plan) = await Task.Run(() =>
        {
            var s = Importer.Stage(paths);
            try { return (s, Planner.Plan(game, s)); }
            catch { s.Dispose(); throw; }
        });
        _staging = staging;
        _plan = plan;
        ShowPlan(plan);
    }

    async Task ReplanAsync()
    {
        if (_plan == null || _staging == null || _game == null) return;
        var removeExtras = RemoveExtrasBox.IsVisible ? RemoveExtrasBox.IsChecked == true : _plan.RemoveExtras;
        var includeRisky = IncludeRiskyBox.IsVisible ? IncludeRiskyBox.IsChecked == true : _plan.IncludeRisky;
        if (removeExtras == _plan.RemoveExtras && includeRisky == _plan.IncludeRisky) return;
        var (game, staging) = (_game, _staging);
        ShowBusy("Checking again…");
        _plan = await Task.Run(() => Planner.Plan(game, staging, removeExtras, includeRisky));
        ShowPlan(_plan);
    }

    void ShowPlan(InstallPlan plan)
    {
        var lines = new List<Line>();
        foreach (var c in plan.Changes.Where(c => c.Kind == ChangeKind.Add))
            lines.Add(new Line("+", $"Add {c.Mod.DisplayName}{Ver(c.Mod.Version)}", Where(c), Green));
        foreach (var c in plan.Changes.Where(c => c.Kind == ChangeKind.Update))
        {
            var from = c.Old != null && c.Old.Version.Length > 0 && c.Mod.Version.Length > 0 && c.Old.Version != c.Mod.Version
                ? $" from {c.Old.Version} to {c.Mod.Version}" : "";
            lines.Add(new Line("↑", $"Update {c.Mod.DisplayName}{from}", Where(c) + "  ·  the old copy is kept as a backup", Blue));
        }
        foreach (var c in plan.Changes.Where(c => c.Kind == ChangeKind.Risky))
        {
            var what = plan.IncludeRisky
                ? $"{(c.Intended == ChangeKind.Update ? "Update" : "Add")} {c.Mod.DisplayName}{Ver(c.Mod.Version)}, which might not work"
                : $"Leave out {c.Mod.DisplayName}{Ver(c.Mod.Version)}: it might not work";
            lines.Add(new Line("!", what, c.Reason + Details(c), Orange));
        }
        foreach (var c in plan.Changes.Where(c => c.Kind == ChangeKind.Blocked))
            lines.Add(new Line("×", $"Can't add {c.Mod.DisplayName}", c.Reason + Details(c), Red));
        if (plan.ConfigsToAdd.Count > 0)
            lines.Add(new Line("+", $"Add {plan.ConfigsToAdd.Count} mod settings file{(plan.ConfigsToAdd.Count == 1 ? "" : "s")} the game doesn't have yet",
                "Settings your game already has stay as they are.", Green));
        if (plan.RemoveExtras && plan.Extras.Count > 0)
            foreach (var e in plan.Extras)
                lines.Add(new Line("−", $"Take out {e.DisplayName}", "It isn't in what you dropped. Kept as a backup.", Orange));
        var same = plan.Changes.Where(c => c.Kind == ChangeKind.Unchanged).ToList();
        if (same.Count is > 0 and <= 3)
            lines.AddRange(same.Select(c => new Line("=", $"{c.Mod.DisplayName} is already in your game", "", Gray)));
        else if (same.Count > 3)
            lines.Add(new Line("=", $"{same.Count} mods are already in your game, unchanged", "", Gray));
        foreach (var note in plan.Notes)
            lines.Add(new Line("!", note, "", Orange));

        var adds = plan.ToApply.Count();
        var blocked = plan.Changes.Count(c => c.Kind == ChangeKind.Blocked);
        PanelTitle.Text = !plan.HasWork
            ? plan.RiskyCount > 0 ? "Nothing to put in, unless you tick the box below"
            : blocked > 0 ? "Nothing can be added" : "Nothing to add"
            : adds == 0 ? "Ready" : $"Ready to put in {adds} mod{(adds == 1 ? "" : "s")}";

        IncludeRiskyBox.IsVisible = plan.RiskyCount > 0;
        if (IncludeRiskyBox.IsVisible)
        {
            IncludeRiskyText.Text = plan.RiskyCount == 1
                ? "Put the mod that might not work in anyway"
                : $"Put the {plan.RiskyCount} mods that might not work in anyway";
            IncludeRiskyBox.IsChecked = plan.IncludeRisky;
        }
        RemoveExtrasBox.IsVisible = plan.LooksLikeASet && plan.Extras.Count > 0;
        if (RemoveExtrasBox.IsVisible)
        {
            var names = string.Join(", ", plan.Extras.Take(4).Select(e => e.DisplayName)) + (plan.Extras.Count > 4 ? ", …" : "");
            RemoveExtrasText.Text = $"Also take out the {plan.Extras.Count} mod{(plan.Extras.Count == 1 ? "" : "s")} that aren't in this ({names}), so your game has exactly these mods";
            RemoveExtrasBox.IsChecked = plan.RemoveExtras;
        }

        if (plan.HasWork)
            ShowPanel(lines, "Put them in", InstallAsync, "Cancel", CancelAsync);
        else
            ShowPanel(lines, null, null, "OK", CancelAsync);
    }

    static string Ver(string v) => v.Length > 0 ? $" {v}" : "";

    static string Details(PlannedChange c) => c.Details.Count > 0 ? "\n" + string.Join("\n", c.Details.Take(4)) + (c.Details.Count > 4 ? "\n…" : "") : "";

    static string Where(PlannedChange c) =>
        (c.TargetDisabled ? $"plugins-disabled/{c.Mod.FolderName} (switched off, as before)" : $"plugins/{c.Mod.FolderName}")
        + (c.Mod.Source.Length > 0 && !c.Mod.Source.Equals(c.Mod.FolderName, StringComparison.OrdinalIgnoreCase)
           && !c.Mod.Source.Equals(c.Mod.FolderName + ".dll", StringComparison.OrdinalIgnoreCase) ? $"  ·  from {c.Mod.Source}" : "");

    async Task InstallAsync()
    {
        if (_plan == null) return;
        var plan = _plan;
        ShowBusy("Putting the mods in…");
        var result = await Task.Run(() => Installer.Apply(plan));
        if (!result.Ok && result.Lines.FirstOrDefault() == Installer.GameRunningMessage)
        {
            // Nothing changed: the same plan can be tried again once the game is closed.
            ShowPanel(new List<Line> { new("!", Installer.GameRunningMessage, "", Orange) }, "Try again", InstallAsync, "Cancel", CancelAsync, "ROUNDS is open");
            return;
        }
        DropStaging();
        await ShowResultAsync(result, result.Ok ? "Done. Click Play ROUNDS Modded to play with them." : "Nothing was changed");
    }

    async Task CancelAsync()
    {
        DropStaging();
        HidePanel();
        await Task.CompletedTask;
    }

    // ---- Taking mods out, and making a zip to send ----

    void AskRemove()
    {
        if (_busy) return;
        _toRemove = SelectedMods();
        if (_toRemove.Count == 0) return;
        DropStaging();
        var lines = _toRemove.Select(m => new Line("−", m.DisplayName, Subtitle(m), Orange)).ToList();
        lines.Add(new Line("i", "They're moved into BepInEx/mod-loader-backups, not deleted.", "", Gray));
        ShowPanel(lines, $"Take out {_toRemove.Count}", RemoveAsync, "Cancel", CancelAsync,
            $"Take out {_toRemove.Count} mod{(_toRemove.Count == 1 ? "" : "s")}?");
    }

    async Task RemoveAsync()
    {
        if (_game == null || _toRemove.Count == 0) return;
        var (game, mods) = (_game, _toRemove);
        ShowBusy("Taking the mods out…");
        var result = await Task.Run(() => Installer.Remove(game, mods));
        if (!result.Ok && result.Lines.FirstOrDefault() == Installer.GameRunningMessage)
        {
            ShowPanel(new List<Line> { new("!", Installer.GameRunningMessage, "", Orange) }, "Try again", RemoveAsync, "Cancel", CancelAsync, "ROUNDS is open");
            return;
        }
        _toRemove = new List<InstalledMod>();
        await ShowResultAsync(result, result.Ok ? "Done" : "Nothing was changed");
    }

    async Task ExportAsync()
    {
        if (_game == null) return;
        var selected = SelectedMods();
        var all = InstalledList.ItemsSource?.OfType<ModRow>().Select(r => r.Mod).ToList() ?? new List<InstalledMod>();
        var mods = selected.Count > 0 ? selected : all;
        if (mods.Count == 0) return;
        var complete = selected.Count == 0;
        var suggested = complete ? $"ROUNDS mods {DateTime.Now:yyyy-MM-dd}.zip"
            : mods.Count == 1 ? $"{FileUtilName(mods[0].DisplayName)}.zip" : $"ROUNDS mods ({mods.Count}) {DateTime.Now:yyyy-MM-dd}.zip";
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save the zip to send",
            SuggestedFileName = suggested,
            DefaultExtension = "zip",
            ShowOverwritePrompt = true,
            FileTypeChoices = new[] { new FilePickerFileType("Zip") { Patterns = new[] { "*.zip" } } },
        });
        var path = file?.TryGetLocalPath();
        if (path == null) return;
        DropStaging();
        ShowBusy("Making the zip…");
        var game = _game;
        await Task.Run(() => Exporter.Export(game, mods, path, complete));
        var size = new FileInfo(path).Length / (1024.0 * 1024.0);
        var lines = new List<Line>
        {
            new("✓", $"Made {Path.GetFileName(path)} ({size:0.0} MB) with {mods.Count} mod{(mods.Count == 1 ? "" : "s")}", path, Green),
            new("i", "Send it to the other player. They drop it onto ROUNDS Mod Loader, without unzipping it.",
                complete ? "It has all your mods, so their game can be made to match yours exactly." : "", Gray),
        };
        if (size > 10) lines.Add(new Line("i", "It's over 10 MB: Discord (free) won't take it. Share it with a link instead (Google Drive, Dropbox, …).", "", Gray));
        var folder = Path.GetDirectoryName(path)!;
        ShowPanel(lines, "Show the zip", async () => { await Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(folder)); }, "OK", CancelAsync, "Zip ready");
    }

    static string FileUtilName(string name)
    {
        var bad = "<>:\"/\\|?*";
        var clean = new string(name.Where(c => c >= 32 && !bad.Contains(c)).ToArray()).Trim();
        return clean.Length == 0 ? "ROUNDS mod" : clean;
    }

    // ---- The panel ----

    async Task ShowResultAsync(InstallResult result, string title)
    {
        var lines = result.Lines.Select(l => result.Ok ? new Line("✓", l, "", Green) : new Line("!", l, "", Red)).ToList();
        if (result.Ok && lines.Count == 0) lines.Add(new Line("=", "Nothing needed to change.", "", Gray));
        if (result.BackupFolder != null) lines.Add(new Line("i", "What was replaced or taken out is kept here:", result.BackupFolder, Gray));
        ShowPanel(lines, null, null, "OK", CancelAsync, title);
        await RefreshInstalledAsync();
    }

    void ShowMessage(string title, params Line[] lines) => ShowPanel(lines.ToList(), null, null, "OK", CancelAsync, title);

    void ShowBusy(string title)
    {
        Panel.IsVisible = true;
        PanelTitle.Text = title;
        Busy.IsVisible = true;
        PanelLines.ItemsSource = Array.Empty<Line>();
        RemoveExtrasBox.IsVisible = IncludeRiskyBox.IsVisible = false;
        PrimaryButton.IsVisible = SecondaryButton.IsVisible = false;
    }

    void ShowPanel(List<Line> lines, string? primary, Func<Task>? onPrimary, string secondary, Func<Task> onSecondary, string? title = null)
    {
        Panel.IsVisible = true;
        if (title != null)
        {
            PanelTitle.Text = title;
            RemoveExtrasBox.IsVisible = IncludeRiskyBox.IsVisible = false;
        }
        Busy.IsVisible = false;
        PanelLines.ItemsSource = lines;
        PrimaryButton.IsVisible = primary != null;
        PrimaryButton.Content = primary;
        _primary = onPrimary;
        SecondaryButton.IsVisible = true;
        SecondaryButton.Content = secondary;
        _secondary = onSecondary;
    }

    void HidePanel()
    {
        Panel.IsVisible = false;
        _primary = _secondary = null;
    }

    void DropStaging()
    {
        _staging?.Dispose();
        _staging = null;
        _plan = null;
    }

    /// <summary>Runs one thing at a time, with the buttons off meanwhile; any error is shown in the panel.</summary>
    async Task Run(Func<Task> action)
    {
        if (_busy) return;
        _busy = true;
        SetEnabled(false);
        try
        {
            if (ProgramFile.Changed())
            {
                ShowOpenAgain("Nothing was changed in your game.");
                return;
            }
            await action();
        }
        catch (Exception ex)
        {
            DropStaging();
            if (ProgramFile.Changed())
                ShowOpenAgain("Nothing was changed in your game unless it says so above.");
            else
                ShowMessage("Something went wrong", new Line("!", ex.Message, "Nothing was changed in your game unless it says so above.", Red));
        }
        finally
        {
            _busy = false;
            SetEnabled(true);
        }
    }

    /// <summary>The app was moved or replaced while open (see ProgramFile): it can't load its parts any more.</summary>
    void ShowOpenAgain(string nothingChanged) =>
        ShowMessage("Open ROUNDS Mod Loader again",
            new Line("!", "ROUNDS Mod Loader was moved, or replaced by a newer version, while it was open, so it can't do this any more.",
                (_mac ? "Quit it (ROUNDS Mod Loader menu › Quit, or ⌘Q) and open it again from Applications." : "Close it and open it again.")
                + " Then try again. " + nothingChanged, Orange));

    void SetEnabled(bool on)
    {
        ChangeGameButton.IsEnabled = ChooseFilesButton.IsEnabled = PrimaryButton.IsEnabled = SecondaryButton.IsEnabled = on;
        RemoveExtrasBox.IsEnabled = IncludeRiskyBox.IsEnabled = MacBox.IsEnabled = on;
        InstalledList.IsEnabled = on;
        UpdateListButtons();
    }
}
