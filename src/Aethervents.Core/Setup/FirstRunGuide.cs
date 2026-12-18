using Aethervents.Core.Fans;
using Aethervents.Core.Lighting;
using Aethervents.Core.Settings;

namespace Aethervents.Core.Setup;

/// <summary>Un ventilador (o un grupo unido) tal como sale en la guía de primeros pasos.</summary>
/// <param name="NameKey">Clave con la que se guarda su nombre (la misma que usa Ventiladores).</param>
/// <param name="MemberNames">Los que están unidos a él y van con su mismo control.</param>
public sealed record FirstRunFan(
    string ControlId, string NameKey, string HardwareName, float? Rpm, bool IsGpu, bool IsPump, string[] MemberNames)
{
    /// <summary>«Identificar» lo pone al 100 %: la bomba está protegida y no se toca.</summary>
    public bool CanIdentify => !IsPump;
}

/// <summary>Opciones de luces de la guía. <see cref="Keep"/> no cambia nada.</summary>
public enum FirstRunLights { Temperature, Static, Breathing, Rainbow, Off, Keep }

/// <summary>
/// Reglas de la guía de primeros pasos: qué ventiladores enseñar, cuáles siguen el modo general y cómo quedan
/// las luces. La guía solo usa órdenes que ya existen (Identificar, nombres, modo general, «Todos a la vez»).
/// </summary>
public static class FirstRunGuide
{
    public static readonly string[] NameSuggestions = ["Frontal", "Trasero", "Superior", "Disipador", "AIO", "Radiador"];

    public static bool ShouldShow(UiSettings ui) => !ui.FirstRunDone;

    /// <summary>Un ventilador por grupo, sin los conectores vacíos, en el orden del servicio.</summary>
    public static IReadOnlyList<FirstRunFan> Fans(FanStatus status)
    {
        var members = MembersOf(status);
        return status.Channels
            .Where(c => c.GroupLeader is null && !FanSlots.IsEmpty(c, members[c.ControlId]))
            .Select(c => new FirstRunFan(c.ControlId, c.FanId ?? c.ControlId, c.Name, c.Rpm, c.IsGpu, c.LockReason is not null,
                members[c.ControlId].Select(m => m.Name).ToArray()))
            .ToList();
    }

    /// <summary>Conectores de la placa sin nada conectado: la guía los nombra y la app los oculta sola.</summary>
    public static IReadOnlyList<string> EmptySlots(FanStatus status)
    {
        var members = MembersOf(status);
        return status.Channels
            .Where(c => c.GroupLeader is null && FanSlots.IsEmpty(c, members[c.ControlId]))
            .Select(c => c.Name)
            .ToList();
    }

    /// <summary>Canales que pasan a seguir el modo general: cada grupo una vez, sin la bomba ni los vacíos.</summary>
    public static IReadOnlyList<string> ChannelsToFollowGeneral(FanStatus status) =>
        Fans(status).Where(f => !f.IsPump).Select(f => f.ControlId).ToList();

    /// <summary>Pone todas las luces en el modo elegido. Devuelve false con <see cref="FirstRunLights.Keep"/> (no cambia nada).</summary>
    public static bool ApplyLights(LightingSettings settings, FirstRunLights choice, string color, LightingSource source)
    {
        LightingMode? mode = choice switch
        {
            FirstRunLights.Temperature => LightingMode.Temperature,
            FirstRunLights.Static => LightingMode.Static,
            FirstRunLights.Breathing => LightingMode.Breathing,
            FirstRunLights.Rainbow => LightingMode.Rainbow,
            FirstRunLights.Off => LightingMode.Off,
            _ => null,
        };
        if (mode is null)
            return false;

        settings.Enabled = true;
        settings.SetAllMode(mode.Value);
        settings.Source = source;
        if (mode is LightingMode.Static or LightingMode.Breathing)
            settings.Color = color;
        foreach (var effect in settings.Custom.Values)
        {
            if (effect is null)
                continue;
            effect.Source = source;
            if (mode is LightingMode.Static or LightingMode.Breathing)
                effect.Color = color;
        }
        return true;
    }

    private static ILookup<string, FanChannelInfo> MembersOf(FanStatus status) =>
        status.Channels.Where(c => c.GroupLeader is not null).ToLookup(c => c.GroupLeader!);
}
