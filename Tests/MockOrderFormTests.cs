using BSH_Import_Utility.Domain;
using BSH_Import_Utility.Services;
using BSH_Import_Utility.Tests.Fixtures;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace BSH_Import_Utility.Tests
{
    /// <summary>
    /// Draws filled-in mocks of the updated order form (effective December 2026) as real PDFs and reads
    /// them back through PdfImportService, the way an import does. The mocks follow the church's blank
    /// sample; each layout is one guess at a detail the sample didn't show.
    /// </summary>
    public class MockOrderFormTests
    {
        public static IEnumerable<object[]> Layouts() => new[]
        {
            new object[] { new MockLayout(OrderNumberApart: false, QuantityOnItemLine: false) },
            new object[] { new MockLayout(OrderNumberApart: true, QuantityOnItemLine: true) },
            new object[] { new MockLayout(OrderNumberApart: false, QuantityOnItemLine: true) },
            new object[] { new MockLayout(OrderNumberApart: true, QuantityOnItemLine: false) },
            new object[] { new MockLayout(OrderNumberApart: true, QuantityOnItemLine: true, OrderNumberInHeader: false) },
        };

        private static List<ProcessedLine> ParseMock(MockLayout layout)
        {
            string path = Path.Combine(Path.GetTempPath(), $"mock-order-{Guid.NewGuid():N}.pdf");
            try
            {
                MockOrderForm.Write(path, layout);
                return new PdfImportService().ParsePdfFile(path);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Theory]
        [MemberData(nameof(Layouts))]
        public void ReadsEverythingTheImportStores(MockLayout layout)
        {
            var lines = ParseMock(layout);
            var values = lines.Where(l => !(l.ColumnValue is int n && n == 0))
                              .GroupBy(l => l.ColumnName.Trim(), StringComparer.OrdinalIgnoreCase)
                              .ToDictionary(g => g.Key, g => g.First().ColumnValue, StringComparer.OrdinalIgnoreCase);

            Assert.Equal(MockOrderForm.OrderNumber, values["Order Number"]);
            Assert.Equal(MockOrderForm.Ward, values["Ward"]);
            Assert.Equal(MockOrderForm.Recipient, values["Recipient"]);
            Assert.Equal(MockOrderForm.PickupLocation, values[ImportConstants.StorehouseLabel]);
            Assert.Single(lines, l => l.ColumnName == "Order Number");
            Assert.Single(lines, l => l.ColumnName == "Recipient");

            var ordered = MockOrderForm.ExpectedItems().Where(kv => kv.Value > 0).ToDictionary(kv => kv.Key, kv => kv.Value);
            var readItems = values.Where(kv => kv.Value is int).ToDictionary(kv => kv.Key, kv => (int)kv.Value);

            // Every ordered item with its quantity, and nothing else with a number except the ignored header fields.
            foreach (var item in ordered)
                Assert.True(readItems.TryGetValue(item.Key, out int qty) && qty == item.Value,
                    $"{item.Key}: expected {item.Value}, read {(readItems.TryGetValue(item.Key, out int q) ? q.ToString() : "nothing")}");

            var extra = readItems.Keys.Except(ordered.Keys, StringComparer.OrdinalIgnoreCase)
                                 .Where(k => !ImportConstants.IgnoredColumns.Contains(k));
            Assert.Empty(extra);
        }

        [Theory]
        [MemberData(nameof(Layouts))]
        public void LabelCheckFindsTheSections_AndFlagsNoHeadings(MockLayout layout)
        {
            var lines = ParseMock(layout);
            var expectedItems = MockOrderForm.ExpectedItems();

            // Every item on the form is mapped, so nothing on the form needs setting up.
            var map = expectedItems.Keys.ToDictionary(k => k, k => ("Items", k), StringComparer.OrdinalIgnoreCase);
            map["Order Number"] = ("BSH", "Order Number");
            map["Recipient"] = ("BSH", "Recipient");
            map["Ward"] = ("BSH", "Ward");
            map[ImportConstants.StorehouseLabel] = ("BSH", ImportConstants.StorehouseLabel);
            var schema = new Dictionary<string, List<string>>
            {
                ["BSH"] = new() { "Order Number", "Recipient", "Ward", ImportConstants.StorehouseLabel },
                ["Items"] = expectedItems.Keys.ToList(),
            };

            var checks = PdfLabelChecker.Check(lines, map, new HashSet<string>(), schema);

            Assert.Empty(checks.Where(c => c.NeedsSetUp).Select(c => c.PdfLabel));
            Assert.Equal(expectedItems.Keys.OrderBy(k => k), checks.Where(c => c.IsFormItem).Select(c => c.PdfLabel).OrderBy(k => k));

            var sections = PdfLabelChecker.FindSections(lines);
            foreach (var expected in MockOrderForm.ExpectedSections())
                Assert.Equal(expected.Value, sections[expected.Key]);
        }
    }
}
