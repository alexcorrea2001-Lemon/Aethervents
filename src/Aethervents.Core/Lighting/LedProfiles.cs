namespace Aethervents.Core.Lighting;

/// <summary>I6: una combinación de colores por LED de un dispositivo, guardada con nombre.</summary>
public sealed record LedProfile(string Name, string DeviceKey, Dictionary<int, string> Leds);

public sealed partial class LightingSettings
{
    /// <summary>Perfiles que se pueden guardar por dispositivo.</summary>
    public const int MaxLedProfiles = 12;
    public const int MaxProfileName = 30;

    public List<LedProfile> LedProfiles { get; set; } = [];

    public IReadOnlyList<LedProfile> LedProfilesFor(string deviceKey) =>
        LedProfiles.Where(p => p.DeviceKey == deviceKey).ToArray();

    /// <summary>Guarda (o reemplaza, con el mismo nombre) una combinación. Devuelve el motivo si no se puede, o null.</summary>
    public string? SaveLedProfile(string deviceKey, string? name, Dictionary<int, string>? leds)
    {
        string clean = (name ?? "").Trim();
        if (clean.Length is 0 or > MaxProfileName)
            return "Escribe un nombre para guardar estos colores.";
        if (LightingEffect.NormalizeLeds(leds) is not { } colors)
            return "No hay ningún LED pintado.";
        int index = LedProfiles.FindIndex(p => Same(p, deviceKey, clean));
        if (index < 0 && LedProfilesFor(deviceKey).Count >= MaxLedProfiles)
            return $"Como mucho {MaxLedProfiles} combinaciones por dispositivo.";
        var profile = new LedProfile(clean, deviceKey, colors);
        if (index >= 0)
            LedProfiles[index] = profile;
        else
            LedProfiles.Add(profile);
        return null;
    }

    /// <summary>Pone el dispositivo en «Por LED» con los colores guardados.</summary>
    public void LoadLedProfile(string deviceKey, string name)
    {
        if (LedProfiles.FirstOrDefault(p => Same(p, deviceKey, name)) is not { } profile)
            return;
        Customize(deviceKey);
        var effect = Custom[deviceKey];
        effect.Mode = LightingMode.PerLed;
        effect.Leds = new(profile.Leds);
    }

    public void DeleteLedProfile(string deviceKey, string name) => LedProfiles.RemoveAll(p => Same(p, deviceKey, name));

    private static bool Same(LedProfile profile, string deviceKey, string name) =>
        profile.DeviceKey == deviceKey && string.Equals(profile.Name, name, StringComparison.CurrentCultureIgnoreCase);

    private static List<LedProfile> NormalizeProfiles(List<LedProfile>? profiles)
    {
        var clean = new LightingSettings();
        foreach (var p in profiles ?? [])
            if (p is not null && !string.IsNullOrWhiteSpace(p.DeviceKey))
                clean.SaveLedProfile(p.DeviceKey, p.Name, p.Leds);
        return clean.LedProfiles;
    }
}
