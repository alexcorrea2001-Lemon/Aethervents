namespace Aethervents.Core.Sensors;

/// <summary>
/// Recuerda qué sensores y qué rango tenía la gráfica de Monitorización, para que al ir a otra pantalla
/// y volver no se pierda lo que se estaba mirando. Vive mientras la aplicación está abierta.
/// </summary>
public sealed class ChartSelectionMemory
{
    private List<string> _ids = [];

    /// <summary>Si ya se ha recordado algo (aunque sea «ningún sensor»): entonces no vuelven los sensores de serie.</summary>
    public bool HasState { get; private set; }

    public IReadOnlyList<string> Ids => _ids;

    /// <summary>Rango de la gráfica en segundos. De serie, 5 minutos.</summary>
    public int Seconds { get; private set; } = 300;

    public void Remember(IEnumerable<string> ids, int seconds)
    {
        _ids = ids.ToList();
        Seconds = seconds;
        HasState = true;
    }
}
