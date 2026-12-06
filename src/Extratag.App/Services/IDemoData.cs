namespace Extratag.App.Services;

/// <summary>PDFs fictícios para experimentar o app sem usar dados de verdade.</summary>
public interface IDemoData
{
    /// <summary>Grava os PDFs numa pasta temporária e devolve os caminhos.</summary>
    IReadOnlyList<string> WriteSamples();
}
