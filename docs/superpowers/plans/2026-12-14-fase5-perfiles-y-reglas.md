# Fase 5, primera entrega: perfiles y reglas por juego — plan de implementación

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Perfiles con nombre (modo de ventiladores + luces) y reglas «este juego → este perfil» que el servicio aplica solo y deshace al cerrar el juego.

**Architecture:** Datos y lógica pura en Core (`Aethervents.Core/Profiles`, con pruebas xUnit). Un `ProfileController` en el servicio lee procesos cada 3 s, decide con el motor de Core y aplica por `ServiceState` (cola de ventiladores y ajustes de luces). La UI habla con él por IPC: pestaña Perfiles, tarjeta en Inicio y submenú de la bandeja.

**Tech Stack:** C#/.NET 10, WPF, Worker Service, Named Pipes (JSON por línea), System.Text.Json con generadores (`AetherventsJson`, `SettingsJson`), xUnit.

**Spec:** `docs/superpowers/specs/2026-12-14-fase5-perfiles-y-reglas-design.md`

## Global Constraints

- No hay `dotnet` local: cada tarea se verifica subiendo a `main` y esperando la CI «Compilación y pruebas» (`gh run watch <id> --repo alexcorrea2001-Lemon/Aethervents --exit-status`). Debe quedar en **0 Warning(s), 0 Error(s)** y todas las pruebas en verde. Un commit por tarea.
- XAML se valida antes de subir con `python3 -c "import xml.dom.minidom as m; m.parse('<archivo>')"`.
- Textos de la interfaz y comentarios en español; RPM/MHz sin separador de miles.
- Límites: 20 perfiles, 50 reglas, nombres de 1 a 40 caracteres; siempre al menos un perfil.
- Comprobación de procesos cada 3 s; solo nombres de proceso.
- Las protecciones de ventiladores no se tocan: el perfil solo llama a `FanController.SetActiveCurve`.
- Archivo del servicio: `profiles.json` junto a los demás (`AetherventsPaths`).

## Review Focus

1. Nombre del ejecutable con o sin «.exe» y con mayúsculas distintas («EldenRing.exe» frente al proceso `eldenring`): debe casar. → prueba en Tarea 2.
2. Un juego con varios procesos del mismo nombre (lanzador + juego) o que se cierra y reabre en segundos: cuenta una sola vez y no rompe el orden. → prueba en Tarea 2.
3. Reiniciar el servicio con un juego abierto: al cerrarlo se vuelve a lo de antes de jugar, no a lo del perfil del juego. → prueba en Tarea 2.
4. Borrar un perfil que usan reglas o que está en uso: se borran sus reglas y el perfil en uso pasa al primero; el último perfil no se puede borrar. → prueba en Tarea 1.
5. Desactivar la regla (o borrarla) con el juego abierto: se vuelve a lo de antes. → prueba en Tarea 2.

---

### Task 1: Modelos de perfiles, normalización y JSON

**Files:**
- Create: `src/Aethervents.Core/Profiles/ProfileModels.cs`
- Modify: `src/Aethervents.Core/AetherventsPaths.cs`, `src/Aethervents.Core/Json/*.cs` (registros en `AetherventsJson` y `SettingsJson`)
- Test: `tests/UnitTests/Aethervents.Core.Tests/ProfileTests.cs`

**Interfaces:**
- Produces:
  - `sealed class ProfileFans { string? CurveId }` (null = BIOS).
  - `sealed class Profile { string Id; string Name; ProfileFans? Fans; LightingSettings? Lighting; Profile Clone(); }` (Fans/Lighting null = «no cambiar»).
  - `sealed class GameRule { string Id; string Exe; string Name; string ProfileId; bool Enabled = true; }`.
  - `sealed class ProfileSnapshot { ProfileFans? Fans; LightingSettings? Lighting; }`.
  - `sealed class ProfileData { List<Profile> Profiles; List<GameRule> Rules; string? ManualProfileId; ProfileSnapshot? Restore; string? RuleProfileId; string? RuleName; void Normalize(); ProfileData Clone(); string? DeleteProfile(string id); void DropMissingCurves(IEnumerable<string> curveIds); }`.
  - `static class ProfileLimits { MaxProfiles = 20; MaxRules = 50; MaxName = 40; }`.
  - `static string GameRule.NormalizeExe(string? exe)` → minúsculas, sin ruta, con «.exe» final; `""` si vacío.
  - `AetherventsPaths.ProfilesServiceFile` (`profiles.json` en la carpeta de `FanServiceFile`).
  - `ProfileData` en `SettingsJson`; los tipos IPC de la Tarea 3 en `AetherventsJson`.

- [ ] **Step 1: Write the failing tests** (`ProfileTests.cs`, clase `ProfileDataTests`)

```csharp
[Fact] public void NormalizeExe_quita_ruta_pone_extension_y_minusculas()
{
    Assert.Equal("eldenring.exe", GameRule.NormalizeExe(@"C:\Juegos\Elden Ring\EldenRing.exe"));
    Assert.Equal("cs2.exe", GameRule.NormalizeExe("CS2"));
    Assert.Equal("", GameRule.NormalizeExe("  "));
}
[Fact] public void Normalize_recorta_nombres_limita_cantidades_y_quita_reglas_sin_perfil_o_repetidas()
// 25 perfiles → 20; nombre de 60 caracteres → 40; nombre vacío → "Perfil"; Ids vacíos o repetidos → Id nuevo;
// regla con ProfileId inexistente → fuera; dos reglas con el mismo Exe normalizado → queda la primera; 60 reglas → 50;
// ManualProfileId inexistente → Id del primer perfil; Profiles vacío → se deja vacío (lo rellena el servicio).
[Fact] public void DeleteProfile_borra_sus_reglas_y_mueve_el_manual_al_primero()
// 3 perfiles A,B,C; reglas a B; Manual=B → DeleteProfile("B") == null; sin reglas a B; Manual == "A".
[Fact] public void DeleteProfile_no_deja_borrar_el_ultimo() // Assert.NotNull(DeleteProfile(unico)) y sigue habiendo 1
[Fact] public void DropMissingCurves_deja_en_no_cambiar_la_parte_de_ventiladores()
// Perfil con CurveId "x" y otro con CurveId null (BIOS); curvas existentes ["y"] → el de "x" queda Fans == null; el BIOS sigue con Fans.CurveId == null.
[Fact] public void ProfileData_ida_y_vuelta_por_SettingsJson_conserva_todo()
```

- [ ] **Step 2:** Subir y comprobar que la CI falla al compilar (tipos inexistentes).
- [ ] **Step 3:** Implementar los tipos de **Interfaces** en `ProfileModels.cs` (Ids nuevos con `Guid.NewGuid().ToString("N")[..8]`; `Clone` profundo usando `LightingSettings.Clone`), la ruta y los registros JSON.
- [ ] **Step 4:** Subir; CI en verde, 0 avisos.
- [ ] **Step 5:** Commit «Perfiles: modelos, límites y JSON».

### Task 2: Motor de reglas y transiciones

**Files:**
- Create: `src/Aethervents.Core/Profiles/GameRuleEngine.cs`
- Test: `tests/UnitTests/Aethervents.Core.Tests/ProfileTests.cs` (clase `GameRuleEngineTests`)

**Interfaces:**
- Consumes: `GameRule`, `GameRule.NormalizeExe` (Tarea 1).
- Produces:
  - `sealed class GameRuleEngine { GameRule? Step(IEnumerable<string> processNames, IReadOnlyList<GameRule> rules); }` — `processNames` son `Process.ProcessName` (sin «.exe»); devuelve la regla que manda o null.
  - `readonly record struct RuleTransition(bool TakeSnapshot, string? ApplyProfileId, bool Restore)`.
  - `static RuleTransition GameRuleEngine.Plan(GameRule? before, GameRule? after, bool hasSnapshot)`.

Algoritmo de `Step` (no lo fijan las pruebas por sí solas): normalizar cada nombre con `NormalizeExe` en un conjunto; quitar de la lista de orden los Exe que ya no están abiertos o ya no tienen regla activa; añadir al final, en el orden en que vienen, los Exe abiertos con regla activa que no estaban; devolver la regla activa del último Exe de la lista.

`Plan`: si `before == null && after != null` → `TakeSnapshot = !hasSnapshot`, aplicar `after.ProfileId`; si los dos son no nulos y de distinto Id → aplicar `after.ProfileId`; si `after == null && hasSnapshot` → `Restore = true`; en otro caso nada.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void Casa_sin_importar_mayusculas_ni_extension()
// regla Exe "EldenRing.exe" (normalizada en Normalize) / proceso "eldenring" → Step devuelve esa regla.
[Fact] public void Manda_el_ultimo_juego_que_se_abrio_y_al_cerrarlo_vuelve_el_anterior()
// Step([a]) → A; Step([a,b]) → B; Step([a]) → A; Step([]) → null.
[Fact] public void Varios_procesos_del_mismo_juego_cuentan_una_vez()
// Step([launcher, juego, juego]) con regla a "juego" → regla; luego Step([juego]) sigue igual; Step([]) → null.
[Fact] public void Desactivar_la_regla_con_el_juego_abierto_lo_suelta() // Enabled=false → Step devuelve null.
[Fact] public void Plan_al_abrir_el_primer_juego_toma_foto_y_aplica()   // (null, A, false) → (true, A.ProfileId, false)
[Fact] public void Plan_tras_reiniciar_con_foto_no_la_pisa()            // (null, A, true)  → (false, A.ProfileId, false)
[Fact] public void Plan_al_cambiar_de_juego_aplica_el_nuevo()           // (A, B, true)     → (false, B.ProfileId, false)
[Fact] public void Plan_al_cerrar_el_ultimo_vuelve_a_la_foto()          // (A, null, true)  → (false, null, true)
[Fact] public void Plan_tras_reiniciar_sin_juegos_vuelve_a_la_foto()    // (null, null, true) → (false, null, true)
[Fact] public void Plan_sin_juegos_ni_foto_no_hace_nada()               // (null, null, false) → default
```

- [ ] **Step 2:** Subir; la CI falla al compilar.
- [ ] **Step 3:** Implementar `GameRuleEngine` como arriba.
- [ ] **Step 4:** Subir; CI en verde, 0 avisos.
- [ ] **Step 5:** Commit «Perfiles: motor de reglas por juego».

### Task 3: Servicio — `ProfileController` e IPC

**Files:**
- Create: `src/Aethervents.Service/ProfileController.cs`, `src/Aethervents.Core/Profiles/ProfileIpc.cs`
- Modify: `src/Aethervents.Core/Ipc/IpcProtocol.cs`, `src/Aethervents.Service/IpcHandlers.cs`, `src/Aethervents.Service/Program.cs`, `src/Aethervents.Core/Json/*.cs`
- Test: `tests/UnitTests/Aethervents.Core.Tests/ProfileTests.cs` (clase `ProfileIpcTests`: ida y vuelta por `AetherventsJson` de cada tipo)

**Interfaces:**
- Consumes: Tareas 1 y 2; `ServiceState.GetFanStatus()`, `ServiceState.RunFanCommandAsync(Func<FanController,string?>)`, `FanController.SetActiveCurve(FanActiveCurveRequest)`, `ServiceState.GetLightingSettings()`, `ServiceState.UpdateLightingSettings(LightingSettings)`.
- Produces:
  - Tipos IPC en `ProfileIpc.cs`: `ProfileStatus(Profile[] Profiles, GameRule[] Rules, string? InUseId, string? RuleName, string? Note)`, `ProfileApplyRequest(string Id)`, `ProfileSaveRequest(string? Id, string Name, bool IncludeFans, bool IncludeLighting, bool CaptureNow)`, `ProfileDeleteRequest(string Id)`, `ProfileRulesSetRequest(GameRule[] Rules)`.
  - `IpcMessageTypes`: `ProfilesStatus = "profiles.status"`, `ProfilesApply = "profiles.apply"`, `ProfilesSave = "profiles.save"`, `ProfilesDelete = "profiles.delete"`, `ProfilesRules = "profiles.rules.set"`. Todos responden `ProfileStatus`; errores con `IpcValidationException` en español.
  - `ProfileController : BackgroundService` (singleton, también registrado como hosted): `ProfileStatus GetStatus()`, `Task<ProfileStatus> ApplyAsync(string id)`, `Task<ProfileStatus> SaveAsync(ProfileSaveRequest)`, `ProfileStatus Delete(string id)`, `ProfileStatus SetRules(GameRule[] rules)`. `IpcHandlers.Create(ServiceState, ProfileController)`.

Comportamiento:
- Carga `profiles.json` con `JsonSettingsStore<ProfileData>` y `Normalize`; guarda tras cada cambio. Todo bajo un `Lock`.
- Si no hay perfiles, crea «Normal» capturando lo actual en la primera vuelta en que `GetFanStatus().Available` (si los ventiladores nunca están disponibles, «Normal» queda con `Fans = null`).
- `Capture(includeFans, includeLighting)`: `Fans = new() { CurveId = GetFanStatus().ActiveCurveId }`, `Lighting = GetLightingSettings()`.
- `Apply(Profile/Snapshot)`: antes `DropMissingCurves` con los Id de `GetFanStatus().Curves`; ventiladores con `RunFanCommandAsync(f => f.SetActiveCurve(new(curveId)))` si `Fans != null`; luces con `UpdateLightingSettings` si `Lighting != null`.
- Bucle cada 3 s: `Step(Process.GetProcesses().Select(p => p.ProcessName))`, `Plan(...)`; con `TakeSnapshot` guarda `Restore = Capture(true, true)`; con `ApplyProfileId` aplica y guarda `RuleProfileId`/`RuleName`; con `Restore` aplica la foto y deja `Restore`, `RuleProfileId` y `RuleName` en null. Excepciones del bucle se registran y el bucle sigue.
- `ApplyAsync` manual: aplica y pone `ManualProfileId`; no toca la foto. `InUseId` = `RuleProfileId ?? ManualProfileId`. `Note` = «Perfil puesto por *RuleName*» cuando manda una regla.
- `SaveAsync`: con `Id` null crea (error si ya hay 20); con `CaptureNow` vuelve a capturar; si no, solo renombra.

- [ ] **Step 1:** Pruebas de ida y vuelta JSON de los cinco tipos IPC.
- [ ] **Step 2:** Subir; la CI falla.
- [ ] **Step 3:** Implementar tipos, constantes, controlador, handlers y registro en `Program.cs` (`AddSingleton<ProfileController>()` + `AddHostedService(sp => sp.GetRequiredService<ProfileController>())`).
- [ ] **Step 4:** Subir; CI en verde, 0 avisos.
- [ ] **Step 5:** Commit «Perfiles: servicio y órdenes IPC».

### Task 4: Pestaña «Perfiles»

**Files:**
- Create: `src/Aethervents.UI/Services/ProfilesClient.cs`, `src/Aethervents.UI/ViewModels/ProfilesViewModel.cs`, `src/Aethervents.UI/Views/ProfilesView.xaml`, `src/Aethervents.UI/Views/ProfilesView.xaml.cs`
- Modify: `src/Aethervents.UI/ViewModels/MainViewModel.cs` (cambiar el `PlaceholderView` de «Perfiles» por `new ProfilesView(new ProfilesViewModel())`)

**Interfaces:**
- Consumes: tipos e IPC de la Tarea 3.
- Produces: `ProfilesClient` con `GetStatusAsync()`, `ApplyAsync(id)`, `SaveAsync(ProfileSaveRequest)`, `DeleteAsync(id)`, `SetRulesAsync(GameRule[])`, todas devolviendo `ProfileResult(ProfileStatus? Status, string? Error)` como `LightingClient`. `ProfilesClient.Summary(Profile, FanCurveDef[]?)` → «Ventiladores: Silencio · Luces: Arcoíris» / «no cambia» (lo usan también las Tareas 5).

Pantalla (sondeo cada 2 s con `SensorPoller`, como Iluminación):
- Cabecera «Perfiles» y línea «En uso: *X*» más «· lo puso *RuleName*» cuando aplica.
- Tarjeta **Perfiles**: filas con nombre (editable al pulsar Renombrar), resumen, botones «Usar» (oculto si está en uso, con insignia «EN USO»), «Actualizar con lo de ahora», «Renombrar», «Borrar» (con confirmación en línea: «¿Borrar *X* y sus N reglas?»). Al pie, «+ Guardar lo de ahora como perfil» abre un formulario en línea: nombre, casillas «Ventiladores» y «Luces» (marcadas), Guardar/Cancelar.
- Tarjeta **Reglas por juego**: filas con nombre del juego y su `Exe` en pequeño, desplegable de perfil, interruptor, borrar. «+ Añadir juego» abre un `Popup` con los programas abiertos que tienen ventana (`Process.GetProcesses()` con `MainWindowHandle != 0`, distintos por nombre, ordenados, sin Aethervents) y un botón «Buscar .exe…» (`Microsoft.Win32.OpenFileDialog`, filtro `*.exe`). Cada cambio de reglas manda la lista entera con `SetRulesAsync`.
- Errores del servicio en el aviso rojo, como en Iluminación.

- [ ] **Step 1:** Implementar cliente, vista y modelo; validar el XAML con minidom.
- [ ] **Step 2:** Subir; CI en verde, 0 avisos.
- [ ] **Step 3:** Commit «Perfiles: pestaña con perfiles y reglas por juego».

### Task 5: Inicio y bandeja

**Files:**
- Modify: `src/Aethervents.Core/Settings/DashboardLayout.cs` (`public const string Profile = "profile";`, añadido a la lista de tarjetas y visible por defecto), `tests/UnitTests/Aethervents.Core.Tests/DashboardLayoutTests.cs`, `src/Aethervents.UI/ViewModels/DashboardViewModel.cs`, `src/Aethervents.UI/Views/DashboardView.xaml`, `src/Aethervents.UI/Services/TrayIcon.cs`

**Interfaces:**
- Consumes: `ProfilesClient` (Tarea 4).

- [ ] **Step 1: Prueba:** en `DashboardLayoutTests`, un diseño guardado sin `"profile"` lo recibe visible al normalizar, y uno con `"profile"` oculto lo conserva oculto.
- [ ] **Step 2:** Tarjeta «Perfil» en Inicio (columna lateral, encima de Iluminación): perfil en uso, «lo puso *juego*» si aplica, y un `ComboBox` de perfiles que llama a `ApplyAsync`; el título lleva a la pestaña Perfiles. Submenú «Perfil» en la bandeja con un elemento por perfil (marcado el en uso), al estilo del de luces.
- [ ] **Step 3:** Subir; CI en verde, 0 avisos.
- [ ] **Step 4:** Commit «Perfiles: tarjeta en Inicio y submenú en la bandeja».

### Task 6: Documentación

**Files:**
- Modify: `README.md` (estado: Fase 5, primera entrega), `docs/Architecture/README.md` (sección Perfiles: datos, motor, foto de antes de jugar, IPC), `docs/Development/pendientes.md` (sección «Fase 5» con lo hecho, «sin probar en el equipo», y lo siguiente: reglas por temperatura).

- [ ] **Step 1:** Escribir los tres cambios.
- [ ] **Step 2:** Commit «Fase 5: documentación» y subir.
