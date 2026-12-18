namespace Aethervents.Core.Settings;

/// <summary>
/// Una pantalla empieza con ajustes de fábrica hasta que llegan los del servicio. Si guardara antes, pisaría los
/// de verdad (fallo H5: al abrir Iluminación se perdía el modo propio de cada dispositivo). Hasta
/// <see cref="MarkLoaded"/>, no se guarda nada.
/// </summary>
public sealed class LoadedGate
{
    public bool CanSave { get; private set; }

    public void MarkLoaded() => CanSave = true;
}
