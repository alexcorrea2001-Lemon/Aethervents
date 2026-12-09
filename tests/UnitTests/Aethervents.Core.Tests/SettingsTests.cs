using Aethervents.Core.Json;
using Aethervents.Core.Settings;

namespace Aethervents.Core.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aethervents-tests-" + Guid.NewGuid().ToString("N"));

    private string File(string name) => Path.Combine(_dir, name);

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Load_SinArchivo_DevuelvePredeterminados()
    {
        var store = new JsonSettingsStore<UiSettings>(File("ui.json"), SettingsJson.Default.UiSettings, s => s.Normalize());

        var settings = store.Load();

        Assert.Equal(AppTheme.Dark, settings.Theme);
        Assert.Equal(UiSettings.DefaultAccent, settings.AccentColor);
    }

    [Fact]
    public void Save_y_Load_ConservanLosValores()
    {
        var store = new JsonSettingsStore<UiSettings>(File("ui.json"), SettingsJson.Default.UiSettings, s => s.Normalize());
        var original = new UiSettings
        {
            Theme = AppTheme.Light,
            AccentColor = "#22c3e6",
            StartWithWindows = true,
            CloseBehavior = CloseBehavior.Exit,
        };

        store.Save(original);
        var loaded = store.Load();

        Assert.Equal(AppTheme.Light, loaded.Theme);
        Assert.Equal("#22C3E6", loaded.AccentColor);
        Assert.True(loaded.StartWithWindows);
        Assert.Equal(CloseBehavior.Exit, loaded.CloseBehavior);
        Assert.False(System.IO.File.Exists(File("ui.json.tmp")));
    }

    [Fact]
    public void Load_ArchivoDanado_ApartaElArchivoYDevuelvePredeterminados()
    {
        Directory.CreateDirectory(_dir);
        System.IO.File.WriteAllText(File("ui.json"), "{ esto no es JSON");
        var store = new JsonSettingsStore<UiSettings>(File("ui.json"), SettingsJson.Default.UiSettings, s => s.Normalize());

        var settings = store.Load();

        Assert.Equal(AppTheme.Dark, settings.Theme);
        Assert.NotNull(store.LastCorruptBackup);
        Assert.True(System.IO.File.Exists(store.LastCorruptBackup));
        Assert.False(System.IO.File.Exists(File("ui.json")));
    }

    [Fact]
    public void Save_GuardaEnumeracionesComoTexto()
    {
        var store = new JsonSettingsStore<UiSettings>(File("ui.json"), SettingsJson.Default.UiSettings, s => s.Normalize());

        store.Save(new UiSettings { Theme = AppTheme.Light });

        Assert.Contains("\"Light\"", System.IO.File.ReadAllText(File("ui.json")));
    }

    [Theory]
    [InlineData("#2B8CF0", true)]
    [InlineData("#2b8cf0", true)]
    [InlineData("2B8CF0", false)]
    [InlineData("#2B8CF", false)]
    [InlineData("#GGGGGG", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ColorHex_ValidaFormato(string? value, bool expected) =>
        Assert.Equal(expected, ColorHex.IsValid(value));

    [Fact]
    public void UiSettings_Normalize_CorrigeValoresInvalidos()
    {
        var settings = new UiSettings { AccentColor = "rojo", Language = "fr", Theme = (AppTheme)99 };

        settings.Normalize();

        Assert.Equal(UiSettings.DefaultAccent, settings.AccentColor);
        Assert.Equal("es", settings.Language);
        Assert.Equal(AppTheme.Dark, settings.Theme);
    }

    [Theory]
    [InlineData(100, ServiceSettings.MinSensorIntervalMs)]
    [InlineData(2000, 2000)]
    [InlineData(60000, ServiceSettings.MaxSensorIntervalMs)]
    public void ServiceSettings_Normalize_LimitaElIntervalo(int input, int expected)
    {
        var settings = new ServiceSettings { SensorIntervalMs = input };

        settings.Normalize();

        Assert.Equal(expected, settings.SensorIntervalMs);
    }
}
