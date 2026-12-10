namespace Aethervents.Core.Sensors;

/// <summary>Eje vertical con valores «redondos» (múltiplos de 1, 2, 5 o 10) para las gráficas.</summary>
public readonly record struct ChartScale(double Min, double Max, double Step)
{
    /// <summary>Valores donde se dibujan las líneas guía, de abajo arriba.</summary>
    public IEnumerable<double> Ticks()
    {
        int count = (int)Math.Round((Max - Min) / Step);
        for (int i = 0; i <= count; i++)
            yield return Math.Round(Min + i * Step, 6);
    }

    /// <param name="min">Valor más bajo de los datos.</param>
    /// <param name="max">Valor más alto de los datos.</param>
    /// <param name="minSpan">Amplitud mínima: una temperatura estable no debe parecer una montaña.</param>
    /// <param name="nonNegative">Magnitudes que nunca son negativas (RPM, %): el eje no baja de 0.</param>
    /// <param name="targetTicks">Número aproximado de intervalos.</param>
    public static ChartScale Nice(double min, double max, double minSpan, bool nonNegative, int targetTicks = 4)
    {
        if (max < min)
            (min, max) = (max, min);

        double span = Math.Max(minSpan, max - min);
        double mid = (min + max) / 2;
        double lo = mid - span * 0.6;
        double hi = mid + span * 0.6;

        double step = NiceStep((hi - lo) / Math.Max(1, targetTicks));
        double axisMin = Math.Floor(lo / step) * step;
        double axisMax = Math.Ceiling(hi / step) * step;

        if (nonNegative && axisMin < 0)
        {
            axisMin = 0;
            axisMax = Math.Max(axisMax, Math.Ceiling(Math.Max(max, minSpan) * 1.1 / step) * step);
        }
        if (axisMax <= axisMin)
            axisMax = axisMin + step;

        return new ChartScale(axisMin, axisMax, step);
    }

    private static double NiceStep(double rawStep)
    {
        if (rawStep <= 0 || double.IsNaN(rawStep))
            return 1;
        double magnitude = Math.Pow(10, Math.Floor(Math.Log10(rawStep)));
        foreach (double factor in new[] { 1.0, 2.0, 5.0, 10.0 })
            if (factor * magnitude >= rawStep - 1e-9)
                return factor * magnitude;
        return 10 * magnitude;
    }
}
