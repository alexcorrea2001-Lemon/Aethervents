# Fase 5, segunda entrega: reglas por temperatura — plan de implementación

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Reglas «si la temperatura pasa de X °C, usar el perfil P» que el servicio aplica solo, con margen anti-parpadeo, y que mandan sobre las reglas por juego.

**Architecture:** Datos y motor puros en Core (`Aethervents.Core/Profiles`), con pruebas xUnit. El `ProfileController` existente pasa las temperaturas al motor y elige `ganadora = temperatura ?? juego`; el `Plan` y la foto de la entrega anterior se reutilizan con un adaptador `ToActiveRule()`. La UI añade una tarjeta en la pestaña Perfiles.

**Tech Stack:** C#/.NET 10, WPF, Worker Service, Named Pipes (JSON), System.Text.Json con generadores (`AetherventsJson`, `SettingsJson`), xUnit.

**Spec:** `docs/superpowers/specs/2026-12-14-fase5-reglas-por-temperatura-design.md` (y la anterior `2026-12-14-fase5-perfiles-y-reglas-design.md`).

## Global Constraints

- Sin `dotnet` local: cada paso se verifica en la CI «Compilación y pruebas» lanzada a mano en la rama `fase5-temperatura` (`gh workflow run "Compilación y pruebas" --ref fase5-temperatura`, luego `gh run watch`/`gh run view --log`). Debe quedar en **0 Warning(s), 0 Error(s)**. Un commit por paso verde; al terminar, avance rápido a `main`.
- XAML se valida con `python3 -c "import xml.dom.minidom as m; m.parse('<archivo>')"`.
- Textos y comentarios en español.
- Límites: 10 reglas de temperatura; límite de 40 a 100 °C; margen 5 °C; espera 10 s.
- Las protecciones de ventiladores no se tocan (todo pasa por `SetActiveCurve`).
- No cambiar las firmas de `GameRuleEngine.Plan` ni de `ProfileStatus` de forma incompatible (campo nuevo opcional).

## Review Focus

1. Pico de un solo ciclo por encima del límite: no activa la regla. → prueba en Tarea 2.
2. Temperatura oscilando entre `límite-5` y `límite`: una regla activa sigue activa y una inactiva no se activa (sin parpadeo). → prueba en Tarea 2.
3. Sensor sin dato (null) con la regla activa: sigue activa; con la inactiva: no se activa. → prueba en Tarea 2.
4. Regla desactivada o borrada mientras está activa: se suelta en la siguiente vuelta. → prueba en Tarea 2.
5. Borrar un perfil que usan reglas de temperatura: se borran también. → prueba en Tarea 1.

---

### Task 1: Modelo `TemperatureRule` y datos

**Files:**
- Create: `src/Aethervents.Core/Profiles/TemperatureRule.cs`
- Modify: `src/Aethervents.Core/Profiles/ProfileModels.cs` (`ProfileData`), `src/Aethervents.Core/Json/AetherventsJson.cs`
- Test: `tests/UnitTests/Aethervents.Core.Tests/ProfileTests.cs` (clase `TemperatureRuleDataTests`)

**Interfaces:**
- Produces:
  - `static class TemperatureRuleLimits { const int MaxRules = 10; const float MinLimit = 40; const float MaxLimit = 100; const float Hysteresis = 5; const int HoldSeconds = 10; }`.
  - `sealed class TemperatureRule { string Id; LightingSource Source = LightingSource.Max; float LimitC = 80; string ProfileId; bool Enabled = true; TemperatureRule Clone(); string Describe(); GameRule ToActiveRule(); }`.
  - `Describe()`: `Max` → `"temperatura más alta ({LimitC:0} °C)"`, `Cpu` → `"temperatura del procesador ({LimitC:0} °C)"`, `Gpu` → `"temperatura de la gráfica ({LimitC:0} °C)"`.
  - `ToActiveRule()` → `new GameRule { Id = "temp:" + Id, Exe = "", Name = Describe(), ProfileId = ProfileId, Enabled = true }`.
  - `ProfileData.TemperatureRules: List<TemperatureRule>`; `Clone`, `Normalize` y `DeleteProfile` los tratan.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void Describe_dice_la_fuente_y_el_limite()
// Gpu/75 → "temperatura de la gráfica (75 °C)"; Cpu/80 → "temperatura del procesador (80 °C)"; Max/70 → "temperatura más alta (70 °C)".
[Fact] public void ToActiveRule_copia_perfil_y_pone_un_id_propio()
// Id "t1", ProfileId "p", Gpu/75 → Id "temp:t1", ProfileId "p", Name = Describe(), Exe == "".
[Fact] public void Normalize_ajusta_limites_ids_perfiles_y_maximo()
// perfiles ["a"]; reglas: limite 10 → 40; limite 500 → 100; limite NaN → 80; Id vacío o repetido → Id nuevo único;
// ProfileId "no-existe" → regla fuera; 15 reglas válidas → quedan 10; Source fuera de rango ((LightingSource)99) → Max.
[Fact] public void DeleteProfile_borra_tambien_sus_reglas_de_temperatura()
// 2 perfiles a,b; reglas de temperatura a b y a a → DeleteProfile("b") deja solo la de "a".
[Fact] public void Clone_copia_las_reglas_de_temperatura_y_el_json_las_conserva()
// copia profunda (cambiar LimitC en la copia no cambia el original) e ida y vuelta por SettingsJson.Default.ProfileData
// con Source = Gpu, LimitC = 75, Enabled = false.
```

- [ ] **Step 2:** Subir a la rama y comprobar que la CI falla al compilar (tipos inexistentes).
- [ ] **Step 3:** Implementar los tipos de **Interfaces**; `Normalize` limita con `Math.Clamp` (NaN → 80), reutiliza `ProfileLimits.NewId()`; registrar `TemperatureRule` no hace falta en JSON (va dentro de `ProfileData`), pero sí `[JsonSerializable(typeof(TemperatureRule))]` si el generador lo pide.
- [ ] **Step 4:** Subir; CI en verde, 0 avisos.
- [ ] **Step 5:** Commit «Reglas por temperatura: modelo y datos».

### Task 2: Motor `TemperatureRuleEngine`

**Files:**
- Create: `src/Aethervents.Core/Profiles/TemperatureRuleEngine.cs`
- Test: `tests/UnitTests/Aethervents.Core.Tests/ProfileTests.cs` (clase `TemperatureRuleEngineTests`)

**Interfaces:**
- Consumes: `TemperatureRule`, `TemperatureRuleLimits` (Tarea 1); `LightingEffects.Temperature(LightingSource, float? cpu, float? gpu) → float?`.
- Produces: `sealed class TemperatureRuleEngine { TemperatureRule? Step(float? cpu, float? gpu, IReadOnlyList<TemperatureRule> rules, TimeSpan now); }`.

Algoritmo (no lo fijan las pruebas solas): estado por `Id` de regla `(bool Active, TimeSpan? Since)`. Quitar el estado de las reglas que ya no están o están desactivadas. Por regla activa de la lista, con `t = LightingEffects.Temperature(source, cpu, gpu)`: `t` null → sin cambios; `t > LimitC` → si no está activa: `Since ??= now`, y si `now - Since >= HoldSeconds` → activa; `t <= LimitC - Hysteresis` → inactiva y `Since = null`; en otro caso → si no está activa, `Since = null`. Devuelve la activa de mayor `LimitC` (empate: la primera de la lista) o null.

- [ ] **Step 1: Write the failing tests** (reglas con `LimitC = 75`, fuente `Gpu`, tiempos en segundos con `TimeSpan.FromSeconds`)

```csharp
[Fact] public void No_salta_con_un_pico_corto()
// Step(gpu 80 en t=0) → null; Step(gpu 80 en t=5) → null; Step(gpu 60 en t=6) → null; Step(gpu 80 en t=7) → null (el contador se reinició).
[Fact] public void Salta_tras_diez_segundos_seguidos_por_encima()
// gpu 80 en t=0,3,6,9 → null; en t=10 → la regla.
[Fact] public void Con_exactamente_el_limite_no_cuenta_como_por_encima() // gpu 75 durante 30 s → null.
[Fact] public void Una_vez_activa_sigue_activa_hasta_bajar_cinco_grados()
// activa; gpu 74, 71, 70.1 → sigue; gpu 70 → se suelta (null).
[Fact] public void Oscilar_entre_limite_menos_cinco_y_limite_no_hace_parpadear()
// inactiva: gpu 72, 74, 75 durante 60 s → siempre null; activa: gpu 72, 74, 75 → siempre la regla.
[Fact] public void Sin_lectura_mantiene_el_estado()
// inactiva + gpu null → null sin empezar a contar; activa + gpu null → sigue la regla.
[Fact] public void Desactivar_o_quitar_la_regla_la_suelta()
// activa; la misma regla con Enabled=false → null; con la lista vacía → null; luego Enabled=true otra vez → hay que esperar otros 10 s.
[Fact] public void Con_varias_manda_el_limite_mas_alto()
// reglas A(limite 70, perfil pa) y B(limite 85, perfil pb), ambas activas (gpu 90 a los 10 s) → B; gpu 79 → A (B se soltó a ≤ 80).
[Fact] public void La_fuente_Max_y_Cpu_usan_su_lectura()
// Max con cpu 90/gpu 50 → activa tras 10 s; Cpu con cpu 50/gpu 90 → no.
```

- [ ] **Step 2:** Subir; la CI falla al compilar.
- [ ] **Step 3:** Implementar `TemperatureRuleEngine` como arriba.
- [ ] **Step 4:** Subir; CI en verde, 0 avisos.
- [ ] **Step 5:** Commit «Reglas por temperatura: motor con margen y espera».

### Task 3: Servicio e IPC

**Files:**
- Modify: `src/Aethervents.Core/Profiles/ProfileIpc.cs`, `src/Aethervents.Core/Ipc/IpcProtocol.cs`, `src/Aethervents.Core/Json/AetherventsJson.cs`, `src/Aethervents.Service/ProfileController.cs`, `src/Aethervents.Service/IpcHandlers.cs`
- Test: `tests/UnitTests/Aethervents.Core.Tests/ProfileTests.cs` (en `ProfileIpcTests`)

**Interfaces:**
- Consumes: Tareas 1 y 2; `GameRuleEngine.Plan`, `state.GetSnapshot()` + `SensorSummary.From(snapshot)` (como `LightingController.CurrentTemperatures`).
- Produces:
  - `ProfileStatus(..., string? Note, TemperatureRule[]? TemperatureRules = null)`.
  - `ProfileTempRulesSetRequest(TemperatureRule[] Rules)`; `IpcMessageTypes.ProfilesTemp = "profiles.temp.set"` (responde `ProfileStatus`).
  - `ProfileController.SetTemperatureRulesAsync(TemperatureRule[] rules) → Task<ProfileStatus>`.

- [ ] **Step 1: Write the failing tests:** ida y vuelta por `AetherventsJson` de `ProfileStatus` con `TemperatureRules` (Source Gpu, LimitC 75, Enabled false) y de `ProfileTempRulesSetRequest`; `IpcMessageTypes.ProfilesTemp == "profiles.temp.set"`; un `ProfileStatus` creado sin el campo nuevo sigue compilando y tiene `TemperatureRules == null`.
- [ ] **Step 2:** Subir; la CI falla al compilar.
- [ ] **Step 3:** Implementar tipos, constante y registro JSON. En `ProfileController`: un `TemperatureRuleEngine` y, en `TickAsync`, `var (cpu, gpu) = CurrentTemperatures();` `var hot = _tempEngine.Step(cpu, gpu, data.TemperatureRules, _clock.Elapsed)` (un `Stopwatch` iniciado al crear el controlador), `var after = hot?.ToActiveRule() ?? _engine.Step(...)`; el resto (Plan, foto, aplicar, volver) sin cambios. `SetTemperatureRulesAsync` como `SetRulesAsync` (máximo 10 reglas, copia, `Normalize`, guardar). `Publish` incluye `TemperatureRules`; la nota pasa a `$"Perfil puesto por la regla de {RuleName}"`. Handler `ProfilesTemp` en `IpcHandlers`.
- [ ] **Step 4:** Subir; CI en verde, 0 avisos.
- [ ] **Step 5:** Commit «Reglas por temperatura: servicio y orden IPC».

### Task 4: Tarjeta en la pestaña Perfiles y documentación

**Files:**
- Modify: `src/Aethervents.UI/Services/ProfilesClient.cs` (`SetTemperatureRulesAsync(TemperatureRule[])`), `src/Aethervents.UI/ViewModels/ProfilesViewModel.cs`, `src/Aethervents.UI/Views/ProfilesView.xaml`, `README.md`, `docs/Architecture/README.md`, `docs/Development/pendientes.md`

**Interfaces:**
- Consumes: `ProfilesClient`, `ProfileStatus.TemperatureRules`, `ProfileOption` (entrega anterior).
- Produces: `TempRuleRowViewModel` (`Source` con `SourceOptions` Max/Cpu/Gpu, `LimitText` con validación a `TemperatureRuleLimits`, `ProfileId`, `Enabled`, `RemoveCommand`, `ToRule()`); en `ProfilesViewModel`: `TemperatureRules` (colección), `HasTemperatureRules`, `AddTemperatureRuleCommand`, `TemperatureRulesChanged()`.

Pantalla: tarjeta «Reglas por temperatura» debajo de «Reglas por juego», con la explicación «Si algo pasa del límite 10 segundos seguidos, se pone el perfil. Vuelve a lo normal cuando baja 5 °C por debajo. Si además hay un juego con regla, manda el calor.»; cada fila: «Si» + desplegable de fuente (La más alta / Procesador / Tarjeta gráfica) + «pasa de» + cuadro de grados (`UpdateSourceTrigger=LostFocus`, `MaxLength=3`, «°C») + «usar» + desplegable de perfil + interruptor + borrar; «+ Añadir regla de temperatura» (desactivado con 10) crea Max, 80 °C y el primer perfil que no esté en uso (o el primero). Un límite escrito fuera de 40–100 o no numérico se corrige al valor válido más cercano al perder el foco. Misma protección de edición que las reglas por juego (no rehacer la lista mientras se edita). Documentación: README (estado), arquitectura (sección de perfiles: motor de temperatura, margen, prioridad) y pendientes (marcar hecho; queda «comprobar con un juego de verdad»).

- [ ] **Step 1:** Implementar cliente, filas, tarjeta y documentación; validar el XAML con minidom.
- [ ] **Step 2:** Subir; CI en verde, 0 avisos, todas las pruebas.
- [ ] **Step 3:** Commit «Reglas por temperatura: tarjeta en Perfiles y documentación»; avance rápido a `main` y CI de `main` en verde.
