# Iluminación por dispositivo y tarjeta en Inicio — plan de implementación

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Cada dispositivo de OpenRGB puede seguir el ajuste general o tener su propio efecto completo, y el Inicio tiene una tarjeta para cambiar las luces rápido.

**Architecture:** El efecto (modo, color, brillo, velocidad, fuente, tramos, paso suave) pasa a una clase `LightingEffect` en Core. `LightingSettings` guarda el general en sus campos de siempre y los personalizados en `Custom` (clave de dispositivo → efecto). El servicio resuelve el efecto de cada dispositivo y lleva su estado por separado. La UI añade un panel lateral por dispositivo y una tarjeta `lighting` en el Inicio.

**Tech Stack:** C#/.NET 10, WPF, Worker Service, System.Text.Json con source generators, xUnit, GitHub Actions.

**Spec:** `docs/superpowers/specs/2026-12-11-iluminacion-por-dispositivo-design.md`

## Global Constraints

- Un `lighting.json` de la primera entrega (sin `Custom`) se carga igual y se comporta igual.
- Un `ui.json` sin la tarjeta `lighting` la recibe visible al final (`DashboardLayout.Normalize`).
- Textos de la interfaz en español; RPM/MHz sin punto de miles.
- Sin librerías nuevas. Un solo hilo toca OpenRGB (el bucle de `LightingController`).
- 0 avisos de compilación en CI (`TreatWarningsAsErrors` ya activo).

## Review Focus

- Personalizado para un dispositivo que ya no está conectado: se conserva en `Custom` (vuelve si se reconecta) y no rompe nada. Test en Task 1 (`Normalize_conserva_personalizados_de_dispositivos_ausentes`).
- `Custom` con clave vacía o efecto nulo en un JSON editado a mano: `Normalize` lo quita. Test en Task 1.
- Cambiar el modo general desde Inicio o la bandeja no toca los personalizados. Test en Task 1 (`SetGeneral_no_toca_personalizados`).
- Un dispositivo desactivado con personalizado: sigue sin tocarse; el personalizado queda guardado. Cubierto por `IsEnabled` sin cambios en Task 3.
- Dos dispositivos con fuentes distintas (CPU y GPU) en modo Temperatura: cada uno suaviza su propio color. Test en Task 2 (`Frame_por_dispositivo_usa_su_temperatura`).

---

### Task 1: `LightingEffect` y personalizados en Core

**Files:**
- Modify: `src/Aethervents.Core/Lighting/LightingModels.cs`
- Modify: `src/Aethervents.Core/Lighting/LightingEffects.cs`
- Modify: `src/Aethervents.Core/AetherventsJson.cs` (añadir `LightingEffect` y `Dictionary<string, LightingEffect>` a `AetherventsJson` y `SettingsJson` si el generador no los incluye solo)
- Test: `tests/UnitTests/Aethervents.Core.Tests/LightingTests.cs` (nueva clase `LightingCustomTests`)

**Interfaces:**
- Produces:
  - `public sealed class LightingEffect { LightingMode Mode; string Color; int Brightness; int Speed; LightingSource Source; List<TemperatureBand> Bands; bool SmoothBands; void Normalize(); LightingEffect Clone(); }` con los mismos valores por defecto y rangos que hoy tiene `LightingSettings`.
  - En `LightingSettings`: `Dictionary<string, LightingEffect> Custom { get; set; } = new(StringComparer.Ordinal)`; `[JsonIgnore] LightingEffect General` (copia de los campos raíz); `void SetGeneral(LightingEffect effect)`; `LightingEffect EffectFor(string deviceKey)` (personalizado o `General`); `bool IsCustom(string deviceKey)`; `void Customize(string deviceKey)` (crea copia del general si no existe); `void ResetToGeneral(string deviceKey)`.
  - `LightingEffects.ColorAt(LightingEffect effect, double seconds, float? temperature)`; la sobrecarga con `LightingSettings` llama a esta con `settings.General`.
  - `LightingDeviceInfo` añade al final: `bool Custom = false, LightingMode Mode = LightingMode.Static, string? CurrentColor = null`.

- [ ] **Step 1: Escribir las pruebas que fallan**

```csharp
[Fact] public void EffectFor_sin_personalizado_devuelve_el_general()
{ var s = new LightingSettings { Mode = LightingMode.Static, Color = "#FF0000" };
  Assert.Equal(LightingMode.Static, s.EffectFor("Placa|0").Mode); Assert.Equal("#FF0000", s.EffectFor("Placa|0").Color); }

[Fact] public void Customize_copia_el_general_y_luego_es_independiente()
{ var s = new LightingSettings { Mode = LightingMode.Static, Color = "#FF0000" };
  s.Customize("GPU|1"); s.Custom["GPU|1"].Mode = LightingMode.Rainbow;
  Assert.True(s.IsCustom("GPU|1")); Assert.Equal(LightingMode.Rainbow, s.EffectFor("GPU|1").Mode);
  Assert.Equal(LightingMode.Static, s.Mode); }

[Fact] public void SetGeneral_no_toca_personalizados()
{ var s = new LightingSettings(); s.Customize("GPU|1"); s.Custom["GPU|1"].Color = "#00FF00";
  s.SetGeneral(new LightingEffect { Mode = LightingMode.Off });
  Assert.Equal(LightingMode.Off, s.Mode); Assert.Equal("#00FF00", s.EffectFor("GPU|1").Color); }

[Fact] public void ResetToGeneral_quita_el_personalizado()
{ var s = new LightingSettings(); s.Customize("GPU|1"); s.ResetToGeneral("GPU|1"); Assert.False(s.IsCustom("GPU|1")); }

[Fact] public void Normalize_quita_claves_vacias_y_efectos_nulos_y_corrige_rangos()
{ var s = new LightingSettings { Custom = new() { [""] = new LightingEffect(), ["A"] = null!, ["B"] = new LightingEffect { Brightness = 500, Speed = 0 } } };
  s.Normalize(); Assert.Equal(["B"], s.Custom.Keys); Assert.Equal(100, s.Custom["B"].Brightness); Assert.Equal(1, s.Custom["B"].Speed); }

[Fact] public void Normalize_conserva_personalizados_de_dispositivos_ausentes()
{ var s = new LightingSettings(); s.Customize("Desconectado|9"); s.Normalize(); Assert.True(s.IsCustom("Desconectado|9")); }

[Fact] public void Clone_copia_los_personalizados_en_profundidad()
{ var s = new LightingSettings(); s.Customize("A"); var c = s.Clone(); c.Custom["A"].Color = "#123456";
  Assert.NotEqual("#123456", s.Custom["A"].Color); }

[Fact] public void Json_de_la_primera_entrega_sin_Custom_se_carga()
{ var s = JsonSerializer.Deserialize("""{"Enabled":true,"Mode":"Static","Color":"#FF0000"}""", SettingsJson.Default.LightingSettings)!;
  s.Normalize(); Assert.Empty(s.Custom); Assert.Equal(LightingMode.Static, s.EffectFor("X").Mode); }
```

(Ajustar el JSON de la última prueba al formato real de enums de `SettingsJson`: si guarda números, usar `"Mode":1`.)

- [ ] **Step 2: Comprobar que fallan.** Run: `cd /tmp/t && dotnet run` — Expected: error de compilación (`LightingEffect` no existe).

- [ ] **Step 3: Implementar** `LightingEffect` y los miembros de `LightingSettings` listados arriba. `LightingSettings.Normalize` normaliza los campos raíz como ahora y cada efecto de `Custom` con `LightingEffect.Normalize` (que reutiliza `LightingSettings.NormalizeBands`). Mover la normalización de los campos del efecto a `LightingEffect.Normalize` y que la raíz la use vía `General`/`SetGeneral` para no duplicar reglas.

- [ ] **Step 4: Comprobar que pasan.** Run: `cd /tmp/t && dotnet run` — Expected: `0 fallan`. (La prueba de JSON vive en `SettingsTests`/`LightingTests` según dónde esté `SettingsJson` accesible; si el runner local no la compila, la valida CI.)

- [ ] **Step 5: Commit** — `git commit -am "Core: efecto de luz por dispositivo (LightingEffect, Custom, EffectFor)"`

---

### Task 2: Cálculo por dispositivo (Core) y bucle del servicio

**Files:**
- Create: `src/Aethervents.Core/Lighting/LightingFrame.cs`
- Modify: `src/Aethervents.Service/LightingController.cs`
- Test: `tests/UnitTests/Aethervents.Core.Tests/LightingTests.cs` (clase `LightingFrameTests`)

**Interfaces:**
- Consumes: `LightingSettings.EffectFor`, `LightingEffects.ColorAt(LightingEffect, …)`, `LightingEffects.Temperature(source, cpu, gpu)`.
- Produces (Core, puro):
  - `public static class LightingFrame`
  - `static TimeSpan NextDelay(IEnumerable<LightingEffect> active)`: 40 ms si alguno es animado (Respiración/Arcoíris), 150 ms si alguno es Temperatura, si no 1 s; sin efectos, 1 s.
  - `static RgbColor Target(LightingEffect effect, double seconds, float? cpu, float? gpu)`: elige la temperatura con `effect.Source` y llama a `ColorAt`.
  - `static RgbColor Smooth(LightingMode mode, RgbColor? previous, RgbColor target)`: en Temperatura, `previous.Lerp(target, 0.2)` si hay anterior; en el resto, `target`.

- [ ] **Step 1: Pruebas que fallan**

```csharp
[Fact] public void NextDelay_toma_el_mas_exigente()
{ Assert.Equal(TimeSpan.FromMilliseconds(40), LightingFrame.NextDelay([new() { Mode = LightingMode.Static }, new() { Mode = LightingMode.Rainbow }]));
  Assert.Equal(TimeSpan.FromMilliseconds(150), LightingFrame.NextDelay([new() { Mode = LightingMode.Temperature }, new() { Mode = LightingMode.Off }]));
  Assert.Equal(TimeSpan.FromSeconds(1), LightingFrame.NextDelay([])); }

[Fact] public void Frame_por_dispositivo_usa_su_temperatura()
{ var bands = LightingSettings.DefaultBands();
  var placa = new LightingEffect { Mode = LightingMode.Temperature, Source = LightingSource.Cpu, Bands = bands, SmoothBands = false };
  var gpu = new LightingEffect { Mode = LightingMode.Temperature, Source = LightingSource.Gpu, Bands = bands, SmoothBands = false };
  Assert.Equal(RgbColor.Parse("#22C55E", default), LightingFrame.Target(placa, 0, cpu: 40, gpu: 90));
  Assert.Equal(RgbColor.Parse("#EF4444", default), LightingFrame.Target(gpu, 0, cpu: 40, gpu: 90)); }

[Fact] public void Smooth_solo_interpola_en_Temperatura()
{ var a = new RgbColor(0, 0, 0); var b = new RgbColor(100, 100, 100);
  Assert.Equal(b, LightingFrame.Smooth(LightingMode.Static, a, b));
  Assert.Equal(new RgbColor(20, 20, 20), LightingFrame.Smooth(LightingMode.Temperature, a, b));
  Assert.Equal(b, LightingFrame.Smooth(LightingMode.Temperature, null, b)); }
```

(Ajustar el redondeo de `Lerp` si da 20 por otro camino.)

- [ ] **Step 2: Comprobar que fallan** (`cd /tmp/t && dotnet run`, error de compilación).

- [ ] **Step 3: Implementar `LightingFrame`** con las firmas de arriba.

- [ ] **Step 4: Comprobar que pasan** (`0 fallan`).

- [ ] **Step 5: Cambiar `LightingController.StepAsync`** para que, por cada dispositivo activo (`IsEnabled` sin cambios), resuelva `settings.EffectFor(key)`, calcule `LightingFrame.Target` y `LightingFrame.Smooth` con su propio color anterior (`_current` pasa a `Dictionary<int, RgbColor>`), envíe solo si cambió o tocó el reenvío de 10 s, y devuelva `LightingFrame.NextDelay` de los efectos activos. `Publish` rellena en cada `LightingDeviceInfo` `Custom`, `Mode` y `CurrentColor` (hex). `LightingStatus.CurrentColor` sigue siendo el del ajuste general (primer dispositivo que lo sigue, o el calculado sin dispositivo) y `Temperature` la de la fuente general. La clave de publicación (`_lastPublishKey`) incluye los colores por dispositivo redondeados para no publicar a 25 Hz si nada visible cambia más de lo que hoy se publica.

- [ ] **Step 6: Verificación.** Push y CI «Compilación y pruebas» verde, 0 avisos.

- [ ] **Step 7: Commit** — `"Servicio: cada dispositivo con su efecto; estado por dispositivo"`

---

### Task 3: Tarjeta `lighting` en `DashboardLayout`

**Files:**
- Modify: `src/Aethervents.Core/Settings/DashboardLayout.cs`
- Test: `tests/UnitTests/Aethervents.Core.Tests/DashboardLayoutTests.cs`

**Interfaces:**
- Produces: `public const string Lighting = "lighting";` añadido al final de `DefaultOrder`; `Title(Lighting) == "Iluminación"`; `IsLarge(Lighting) == false` (va en la columna derecha con memoria y almacenamiento).

- [ ] **Step 1: Pruebas que fallan**

```csharp
[Fact] public void Normalize_anade_iluminacion_a_un_diseno_antiguo()
{ var l = new DashboardLayout { Cards = [new() { Id = "cpu" }, new() { Id = "gpu" }, new() { Id = "memory" }, new() { Id = "fans" }, new() { Id = "storage" }] };
  l.Normalize(); Assert.Equal("lighting", l.Cards[^1].Id); Assert.True(l.IsVisible("lighting")); }

[Fact] public void Iluminacion_va_en_la_fila_de_abajo()
{ var l = new DashboardLayout(); l.Normalize(); Assert.Contains("lighting", l.VisibleIn(large: false)); Assert.Equal("Iluminación", DashboardLayout.Title("lighting")); }
```

- [ ] **Step 2–4:** fallan → añadir la constante, el título y el orden → pasan (`cd /tmp/t && dotnet run`). Revisar que las pruebas existentes de `Move`/`Reset` sigan pasando con una tarjeta más.

- [ ] **Step 5: Commit** — `"Inicio: tarjeta Iluminación en el diseño"`

---

### Task 4: Pestaña Iluminación con ajuste por dispositivo

**Files:**
- Modify: `src/Aethervents.UI/ViewModels/LightingViewModel.cs`
- Modify: `src/Aethervents.UI/Views/LightingView.xaml` (+ `.xaml.cs` si hace falta)
- Create (si el archivo crece demasiado): `src/Aethervents.UI/ViewModels/LightingEffectEditor.cs`

**Interfaces:**
- Consumes: `LightingSettings.Custom/EffectFor/Customize/ResetToGeneral/SetGeneral`, `LightingDeviceInfo.Custom/Mode/CurrentColor`.
- Produces:
  - `public sealed class LightingEffectEditor : ObservableObject` — todo lo que hoy edita el efecto en `LightingViewModel` (modo, color/HEX/tono, muestras, brillo, velocidad, fuente, tramos `BandRowViewModel`, paso suave, vista previa de tramos), construido con `(LightingEffect effect, Action changed)`. El general y el panel de dispositivo usan una instancia cada uno, con la misma plantilla XAML (`DataTemplate` o `UserControl` `LightingEffectEditorView`).
  - `LightingViewModel(string? openDeviceKey = null)`: si se pasa, abre el panel de ese dispositivo cuando aparece en el estado.
  - En `LightingViewModel`: `LightingDeviceRow? EditingDevice`, `bool IsDrawerOpen`, `bool EditingIsCustom` (setter: `true` → `Customize`, `false` → `ResetToGeneral`), `LightingEffectEditor? DeviceEditor`, `RelayCommand CloseDrawerCommand`.
  - `LightingDeviceRow` añade: `Brush ColorBrush` (de `CurrentColor`), `string ModeText` (`LightingEffects.ModeName`), `string FollowText` («General» / «Propio»), `RelayCommand EditCommand`.

- [ ] **Step 1:** Extraer `LightingEffectEditor` del código actual sin cambiar el comportamiento del general; la tarjeta «Modo» pasa a titularse «General».
- [ ] **Step 2:** Lista de dispositivos: punto de color, nombre, `ModeText · FollowText`, interruptor actual y lápiz.
- [ ] **Step 3:** Panel lateral derecho de 400 px con scrim que cierra (mismo patrón que `FanControlView`): título con el nombre del dispositivo, selector «Igual que el general / Personalizado», y con Personalizado el `LightingEffectEditor` del dispositivo y un botón «Volver al general». Los cambios se guardan con el mismo debounce de 300 ms.
- [ ] **Step 4:** Que la llegada de estado del servicio no pise lo que se está editando (reutilizar `EditHold` de 2 s para el editor del dispositivo).
- [ ] **Step 5: Verificación.** `python3 -c "import xml.dom.minidom,sys; xml.dom.minidom.parse('src/Aethervents.UI/Views/LightingView.xaml')"` sin error; push y CI verde con 0 avisos.
- [ ] **Step 6: Commit** — `"Iluminación: ajuste propio por dispositivo en un panel lateral"`

---

### Task 5: Tarjeta Iluminación en el Inicio y navegación

**Files:**
- Modify: `src/Aethervents.UI/ViewModels/DashboardViewModel.cs`
- Modify: `src/Aethervents.UI/Views/DashboardView.xaml`
- Modify: `src/Aethervents.UI/ViewModels/MainViewModel.cs`
- Modify: `src/Aethervents.UI/Services/TrayIcon.cs` (solo si hoy escribe `Mode` a mano: pasar a `SetGeneral`/campos raíz sin tocar `Custom`)

**Interfaces:**
- Consumes: `LightingClient` (estado y `lighting.set`), `LightingSettings.SetGeneral`, `DashboardLayout.Lighting`, `LightingViewModel(string? openDeviceKey)`.
- Produces:
  - `MainViewModel.Current` (estático, la instancia activa) y `void OpenLighting(string? deviceKey)`: selecciona «Iluminación» creando `new LightingView(new LightingViewModel(deviceKey))`.
  - En `DashboardViewModel`: `bool LightingEnabled` (escribe `Enabled`), `IReadOnlyList<LightingModeChoice> LightingModes` (`record LightingModeChoice(LightingMode Mode, string Name, bool IsActive, RelayCommand Pick)`, con los cinco modos), `ObservableCollection<LightingDeviceLine> LightingDevices` (`record LightingDeviceLine(string Key, string Name, Brush Color, string ModeText, RelayCommand Open)`, solo los activos), `string LightingNote` («2 con ajuste propio», o «OpenRGB no está abierto» sin conexión), `RelayCommand OpenOpenRgbCommand` (usa `OpenRgbLauncher`).

- [ ] **Step 1:** En el bucle de refresco del Inicio, pedir `lighting.status` solo si la tarjeta es visible; rellenar las propiedades.
- [ ] **Step 2:** Plantilla de la tarjeta en la columna derecha, con el mismo mecanismo que memoria y almacenamiento (`SideCards` + plantilla por `Id`): cabecera «Iluminación» con interruptor; botones de modo con el estilo de los de «Modo de los ventiladores» (punto + texto, el activo resaltado); líneas de dispositivo con punto de color, nombre y modo; nota abajo. Sin conexión: la nota y el botón «Abrir OpenRGB» en lugar de modos y líneas.
- [ ] **Step 3:** Pulsar una línea → `MainViewModel.Current.OpenLighting(key)`; pulsar el título → `OpenLighting(null)`.
- [ ] **Step 4:** Comprobar que bandeja e Inicio cambian solo el general (leer el código de `TrayIcon` y ajustar si hace falta).
- [ ] **Step 5: Verificación.** XAML válido con `xml.dom.minidom`; push y CI verde, 0 avisos, todas las pruebas pasan.
- [ ] **Step 6: Commit** — `"Inicio: tarjeta Iluminación con modos rápidos y dispositivos"`

---

### Task 6: Documentación

**Files:** `README.md`, `docs/Architecture/README.md` (sección Iluminación: general + personalizados, `LightingFrame`), `docs/Development/pendientes.md` (marcar hecha la entrada del ajuste por dispositivo), spec (estado: implementado).

- [ ] **Step 1:** Actualizar los cuatro archivos.
- [ ] **Step 2: Commit y push** — `"Docs: iluminación por dispositivo"`; CI verde.
