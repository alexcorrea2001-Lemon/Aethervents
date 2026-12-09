using System.Text;

namespace Aethervents.Core.Ipc;

/// <summary>
/// Lee y escribe mensajes delimitados por salto de línea sobre un flujo, con límite de tamaño.
/// El JSON compacto nunca contiene saltos de línea literales, así que sirven de separador.
/// </summary>
public sealed class IpcChannel
{
    private static readonly byte[] NewLine = "\n"u8.ToArray();

    private readonly Stream _stream;
    private readonly int _maxMessageBytes;
    private readonly byte[] _buffer = new byte[4096];
    private int _start;
    private int _end;

    public IpcChannel(Stream stream, int maxMessageBytes = IpcProtocol.MaxMessageBytes)
    {
        _stream = stream;
        _maxMessageBytes = maxMessageBytes;
    }

    /// <summary>Devuelve el siguiente mensaje, o null si el otro extremo cerró la conexión limpiamente.</summary>
    public async Task<string?> ReadMessageAsync(CancellationToken cancellationToken = default)
    {
        using var message = new MemoryStream();
        while (true)
        {
            if (_start == _end)
            {
                _start = 0;
                _end = await _stream.ReadAsync(_buffer, cancellationToken).ConfigureAwait(false);
                if (_end == 0)
                {
                    if (message.Length == 0)
                        return null;
                    throw new IpcException("La conexión se cerró a mitad de un mensaje.");
                }
            }

            int newLine = Array.IndexOf(_buffer, (byte)'\n', _start, _end - _start);
            int take = (newLine >= 0 ? newLine : _end) - _start;
            if (message.Length + take > _maxMessageBytes)
                throw new IpcException("El mensaje supera el tamaño máximo permitido.");

            message.Write(_buffer, _start, take);

            if (newLine >= 0)
            {
                _start = newLine + 1;
                return Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
            }

            _start = _end;
        }
    }

    public async Task WriteMessageAsync(string message, CancellationToken cancellationToken = default)
    {
        if (message.Contains('\n'))
            throw new IpcException("Un mensaje no puede contener saltos de línea.");

        var bytes = Encoding.UTF8.GetBytes(message);
        if (bytes.Length > _maxMessageBytes)
            throw new IpcException("El mensaje supera el tamaño máximo permitido.");

        await _stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        await _stream.WriteAsync(NewLine, cancellationToken).ConfigureAwait(false);
        await _stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }
}
