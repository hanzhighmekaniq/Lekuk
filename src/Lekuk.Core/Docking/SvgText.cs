using System.Xml;
using System.Xml.Linq;

namespace Lekuk.Core.Docking;

/// <summary>Menyaring berkas SVG dari internet: skrip, gambar luar, dan alamat luar dibuang sebelum digambar.</summary>
public static class SvgText
{
    private static readonly string[] Blocked = ["script", "foreignObject", "image", "a", "iframe", "audio", "video"];

    /// <exception cref="XmlException">Bukan SVG yang sah.</exception>
    public static string Clean(string text)
    {
        using var reader = XmlReader.Create(new StringReader(text), new() { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, MaxCharactersInDocument = 4_000_000 });
        var svg = XDocument.Load(reader);
        if (svg.Root?.Name.LocalName != "svg") throw new XmlException("bukan svg");
        // Isi tautan dipertahankan; hanya tautannya yang hilang.
        foreach (var link in svg.Descendants().Where(e => e.Name.LocalName == "a").ToList()) link.ReplaceWith(link.Nodes());
        svg.Descendants().Where(e => Blocked.Contains(e.Name.LocalName) || e.Name.LocalName == "style" && IsOutside(e.Value)).Remove();
        svg.Descendants().Attributes().Where(a =>
            a.Name.LocalName.StartsWith("on", StringComparison.OrdinalIgnoreCase)
            || a.Name.LocalName == "href" && !a.Value.TrimStart().StartsWith('#')
            || a.Name.LocalName != "href" && !a.IsNamespaceDeclaration && IsOutside(a.Value)).Remove();
        return svg.ToString(SaveOptions.DisableFormatting);
    }

    private static bool IsOutside(string value) =>
        value.Contains("@import", StringComparison.OrdinalIgnoreCase) || value.Contains("://", StringComparison.Ordinal)
        || value.Contains("url(", StringComparison.OrdinalIgnoreCase) && !value.Replace(" ", "").Replace("\"", "").Replace("'", "").Contains("url(#", StringComparison.OrdinalIgnoreCase);
}
