namespace Extratag.App.Services;

/// <summary>
/// Os PDFs da pasta samples/ vão dentro do executável como recursos embutidos (veja o
/// .csproj). Para importar, o app precisa de arquivos de verdade: por isso são copiados
/// para uma pasta temporária, com os nomes originais, que aparecem como origem na lista.
/// </summary>
public sealed class EmbeddedDemoData : IDemoData
{
    private const string Prefix = "Extratag.Samples.";

    public IReadOnlyList<string> WriteSamples()
    {
        var assembly = typeof(EmbeddedDemoData).Assembly;
        var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "extratag-exemplos")).FullName;
        var paths = new List<string>();
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).Order())
        {
            var path = Path.Combine(directory, name[Prefix.Length..]);
            using (var resource = assembly.GetManifestResourceStream(name)!)
            using (var file = File.Create(path))
                resource.CopyTo(file);
            paths.Add(path);
        }

        return paths;
    }
}
