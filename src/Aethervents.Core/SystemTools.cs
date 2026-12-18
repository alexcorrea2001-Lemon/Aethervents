namespace Aethervents.Core;

/// <summary>Programas de Windows siempre con ruta completa, para que nunca se ejecute uno con el mismo nombre de otra carpeta.</summary>
public static class SystemTools
{
    public static string PathOf(string exe) => Path.Combine(Environment.SystemDirectory, exe);
}
