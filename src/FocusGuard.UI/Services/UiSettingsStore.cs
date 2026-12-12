using System.IO;
using System.Text.Json;

namespace FocusGuard.UI.Services;

/// <summary>Per-user desktop preferences (the service's machine-wide settings live in its database).</summary>
public sealed record UiSettings
{
    public bool StartMinimized { get; init; }
    public int PomodoroMinutes { get; init; } = 25;
    public long? PomodoroBlockListId { get; init; }

    /// <summary>"ar-SA" or "en-US"; null until the user picks one, which means Arabic.</summary>
    public string? Language { get; init; }

    /// <summary>Light, Dark or System (the default).</summary>
    public FocusGuard.UI.Theme.AppearanceMode Appearance { get; init; } = FocusGuard.UI.Theme.AppearanceMode.System;

    /// <summary>The main window's last restored bounds and maximized state; null until it has been shown once.</summary>
    public FocusGuard.Core.Desktop.WindowPlacement? Window { get; init; }
}

/// <summary>Stores <see cref="UiSettings"/> as JSON in %LocalAppData%\FocusGuard\ui-settings.json.</summary>
public sealed class UiSettingsStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string _path;

    public UiSettingsStore(string? path = null)
    {
        _path = path ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FocusGuard", "ui-settings.json");
        Current = Load();
    }

    public UiSettings Current { get; private set; }

    public void Update(Func<UiSettings, UiSettings> change)
    {
        Current = change(Current);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(Current, Json));
        }
        catch (IOException) { /* preferences are best effort */ }
        catch (UnauthorizedAccessException) { }
    }

    private UiSettings Load()
    {
        try
        {
            return File.Exists(_path) ? JsonSerializer.Deserialize<UiSettings>(File.ReadAllText(_path), Json) ?? new() : new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new();
        }
    }
}
