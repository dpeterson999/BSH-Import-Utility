using BSH_Import_Utility.Domain;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using System;
using System.Collections.Generic;

#nullable enable

namespace BSH_Import_Utility.Services
{
    public class PdfImportService
    {
        /// <summary>
        /// Reads one order form into label/value lines. iText's simple extraction returns each page
        /// one text line at a time; <see cref="OrderFormParser"/> turns those lines into labels and values.
        /// </summary>
        public List<ProcessedLine> ParsePdfFile(string filePath) =>
            OrderFormParser.Parse(ExtractPageLines(filePath));

        /// <summary>
        /// The text lines of each page, in the order iText's simple extraction returns them, with the
        /// letters of the form font's ligatures restored (see <see cref="LigatureTextExtractionStrategy"/>).
        /// </summary>
        public static List<string[]> ExtractPageLines(string filePath)
        {
            var pages = new List<string[]>();

            using (var pdfDocument = new PdfDocument(new PdfReader(filePath)))
            {
                for (int page = 1; page <= pdfDocument.GetNumberOfPages(); page++)
                {
                    pages.Add(
                        PdfTextExtractor.GetTextFromPage(
                            pdfDocument.GetPage(page),
                            new LigatureTextExtractionStrategy()
                        )
                        .Split(new[] { "\r\n", "\n" }, StringSplitOptions.None));
                }
            }

            return pages;
        }
    }
}
