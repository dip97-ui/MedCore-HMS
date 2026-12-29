using System.Globalization;
using System.Text;
using MedCore.Application.Abstractions;

namespace MedCore.Infrastructure.Pdf;

/// <summary>
/// Produces the prescription PDF. Written directly against the PDF format with
/// the standard Helvetica faces: no native dependencies, identical output on
/// Linux and Windows, and every byte is ours to reason about.
/// </summary>
public class PrescriptionPdfGenerator : IPrescriptionPdfGenerator
{
    public byte[] Generate(PrescriptionPdfModel model)
    {
        var pdf = new SimplePdfDocument();

        pdf.Text(model.HospitalName, 18, bold: true);
        if (!string.IsNullOrWhiteSpace(model.HospitalAddress)) pdf.Text(model.HospitalAddress, 9);
        if (!string.IsNullOrWhiteSpace(model.HospitalPhone)) pdf.Text($"Phone: {model.HospitalPhone}", 9);
        pdf.Space(4);
        pdf.Rule();
        pdf.Space(6);

        pdf.Text("PRESCRIPTION", 12, bold: true);
        pdf.Space(2);
        pdf.Text($"Date: {model.IssuedAt.ToOffset(TimeSpan.FromMinutes(330)):dd MMM yyyy, h:mm tt}   |   Ref: {model.PrescriptionId[..8].ToUpperInvariant()}", 9);
        pdf.Space(6);

        pdf.Text($"Patient: {model.PatientName}   MRN: {model.PatientMrn}", 10, bold: true);
        pdf.Text($"Age: {model.PatientAge}   Gender: {model.PatientGender}", 9);
        pdf.Space(4);
        pdf.Text($"Prescribing doctor: {model.DoctorName}", 10);
        pdf.Text($"{model.DoctorQualification}   Reg. No: {model.DoctorLicenseNo}", 9);
        pdf.Space(6);
        pdf.Text("Rx", 14, bold: true);
        pdf.Space(2);

        var index = 1;
        foreach (var line in model.Lines)
        {
            pdf.Text($"{index}. {line.Medicine}  ({line.Form})", 10, bold: true);
            pdf.Text($"   {line.Dosage}   {line.Frequency}   for {line.DurationDays} day(s)   qty {line.Quantity}", 9, indent: 12);
            if (!string.IsNullOrWhiteSpace(line.Instructions))
                pdf.Text($"   Note: {line.Instructions}", 9, indent: 12);
            pdf.Space(3);
            index++;
        }

        if (!string.IsNullOrWhiteSpace(model.Instructions))
        {
            pdf.Space(4);
            pdf.Text("Advice", 10, bold: true);
            pdf.Text(model.Instructions, 9);
        }

        pdf.Space(18);
        pdf.Rule();
        pdf.Text($"Digitally issued by {model.DoctorName}", 9);
        pdf.Text("This prescription is valid only with the issuing hospital's record reference above.", 8);

        return pdf.Build();
    }
}

internal sealed class SimplePdfDocument
{
    private const double PageWidth = 595;
    private const double PageHeight = 842;
    private const double Margin = 48;

    private readonly List<StringBuilder> _pages = [];
    private StringBuilder _current;
    private double _y;

    public SimplePdfDocument()
    {
        _current = new StringBuilder();
        _pages.Add(_current);
        _y = PageHeight - Margin;
    }

    public void NewPage()
    {
        _current = new StringBuilder();
        _pages.Add(_current);
        _y = PageHeight - Margin;
    }

    public void Space(double points)
    {
        _y -= points;
        if (_y < Margin)
        {
            NewPage();
            _y = PageHeight - Margin;
        }
    }

    public void Text(string text, double size = 10, bool bold = false, double indent = 0)
    {
        var font = bold ? "/F2" : "/F1";
        var maxChars = Math.Max(20, (int)((PageWidth - (2 * Margin) - indent) / (size * 0.5)));

        foreach (var line in Wrap(text, maxChars))
        {
            if (_y < Margin + size) NewPage();
            _y -= size + 3;
            var x = Margin + indent;
            var escaped = Escape(line);
            _current.Append(CultureInfo.InvariantCulture, $"BT {font} {size:0.#} Tf 1 0 0 1 {x:0.#} {_y:0.#} Tm ({escaped}) Tj ET\n");
        }
    }

    public void Rule()
    {
        if (_y < Margin + 6) NewPage();
        _current.Append(CultureInfo.InvariantCulture,
            $"0.6 w {Margin:0.#} {_y:0.#} m {PageWidth - Margin:0.#} {_y:0.#} l S\n");
        _y -= 4;
    }

    private static IEnumerable<string> Wrap(string text, int maxChars)
    {
        if (string.IsNullOrEmpty(text))
        {
            yield return string.Empty;
            yield break;
        }

        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var line = new StringBuilder();
        foreach (var word in words)
        {
            if (line.Length > 0 && line.Length + word.Length + 1 > maxChars)
            {
                yield return line.ToString();
                line.Clear();
            }
            if (line.Length > 0) line.Append(' ');
            line.Append(word);
        }
        if (line.Length > 0) yield return line.ToString();
    }

    private static string Escape(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            switch (ch)
            {
                case '(': builder.Append("\\("); break;
                case ')': builder.Append("\\)"); break;
                case '\\': builder.Append("\\\\"); break;
                default:
                    builder.Append(ch is >= ' ' and <= '~' ? ch : '?');
                    break;
            }
        }
        return builder.ToString();
    }

    public byte[] Build()
    {
        var pageObjectNumbers = new List<(int Page, int Content)>();
        var next = 5;
        for (var i = 0; i < _pages.Count; i++)
        {
            pageObjectNumbers.Add((next, next + 1));
            next += 2;
        }

        var kids = string.Join(" ", pageObjectNumbers.Select(p => $"{p.Page} 0 R"));
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [{kids}] /Count {_pages.Count} >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>"
        };

        foreach (var (page, content) in pageObjectNumbers)
        {
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {PageWidth:0} {PageHeight:0}] " +
                        $"/Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {content} 0 R >>");
            objects.Add(string.Empty);
        }

        using var stream = new MemoryStream();
        void Write(string value)
        {
            var bytes = Encoding.Latin1.GetBytes(value);
            stream.Write(bytes, 0, bytes.Length);
        }

        Write("%PDF-1.4\n");
        var offsets = new List<long> { 0 };

        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(stream.Position);
            var number = i + 1;

            if (objects[i].Length == 0)
            {
                var pageIndex = (number - 5) / 2;
                var content = Encoding.Latin1.GetBytes(_pages[pageIndex].ToString());
                Write($"{number} 0 obj\n<< /Length {content.Length} >>\nstream\n");
                stream.Write(content, 0, content.Length);
                Write("\nendstream\nendobj\n");
            }
            else
            {
                Write($"{number} 0 obj\n{objects[i]}\nendobj\n");
            }
        }

        var xrefOffset = stream.Position;
        Write($"xref\n0 {objects.Count + 1}\n");
        Write("0000000000 65535 f \n");
        for (var i = 1; i <= objects.Count; i++)
            Write($"{offsets[i]:D10} 00000 n \n");

        Write($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n");

        return stream.ToArray();
    }
}
