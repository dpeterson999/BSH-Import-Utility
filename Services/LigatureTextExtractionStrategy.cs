using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using System;
using System.Collections.Generic;
using System.Text;

#nullable enable

namespace BSH_Import_Utility.Services
{
    /// <summary>
    /// iText's simple text extraction, with the letters of the form font's ligatures put back.
    ///
    /// Picklists made by the storehouse system since December 2026 (IronPdf) set the font's "fi", "fl",
    /// "ff", "ffi", "ffl" and "Th" ligature glyphs to translate to U+0000, so plain extraction reads
    /// "White flour 5 lb" as "White \0our 5 lb" and "24 fl oz" as "24 \0 oz". The same order printed from
    /// Chrome maps the same glyphs correctly. The font keeps its own glyph numbers in both, so a glyph's
    /// number tells which ligature it is: 0x76-0x78 are confirmed by Chrome's PDFs, and the others by the
    /// words they appear in on the 17 Dec 2026 picklist ("Tiffany", "Hatfield", "The phone number").
    /// </summary>
    public sealed class LigatureTextExtractionStrategy : ITextExtractionStrategy
    {
        /// <summary>The order form's font family, as it appears in the embedded font's name ("AAAAAA+ZoramldsLat-Regular").</summary>
        private const string FormFontName = "ZoramldsLat";

        /// <summary>Shown in place of a glyph that has no text and isn't a known ligature, so the gap is visible.</summary>
        public const char UnknownGlyph = '�';

        private static readonly Dictionary<int, string> LigatureByGlyph = new()
        {
            [0x74] = "ff",
            [0x75] = "fi",
            [0x76] = "fl",
            [0x77] = "ffi",
            [0x78] = "ffl",
            [0x7B] = "Th",
        };

        private readonly SimpleTextExtractionStrategy _inner = new();

        // The text for each U+0000 the inner strategy receives, in the order it receives them.
        private readonly Queue<string> _replacements = new();

        public void EventOccurred(IEventData data, EventType type)
        {
            if (type == EventType.RENDER_TEXT && data is TextRenderInfo info && info.GetText().IndexOf('\0') >= 0)
            {
                string fontName = info.GetFont()?.GetFontProgram()?.GetFontNames()?.GetFontName() ?? "";

                foreach (var glyph in info.GetCharacterRenderInfos())
                {
                    string text = glyph.GetText();
                    for (int i = 0; i < text.Length; i++)
                    {
                        if (text[i] == '\0')
                            _replacements.Enqueue(LigatureText(fontName, GlyphCode(glyph.GetPdfString().GetValueBytes())));
                    }
                }
            }

            _inner.EventOccurred(data, type);
        }

        public ICollection<EventType> GetSupportedEvents() => _inner.GetSupportedEvents();

        public string GetResultantText() => FillLigatures(_inner.GetResultantText(), _replacements);

        /// <summary>The letters of the form font's ligature glyph, or <see cref="UnknownGlyph"/> for any other glyph without text.</summary>
        public static string LigatureText(string fontName, int glyphCode) =>
            fontName.IndexOf(FormFontName, StringComparison.OrdinalIgnoreCase) >= 0 &&
            LigatureByGlyph.TryGetValue(glyphCode, out var letters)
                ? letters
                : UnknownGlyph.ToString();

        /// <summary>Replaces each U+0000 in text with the next replacement; any left over without one become <see cref="UnknownGlyph"/>.</summary>
        public static string FillLigatures(string text, Queue<string> replacements)
        {
            if (text.IndexOf('\0') < 0)
                return text;

            var sb = new StringBuilder(text.Length + replacements.Count * 2);
            foreach (char c in text)
            {
                if (c == '\0')
                    sb.Append(replacements.Count > 0 ? replacements.Dequeue() : UnknownGlyph.ToString());
                else
                    sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>The character code of one glyph: two bytes in the form's Identity-H fonts, one in simple fonts.</summary>
        private static int GlyphCode(byte[] bytes)
        {
            int code = 0;
            foreach (byte b in bytes)
                code = (code << 8) | b;
            return code;
        }
    }
}
