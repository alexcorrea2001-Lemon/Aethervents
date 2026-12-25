namespace Aethervents.Core.Fans;

/// <summary>Editar una curva con el teclado (C3). Mismos límites que con el ratón. Devuelve siempre una lista nueva.</summary>
public static class CurveKeys
{
    public const float MinTemp = 20, MaxTemp = 100;

    /// <summary>Mueve un punto sin pasar a sus vecinos ni bajar del mínimo.</summary>
    public static List<FanCurvePoint> Move(IReadOnlyList<FanCurvePoint> points, int index, float temp, float duty)
    {
        var list = points.ToList();
        float min = index > 0 ? list[index - 1].Temp + 1 : MinTemp;
        float max = index < list.Count - 1 ? list[index + 1].Temp - 1 : MaxTemp;
        var point = list[index];
        list[index] = new(
            temp == 0 ? point.Temp : Math.Clamp(point.Temp + temp, min, Math.Max(min, max)),
            duty == 0 ? point.Duty : Math.Clamp(point.Duty + duty, FanLimits.MinDuty, FanLimits.MaxDuty));
        return list;
    }

    /// <summary>Añade un punto a medio camino del siguiente (o del anterior, en el último). Devuelve también cuál es.</summary>
    public static (List<FanCurvePoint> Points, int Index) Add(IReadOnlyList<FanCurvePoint> points, int index)
    {
        var list = points.ToList();
        int left = index < list.Count - 1 ? index : index - 1;
        if (list.Count >= FanCurves.MaxPoints || left < 0)
            return (list, index);
        float temp = MathF.Round((list[left].Temp + list[left + 1].Temp) / 2);
        if (temp <= list[left].Temp || temp >= list[left + 1].Temp)
            return (list, index);
        list.Insert(left + 1, new(temp, MathF.Round((list[left].Duty + list[left + 1].Duty) / 2)));
        return (list, left + 1);
    }

    public static List<FanCurvePoint> Remove(IReadOnlyList<FanCurvePoint> points, int index)
    {
        var list = points.ToList();
        if (list.Count > FanCurves.MinPoints)
            list.RemoveAt(index);
        return list;
    }
}
