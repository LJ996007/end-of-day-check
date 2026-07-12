using System.Text;
using System.Text.Json;
using EndOfDayCheck.Core.Models;

namespace EndOfDayCheck.Core.Services;

public sealed class FileBackedAppRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly ChecklistStateCoordinator _stateCoordinator;
    private readonly string? _bundledHolidayCalendarPath;

    public FileBackedAppRepository(
        AppFileLayout layout,
        ChecklistStateCoordinator stateCoordinator,
        string? bundledHolidayCalendarPath = null)
    {
        Layout = layout ?? throw new ArgumentNullException(nameof(layout));
        _stateCoordinator = stateCoordinator ?? throw new ArgumentNullException(nameof(stateCoordinator));
        _bundledHolidayCalendarPath = bundledHolidayCalendarPath;

        Directory.CreateDirectory(Layout.DataDirectory);
    }

    public AppFileLayout Layout { get; }

    public AppSettings LoadSettings()
    {
        var settings = LoadOrCreate(Layout.SettingsPath, ChecklistStateCoordinator.CreateDefaultSettings);
        if (_stateCoordinator.EnsureTemplateIntegrity(settings))
        {
            SaveSettings(settings);
        }

        return settings;
    }

    public AppState LoadState(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var state = LoadOrCreate(Layout.StatePath, ChecklistStateCoordinator.CreateDefaultState);
        if (_stateCoordinator.SyncStateWithTemplate(settings, state))
        {
            SaveState(state);
        }

        return state;
    }

    public HolidayCalendar LoadHolidayCalendar()
    {
        EnsureHolidayCalendarSeeded();
        return LoadOrCreate(Layout.HolidayCalendarPath, static () => new HolidayCalendar());
    }

    public void SaveSettings(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        SaveAtomic(Layout.SettingsPath, settings);
    }

    public void SaveState(AppState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        SaveAtomic(Layout.StatePath, state);
    }

    private void EnsureHolidayCalendarSeeded()
    {
        if (File.Exists(Layout.HolidayCalendarPath))
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(_bundledHolidayCalendarPath) && File.Exists(_bundledHolidayCalendarPath))
        {
            File.Copy(_bundledHolidayCalendarPath, Layout.HolidayCalendarPath, overwrite: false);
            return;
        }

        SaveAtomic(Layout.HolidayCalendarPath, new HolidayCalendar());
    }

    private static T LoadOrCreate<T>(string path, Func<T> factory) where T : class
    {
        if (!File.Exists(path))
        {
            var created = factory();
            SaveAtomic(path, created);
            return created;
        }

        try
        {
            var json = File.ReadAllText(path, Encoding.UTF8);
            var value = JsonSerializer.Deserialize<T>(json, JsonOptions);
            if (value is not null)
            {
                return value;
            }
        }
        catch (JsonException)
        {
            BackupCorruptFile(path);
        }
        catch (IOException)
        {
            BackupCorruptFile(path);
        }

        var fallback = factory();
        SaveAtomic(path, fallback);
        return fallback;
    }

    private static void SaveAtomic<T>(string path, T value)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = $"{path}.tmp";
        var json = JsonSerializer.Serialize(value, JsonOptions);
        File.WriteAllText(tempPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(tempPath, path, overwrite: true);
    }

    private static void BackupCorruptFile(string path)
    {
        if (!File.Exists(path))
        {
            return;
        }

        var backupPath = $"{path}.corrupt-{DateTime.Now:yyyyMMddHHmmss}";
        File.Move(path, backupPath, overwrite: true);
    }
}
