using Aethervents.Core;
using Aethervents.Core.Json;
using Aethervents.Core.Settings;
using Aethervents.Service;

// Se ejecuta como servicio de Windows cuando lo arranca el sistema,
// y como programa de consola cuando se lanza a mano (útil para desarrollo).
var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddWindowsService(options => options.ServiceName = "Aethervents");

builder.Services.AddSingleton(new JsonSettingsStore<ServiceSettings>(
    AetherventsPaths.ServiceSettingsFile, SettingsJson.Default.ServiceSettings, s => s.Normalize()));
builder.Services.AddSingleton<ServiceState>();
builder.Services.AddSingleton<ProfileController>();
builder.Services.AddSingleton(sp => IpcHandlers.Create(sp.GetRequiredService<ServiceState>(), sp.GetRequiredService<ProfileController>()));
builder.Services.AddHostedService<HardwareMonitor>();
builder.Services.AddHostedService<LightingController>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<ProfileController>());
builder.Services.AddHostedService<PipeServer>();
builder.Services.AddHostedService<MemoryTrimService>();

builder.Build().Run();
