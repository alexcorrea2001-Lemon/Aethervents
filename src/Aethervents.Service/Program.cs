using Aethervents.Core;
using Aethervents.Core.Json;
using Aethervents.Core.Security;
using Aethervents.Core.Settings;
using Aethervents.Service;

// Se ejecuta como servicio de Windows cuando lo arranca el sistema,
// y como programa de consola cuando se lanza a mano (útil para desarrollo).
var builder = Host.CreateApplicationBuilder(args);

// Antes de leer nada: la carpeta de ajustes solo la pueden cambiar SYSTEM y los administradores.
try
{
    ServiceFolderSecurity.Apply(AetherventsPaths.ServiceDataFolder);
}
catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or InvalidOperationException
                               or System.Security.AccessControl.PrivilegeNotHeldException)
{
    // Lanzado a mano sin permisos de administrador (desarrollo): se sigue sin cambiar permisos.
}

builder.Services.AddWindowsService(options => options.ServiceName = "Aethervents");

builder.Services.AddSingleton(new JsonSettingsStore<ServiceSettings>(
    AetherventsPaths.ServiceSettingsFile, SettingsJson.Default.ServiceSettings, s => s.Normalize()));
builder.Services.AddSingleton<ServiceState>();
builder.Services.AddSingleton(sp => IpcHandlers.Create(sp.GetRequiredService<ServiceState>()));
builder.Services.AddHostedService<HardwareMonitor>();
builder.Services.AddHostedService<LightingController>();
builder.Services.AddHostedService<PipeServer>();
builder.Services.AddHostedService<MemoryTrimService>();
builder.Services.AddHostedService<UsageMonitor>();

builder.Build().Run();
