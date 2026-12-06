// Gera os PDFs de demonstração: dotnet run --project tools/Extratag.SampleData -- samples
using Extratag.SampleData;

var outputDirectory = args.Length > 0 ? args[0] : "samples";
Directory.CreateDirectory(outputDirectory);

foreach (var (fileName, content) in SamplePdfFactory.DemoSet())
{
    var path = Path.Combine(outputDirectory, fileName);
    File.WriteAllBytes(path, content);
    Console.WriteLine($"gerado {path} ({content.Length / 1024} KB)");
}
