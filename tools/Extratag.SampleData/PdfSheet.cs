using System.Globalization;
using System.Text;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Extratag.SampleData;

/// <summary>Escreve texto em linhas num PDF A4, criando páginas novas quando acaba o espaço.</summary>
/// <remarks>
/// Usa as fontes padrão do PDF (Helvetica), que dispensam embutir arquivo de fonte mas
/// não têm letras acentuadas. Por isso o texto passa por <see cref="Fold"/> antes.
/// </remarks>
internal sealed class PdfSheet : IDisposable
{
    private const double Top = 800;
    private const double Bottom = 60;
    private const double LineHeight = 15;

    private readonly PdfDocumentBuilder _builder = new();
    private readonly PdfDocumentBuilder.AddedFont _regular;
    private readonly PdfDocumentBuilder.AddedFont _bold;
    private PdfPageBuilder _page;
    private double _y = Top;

    public PdfSheet()
    {
        _regular = _builder.AddStandard14Font(Standard14Font.Helvetica);
        _bold = _builder.AddStandard14Font(Standard14Font.HelveticaBold);
        _page = _builder.AddPage(PageSize.A4);
    }

    public PdfSheet Title(string text) => Line([(40, text)], size: 16, bold: true, extraSpace: 6);

    public PdfSheet Text(string text, bool bold = false) => Line([(40, text)], bold: bold);

    public PdfSheet Gap() => Advance(LineHeight / 2);

    /// <summary>Linha com colunas: texto à esquerda nas posições dadas e um ou mais valores alinhados à direita.</summary>
    public PdfSheet Row(IEnumerable<(double X, string Text)> left, IEnumerable<(double Right, string Text)>? right = null, bool bold = false)
    {
        EnsureSpace();
        var font = bold ? _bold : _regular;
        foreach (var (x, text) in left)
            _page.AddText(Fold(text), 9.5, new PdfPoint(x, _y), font);
        foreach (var (rightEdge, text) in right ?? [])
            _page.AddText(Fold(text), 9.5, new PdfPoint(rightEdge - Width(Fold(text), 9.5, font), _y), font);
        return Advance(LineHeight);
    }

    public byte[] Build() => _builder.Build();

    public void Dispose() => _builder.Dispose();

    /// <summary>"Farmácia São João" vira "Farmacia Sao Joao".</summary>
    private static string Fold(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                builder.Append(c);
        }

        return builder.ToString();
    }

    private PdfSheet Line(IEnumerable<(double X, string Text)> parts, double size = 10, bool bold = false, double extraSpace = 0)
    {
        EnsureSpace();
        foreach (var (x, text) in parts)
            _page.AddText(Fold(text), size, new PdfPoint(x, _y), bold ? _bold : _regular);
        return Advance(LineHeight + extraSpace);
    }

    private double Width(string text, double size, PdfDocumentBuilder.AddedFont font)
    {
        var letters = _page.MeasureText(text, size, new PdfPoint(0, 0), font);
        return letters.Count == 0 ? 0 : letters[^1].EndBaseLine.X - letters[0].StartBaseLine.X;
    }

    private void EnsureSpace()
    {
        if (_y >= Bottom)
            return;
        _page = _builder.AddPage(PageSize.A4);
        _y = Top;
    }

    private PdfSheet Advance(double amount)
    {
        _y -= amount;
        return this;
    }
}
