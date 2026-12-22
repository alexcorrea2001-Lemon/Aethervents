namespace Aethervents.Core.Lighting;

/// <summary>
/// H3: cuándo volver a abrir OpenRGB si se ha cerrado. Un intento por minuto y tres como mucho hasta que conecte:
/// si no arranca o el usuario lo cierra a propósito, no se insiste para siempre.
/// </summary>
public sealed class OpenRgbKeeper
{
    public const int MaxTries = 3;
    private static readonly TimeSpan Wait = TimeSpan.FromMinutes(1);

    private int _tries;
    private DateTimeOffset _lastTry = DateTimeOffset.MinValue;

    public bool ShouldOpen(bool connected, DateTimeOffset now)
    {
        if (connected)
        {
            _tries = 0;
            return false;
        }
        if (_tries >= MaxTries || (_tries > 0 && now - _lastTry < Wait))
            return false;
        _tries++;
        _lastTry = now;
        return true;
    }
}
