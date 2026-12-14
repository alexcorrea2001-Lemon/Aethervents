namespace Aethervents.Core.Profiles;

/// <summary>Perfiles, reglas y cuál está en uso (respuesta de todas las órdenes de perfiles).</summary>
/// <param name="InUseId">Perfil en uso: el de la regla que manda o, si no, el último elegido a mano.</param>
/// <param name="RuleName">Juego cuya regla puso el perfil en uso, o null.</param>
/// <param name="TemperatureRules">Reglas por temperatura (null si el servicio no las manda).</param>
public sealed record ProfileStatus(Profile[] Profiles, GameRule[] Rules, string? InUseId, string? RuleName, string? Note,
    TemperatureRule[]? TemperatureRules = null);

public sealed record ProfileApplyRequest(string Id);

/// <summary>Crea un perfil (<paramref name="Id"/> null) o cambia uno: nombre y, con <paramref name="CaptureNow"/>, lo de ahora.</summary>
public sealed record ProfileSaveRequest(string? Id, string Name, bool IncludeFans, bool IncludeLighting, bool CaptureNow);

public sealed record ProfileDeleteRequest(string Id);

/// <summary>Lista completa de reglas por temperatura.</summary>
public sealed record ProfileTempRulesSetRequest(TemperatureRule[] Rules);

/// <summary>Lista completa de reglas por juego.</summary>
public sealed record ProfileRulesSetRequest(GameRule[] Rules);
