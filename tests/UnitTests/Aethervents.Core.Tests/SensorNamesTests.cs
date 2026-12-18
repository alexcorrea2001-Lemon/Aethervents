using Aethervents.Core.Sensors;

namespace Aethervents.Core.Tests;

public class SensorNamesTests
{
    [Theory]
    [InlineData("Core Average", SensorKind.Temperature, "Media de núcleos")]
    [InlineData("Core Max", SensorKind.Temperature, "Núcleo más caliente")]
    [InlineData("CPU Package", SensorKind.Temperature, "Encapsulado del procesador")]
    [InlineData("GPU Hot Spot", SensorKind.Temperature, "Punto más caliente de la GPU")]
    [InlineData("GPU Core", SensorKind.Temperature, "Núcleo de la GPU")]
    [InlineData("Memory Available", SensorKind.Data, "Memoria libre")]
    [InlineData("Memory Used", SensorKind.Data, "Memoria usada")]
    [InlineData("Memory", SensorKind.Load, "Uso de memoria")]
    [InlineData("Composite Temperature", SensorKind.Temperature, "Temperatura general")]
    [InlineData("CMOS Battery", SensorKind.Voltage, "Pila de la BIOS")]
    [InlineData("CPU Total", SensorKind.Load, "Uso total")]
    [InlineData("Bus Speed", SensorKind.Clock, "Velocidad del bus")]
    [InlineData("Used Space", SensorKind.Load, "Espacio usado")]
    public void Traduce_los_nombres_comunes(string name, SensorKind kind, string expected)
    {
        Assert.Equal(expected, SensorNames.Spanish(name, kind));
    }

    [Theory]
    [InlineData("P-Core #3", SensorKind.Temperature, "Núcleo P #3")]
    [InlineData("E-Core #1", SensorKind.Clock, "Núcleo E #1")]
    [InlineData("Temperature #6", SensorKind.Temperature, "Temperatura #6")]
    [InlineData("CPU Core #2 Thread #1", SensorKind.Load, "Núcleo #2, hilo #1")]
    [InlineData("CPU Core #4", SensorKind.Load, "Núcleo #4")]
    [InlineData("D3D 3D", SensorKind.Load, "3D (Direct3D)")]
    [InlineData("D3D Video Decode", SensorKind.Load, "Decodificar vídeo (Direct3D)")]
    [InlineData("Core #1 Distance to TjMax", SensorKind.Temperature, "Margen hasta TjMax · Núcleo #1")]
    public void Traduce_los_que_llevan_numero(string name, SensorKind kind, string expected)
    {
        Assert.Equal(expected, SensorNames.Spanish(name, kind));
    }

    [Theory]
    [InlineData("AVCC", SensorKind.Voltage)]
    [InlineData("+3.3V", SensorKind.Voltage)]
    [InlineData("Algo nuevo", SensorKind.Other)]
    public void Lo_desconocido_se_queda_igual(string name, SensorKind kind)
    {
        Assert.Equal(name, SensorNames.Spanish(name, kind));
    }

    [Theory]
    [InlineData("GPU Fan 1", SensorKind.Fan)]
    [InlineData("Fan #6", SensorKind.Control)]
    public void Los_ventiladores_conservan_su_nombre(string name, SensorKind kind)
    {
        // «Fan #6» es el nombre del conector en la placa y el que sale en Ventiladores: no se traduce.
        Assert.Equal(name, SensorNames.Spanish(name, kind));
    }

    [Fact]
    public void El_nombre_por_defecto_sale_en_espanol_y_el_del_usuario_manda()
    {
        var prefs = new SensorPreferences();
        Assert.Equal("Núcleo más caliente", prefs.DisplayName("cpu/temp/1", "Core Max", SensorKind.Temperature));

        prefs.SetName("cpu/temp/1", "El más caliente");
        Assert.Equal("El más caliente", prefs.DisplayName("cpu/temp/1", "Core Max", SensorKind.Temperature));
    }

    [Theory]
    [InlineData("Virtual Memory", "Memoria virtual")]
    [InlineData("Total Memory", "Memoria total")]
    [InlineData("Generic Memory", "Memoria")]
    [InlineData("NVIDIA GeForce RTX 3070", "NVIDIA GeForce RTX 3070")]
    public void Traduce_los_nombres_de_componentes_genericos(string name, string expected)
    {
        Assert.Equal(expected, SensorNames.Hardware(name));
    }
}
