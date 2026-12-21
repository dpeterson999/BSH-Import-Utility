using iText.Forms;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace BSH_Import_Utility.Services
{
    public static class PdfSplitService
    {
        /// <summary>
        /// Text at the top of the first page of every document in a storehouse picklist made since
        /// December 2026 (the summary, the bulk delivery sheet and each order). Older picklists don't have it.
        /// </summary>
        public const string DocumentStartMarker = "WSPDOCSTART";

        /// <summary>
        /// Returns true if this PDF is a picklist (contains summary pages before orders).
        /// Reliable marker: "Orders for Pickup or Delivery" appears only on picklist summary page 1.
        /// </summary>
        public static bool IsPicklist(string pdfPath)
        {
            using var reader = new PdfReader(pdfPath);
            using var pdf = new PdfDocument(reader);

            // Only need to check the first page — the summary header is always there
            string firstPage = PdfTextExtractor.GetTextFromPage(
                pdf.GetPage(1),
                new SimpleTextExtractionStrategy());

            return firstPage.IndexOf(
                "Orders for Pickup or Delivery",
                StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// Scans the PDF and returns the 1-based page number where the first
        /// "Bishop's Order for Food and Supplies" header appears.
        /// This is always the first page of the first individual order.
        /// Returns -1 if not found. The search leaves off "Bishop'" so it matches whether
        /// the PDF uses a straight or curly apostrophe.
        /// </summary>
        public static int FindFirstOrderPage(string pdfPath)
        {
            using var reader = new PdfReader(pdfPath);
            using var pdf = new PdfDocument(reader);

            for (int page = 1; page <= pdf.GetNumberOfPages(); page++)
            {
                string text = PdfTextExtractor.GetTextFromPage(
                    pdf.GetPage(page),
                    new SimpleTextExtractionStrategy());

                if (text.IndexOf(
                        "s Order for Food and Supplies",
                        StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return page;
                }
            }

            return -1;
        }

        /// <summary>
        /// Flattens a PDF and splits it into one PDF per order, starting at startPage.
        /// Uses the source PDF directory and returns generated files.
        /// Where the picklist marks the start of each document (<see cref="DocumentStartMarker"/>), each
        /// order is the pages from its marker to the next; see <see cref="OrderPageRanges"/>. Without the
        /// marker, every order is assumed to be exactly two pages: if an order were ever one or three
        /// pages, every order after it would be split in the wrong place.
        /// The temporary files are written next to the source PDF, so that folder must be
        /// writable; the caller deletes them with <see cref="PurgeGeneratedFiles"/>.
        /// </summary>
        public static List<string> FlattenAndSplitOrders(
            string sourcePdfPath,
            int startPage = 1)
        {
            if (!File.Exists(sourcePdfPath))
                throw new FileNotFoundException("Source PDF not found.", sourcePdfPath);

            string outputDir =
                Path.GetDirectoryName(sourcePdfPath)
                ?? throw new InvalidOperationException("Unable to determine PDF directory.");

            string flattenedPdfPath =
                Path.Combine(outputDir, "_flattened_temp.pdf");

            var outputFiles = new List<string>();

            try
            {
                FlattenPdf(sourcePdfPath, flattenedPdfPath);
                outputFiles = SplitIntoOrderPdfs(flattenedPdfPath, outputDir, startPage);
            }
            finally
            {
                if (File.Exists(flattenedPdfPath))
                    File.Delete(flattenedPdfPath);
            }

            return outputFiles;
        }

        /// <summary>
        /// Copies the PDF with any fillable form fields turned into plain page content.
        /// Storehouse picklists checked in October 2026 had no form fields, so for them
        /// this is a straight copy.
        /// </summary>
        private static void FlattenPdf(string source, string output)
        {
            using var reader = new PdfReader(source);
            using var writer = new PdfWriter(output);
            using var pdf = new PdfDocument(reader, writer);

            var form = PdfAcroForm.GetAcroForm(pdf, false);
            form?.FlattenFields();
        }

        private static List<string> SplitIntoOrderPdfs(
            string flattenedPdf,
            string outputDir,
            int startPage)
        {
            // Create a unique subdirectory for this split operation
            string uniqueDir = Path.Combine(outputDir,
                $"split_{Path.GetFileNameWithoutExtension(flattenedPdf)}_{Guid.NewGuid():N}");
            Directory.CreateDirectory(uniqueDir);

            var outputFiles = new List<string>();

            using var reader = new PdfReader(flattenedPdf);
            using var sourcePdf = new PdfDocument(reader);

            int totalPages = sourcePdf.GetNumberOfPages();

            if (startPage < 1 || startPage > totalPages)
                throw new ArgumentOutOfRangeException(nameof(startPage));

            var markerPages = new HashSet<int>();
            var blankPages = new HashSet<int>();

            for (int page = startPage; page <= totalPages; page++)
            {
                string text = PdfTextExtractor.GetTextFromPage(
                    sourcePdf.GetPage(page),
                    new SimpleTextExtractionStrategy());

                if (text.IndexOf(DocumentStartMarker, StringComparison.Ordinal) >= 0)
                    markerPages.Add(page);
                if (string.IsNullOrWhiteSpace(text))
                    blankPages.Add(page);
            }

            int fileIndex = 1;

            foreach (var (first, last) in OrderPageRanges(startPage, totalPages, markerPages, blankPages))
            {
                string outputPath = Path.Combine(uniqueDir, $"order_{fileIndex}.pdf");

                using (var writer = new PdfWriter(outputPath))
                using (var destPdf = new PdfDocument(writer))
                {
                    sourcePdf.CopyPagesTo(first, last, destPdf);
                }

                outputFiles.Add(outputPath);
                fileIndex++;
            }

            return outputFiles;
        }

        /// <summary>
        /// The first and last page of each order, from startPage on.
        /// When any page from startPage on has <see cref="DocumentStartMarker"/>, each marked page starts an
        /// order that runs to the page before the next one (or the last page). Blank pages at the end of an
        /// order are left out: the storehouse system pads each document to an even number of pages for
        /// two-sided printing, so a three-page order is followed by a blank page.
        /// Without any marker (picklists made before December 2026), every order is two pages.
        /// </summary>
        public static List<(int First, int Last)> OrderPageRanges(
            int startPage,
            int totalPages,
            ISet<int> markerPages,
            ISet<int> blankPages)
        {
            var ranges = new List<(int First, int Last)>();
            var starts = markerPages.Where(p => p >= startPage && p <= totalPages).OrderBy(p => p).ToList();

            if (starts.Count == 0)
            {
                for (int page = startPage; page <= totalPages; page += 2)
                    ranges.Add((page, Math.Min(page + 1, totalPages)));
                return ranges;
            }

            // The first order starts where the caller found it, even if its marker were missing.
            if (starts[0] != startPage)
                starts.Insert(0, startPage);

            for (int i = 0; i < starts.Count; i++)
            {
                int first = starts[i];
                int last = i + 1 < starts.Count ? starts[i + 1] - 1 : totalPages;
                while (last > first && blankPages.Contains(last))
                    last--;
                ranges.Add((first, last));
            }

            return ranges;
        }

        /// <summary>
        /// Deletes generated output PDFs after import.
        /// </summary>
        public static void PurgeGeneratedFiles(IEnumerable<string> files)
        {
            var dirs = new HashSet<string>();

            foreach (var file in files)
            {
                try
                {
                    if (File.Exists(file))
                    {
                        dirs.Add(Path.GetDirectoryName(file)!);
                        File.Delete(file);
                    }
                }
                catch { }
            }

            foreach (var dir in dirs)
            {
                try
                {
                    if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
                        Directory.Delete(dir);
                }
                catch { }
            }
        }
    }
}