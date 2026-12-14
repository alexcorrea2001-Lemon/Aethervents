using System.Text.Json.Serialization;
using Aethervents.Core.Fans;
using Aethervents.Core.Ipc;
using Aethervents.Core.Lighting;
using Aethervents.Core.Profiles;
using Aethervents.Core.Sensors;
using Aethervents.Core.Settings;

namespace Aethervents.Core.Json;

/// <summary>
/// Serialización JSON generada en compilación: sin reflexión, más rápida y con menos memoria.
/// Formato compacto para los mensajes IPC.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(IpcRequest))]
[JsonSerializable(typeof(IpcResponse))]
[JsonSerializable(typeof(ServiceStatus))]
[JsonSerializable(typeof(ServiceSettings))]
[JsonSerializable(typeof(SensorSnapshot))]
[JsonSerializable(typeof(SensorHistoryRequest))]
[JsonSerializable(typeof(SensorHistory))]
[JsonSerializable(typeof(FanStatus))]
[JsonSerializable(typeof(FanSetRequest))]
[JsonSerializable(typeof(FanIdentifyRequest))]
[JsonSerializable(typeof(FanActiveCurveRequest))]
[JsonSerializable(typeof(FanJoinRequest))]
[JsonSerializable(typeof(FanCurveSaveRequest))]
[JsonSerializable(typeof(FanCurveDeleteRequest))]
[JsonSerializable(typeof(LightingStatus))]
[JsonSerializable(typeof(LightingSetRequest))]
[JsonSerializable(typeof(ProfileStatus))]
[JsonSerializable(typeof(ProfileApplyRequest))]
[JsonSerializable(typeof(ProfileSaveRequest))]
[JsonSerializable(typeof(ProfileDeleteRequest))]
[JsonSerializable(typeof(ProfileRulesSetRequest))]
[JsonSerializable(typeof(ProfileTempRulesSetRequest))]
public sealed partial class AetherventsJson : JsonSerializerContext
{
}

/// <summary>Formato legible para los archivos de ajustes.</summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(UiSettings))]
[JsonSerializable(typeof(ServiceSettings))]
[JsonSerializable(typeof(SensorPreferences))]
[JsonSerializable(typeof(FanServiceData))]
[JsonSerializable(typeof(LightingSettings))]
[JsonSerializable(typeof(ProfileData))]
public sealed partial class SettingsJson : JsonSerializerContext
{
}
