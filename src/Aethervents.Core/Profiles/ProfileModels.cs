using Aethervents.Core.Lighting;

namespace Aethervents.Core.Profiles;

/// <summary>Límites de perfiles y reglas.</summary>
public static class ProfileLimits
{
    public const int MaxProfiles = 20;
    public const int MaxRules = 50;
    public const int MaxName = 40;

    internal static string NewId() => Guid.NewGuid().ToString("N")[..8];

    internal static string CleanName(string? name, string fallback)
    {
        string trimmed = (name ?? "").Trim();
        if (trimmed.Length == 0)
            return fallback;
        return trimmed.Length > MaxName ? trimmed[..MaxName].TrimEnd() : trimmed;
    }
}

/// <summary>Lo que un perfil pone en los ventiladores: el modo general (una curva, o la BIOS si es null).</summary>
public sealed class ProfileFans
{
    public string? CurveId { get; set; }

    public ProfileFans Clone() => new() { CurveId = CurveId };
}

/// <summary>Un perfil con nombre. <see cref="Fans"/> o <see cref="Lighting"/> en null: esa parte no se cambia.</summary>
public sealed class Profile
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public ProfileFans? Fans { get; set; }
    public LightingSettings? Lighting { get; set; }

    public Profile Clone() => new() { Id = Id, Name = Name, Fans = Fans?.Clone(), Lighting = Lighting?.Clone() };
}

/// <summary>«Cuando se abra <see cref="Exe"/>, usar el perfil <see cref="ProfileId"/>».</summary>
public sealed class GameRule
{
    public string Id { get; set; } = "";

    /// <summary>Nombre del ejecutable, sin ruta y en minúsculas («eldenring.exe»).</summary>
    public string Exe { get; set; } = "";

    /// <summary>Nombre que se muestra (por defecto, el del ejecutable sin «.exe»).</summary>
    public string Name { get; set; } = "";

    public string ProfileId { get; set; } = "";
    public bool Enabled { get; set; } = true;

    public GameRule Clone() => new() { Id = Id, Exe = Exe, Name = Name, ProfileId = ProfileId, Enabled = Enabled };

    /// <summary>«C:\Juegos\EldenRing.exe» o «EldenRing» → «eldenring.exe». Vacío si no hay nombre.</summary>
    public static string NormalizeExe(string? exe)
    {
        string name = (exe ?? "").Trim();
        int slash = Math.Max(name.LastIndexOf('\\'), name.LastIndexOf('/'));
        if (slash >= 0)
            name = name[(slash + 1)..];
        name = name.Trim().ToLowerInvariant();
        if (name.Length == 0)
            return "";
        return name.EndsWith(".exe", StringComparison.Ordinal) ? name : name + ".exe";
    }
}

/// <summary>Cómo estaba todo antes de que una regla pusiera su perfil (para volver al cerrar el juego).</summary>
public sealed class ProfileSnapshot
{
    public ProfileFans? Fans { get; set; }
    public LightingSettings? Lighting { get; set; }

    public ProfileSnapshot Clone() => new() { Fans = Fans?.Clone(), Lighting = Lighting?.Clone() };
}

/// <summary>Perfiles, reglas y estado de la automatización (archivo <c>profiles.json</c> del servicio).</summary>
public sealed class ProfileData
{
    public List<Profile> Profiles { get; set; } = [];
    public List<GameRule> Rules { get; set; } = [];
    public List<TemperatureRule> TemperatureRules { get; set; } = [];

    /// <summary>Último perfil elegido a mano.</summary>
    public string? ManualProfileId { get; set; }

    /// <summary>Foto de antes de jugar, mientras una regla manda.</summary>
    public ProfileSnapshot? Restore { get; set; }

    /// <summary>Perfil puesto por una regla y el nombre de su juego (null si no manda ninguna).</summary>
    public string? RuleProfileId { get; set; }
    public string? RuleName { get; set; }

    public ProfileData Clone() => new()
    {
        Profiles = Profiles.Select(p => p.Clone()).ToList(),
        Rules = Rules.Select(r => r.Clone()).ToList(),
        TemperatureRules = TemperatureRules.Select(r => r.Clone()).ToList(),
        ManualProfileId = ManualProfileId,
        Restore = Restore?.Clone(),
        RuleProfileId = RuleProfileId,
        RuleName = RuleName,
    };

    /// <summary>Corrige nombres, Ids, límites y reglas que no apuntan a un perfil.</summary>
    public void Normalize()
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var profiles = new List<Profile>();
        foreach (var p in Profiles ?? [])
        {
            if (p is null || profiles.Count >= ProfileLimits.MaxProfiles)
                continue;
            string id = string.IsNullOrWhiteSpace(p.Id) || ids.Contains(p.Id) ? ProfileLimits.NewId() : p.Id;
            ids.Add(id);
            p.Id = id;
            p.Name = ProfileLimits.CleanName(p.Name, "Perfil");
            p.Lighting?.Normalize();
            profiles.Add(p);
        }
        Profiles = profiles;

        var ruleIds = new HashSet<string>(StringComparer.Ordinal);
        var exes = new HashSet<string>(StringComparer.Ordinal);
        var rules = new List<GameRule>();
        foreach (var r in Rules ?? [])
        {
            if (r is null || rules.Count >= ProfileLimits.MaxRules)
                continue;
            string exe = GameRule.NormalizeExe(r.Exe);
            if (exe.Length == 0 || !ids.Contains(r.ProfileId ?? "") || !exes.Add(exe))
                continue;
            r.Exe = exe;
            r.Id = string.IsNullOrWhiteSpace(r.Id) || ruleIds.Contains(r.Id) ? ProfileLimits.NewId() : r.Id;
            ruleIds.Add(r.Id);
            r.Name = ProfileLimits.CleanName(r.Name, DefaultName(exe));
            rules.Add(r);
        }
        Rules = rules;

        var tempIds = new HashSet<string>(StringComparer.Ordinal);
        var tempRules = new List<TemperatureRule>();
        foreach (var r in TemperatureRules ?? [])
        {
            if (r is null || tempRules.Count >= TemperatureRuleLimits.MaxRules || !ids.Contains(r.ProfileId ?? ""))
                continue;
            r.Id = string.IsNullOrWhiteSpace(r.Id) || tempIds.Contains(r.Id) ? ProfileLimits.NewId() : r.Id;
            tempIds.Add(r.Id);
            r.LimitC = float.IsNaN(r.LimitC) ? 80 : Math.Clamp(r.LimitC, TemperatureRuleLimits.MinLimit, TemperatureRuleLimits.MaxLimit);
            if (!Enum.IsDefined(r.Source))
                r.Source = LightingSource.Max;
            tempRules.Add(r);
        }
        TemperatureRules = tempRules;

        if (ManualProfileId is null || !ids.Contains(ManualProfileId))
            ManualProfileId = Profiles.FirstOrDefault()?.Id;
        if (RuleProfileId is not null && !ids.Contains(RuleProfileId))
            RuleProfileId = null;
        Restore?.Lighting?.Normalize();
    }

    /// <summary>«eldenring.exe» → «Eldenring».</summary>
    public static string DefaultName(string exe)
    {
        string name = exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe[..^4] : exe;
        return name.Length == 0 ? "Juego" : char.ToUpperInvariant(name[0]) + name[1..];
    }

    /// <summary>Borra un perfil y sus reglas. Devuelve el motivo si no se puede.</summary>
    public string? DeleteProfile(string id)
    {
        int index = Profiles.FindIndex(p => p.Id == id);
        if (index < 0)
            return "Ese perfil no existe.";
        if (Profiles.Count <= 1)
            return "Tiene que quedar al menos un perfil.";
        Profiles.RemoveAt(index);
        Rules.RemoveAll(r => r.ProfileId == id);
        TemperatureRules.RemoveAll(r => r.ProfileId == id);
        if (ManualProfileId == id)
            ManualProfileId = Profiles[0].Id;
        if (RuleProfileId == id)
            RuleProfileId = null;
        return null;
    }

    /// <summary>Los perfiles (y la foto) que apuntan a una curva borrada dejan de tocar los ventiladores. BIOS se respeta.</summary>
    public void DropMissingCurves(IEnumerable<string> curveIds)
    {
        var existing = new HashSet<string>(curveIds, StringComparer.Ordinal);
        foreach (var p in Profiles)
            if (p.Fans?.CurveId is { } id && !existing.Contains(id))
                p.Fans = null;
        if (Restore?.Fans?.CurveId is { } restoreId && !existing.Contains(restoreId))
            Restore.Fans = null;
    }
}
