using BSH_Import_Utility.Domain;
using BSH_Import_Utility.Tests.Fixtures;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace BSH_Import_Utility.Tests
{
    /// <summary>The first real order on the updated form, checked against the printed PDF.</summary>
    public class RealOrderFormTests
    {
        private static List<ProcessedLine> Parse() =>
            OrderFormParser.Parse(new[] { RealOrderDec2026.Page1, RealOrderDec2026.Page2 });

        private static readonly Dictionary<string, int> Ordered = new()
        {
            ["Chili 14.4 oz"] = 5,
            ["Cream of chicken soup 14.5 oz"] = 5,
            ["Cream of mushroom soup 14.5 oz"] = 5,
            ["Peaches 29 oz"] = 2,
            ["Pears 29 oz"] = 2,
            ["Mustard 10.5 oz"] = 1,
            ["Rolled oats 32 oz"] = 1,
            ["Bananas bag, abt 3 lb"] = 1,
            ["Grapes bag, abt 2 lb"] = 1,
            ["Oranges bag, abt 4 lb"] = 1,
            ["Cucumbers ea"] = 2,
            ["Lettuce head"] = 2,
            ["Carrots bag, abt 2 lb"] = 1,
            ["Onions bag, abt 3 lb"] = 1,
            ["Cottage cheese 16 oz"] = 2,
            ["Eggs doz"] = 2,
            ["Milk, 2% gal"] = 1,
            ["Sour cream 16 oz"] = 4,
            ["Vanilla yogurt 16 oz"] = 1,
            ["Instant potatoes 28 oz"] = 1,
            ["Evaporated milk 12 fl oz"] = 5,
            ["Ground beef 1 lb"] = 5,
            ["Chicken breasts 3 lb pkg"] = 2,
            ["Whole wheat bread loaf"] = 1,
        };

        [Fact]
        public void ReadsTheHeader()
        {
            var lines = Parse();
            var values = lines.Where(l => !(l.ColumnValue is int n && n == 0))
                              .ToDictionary(l => l.ColumnName.Trim(), l => l.ColumnValue);

            Assert.Equal("0471234567", values["Order Number"]);
            Assert.Equal("Acworth Ward (107581) Cartersville Georgia Stake (485438)", values["Ward"]);
            Assert.Equal("Sample, Tamra", values["Recipient"]);
            Assert.Single(lines, l => l.ColumnName == "Order Number");
            Assert.Single(lines, l => l.ColumnName == "Recipient");

            // Pickup Location is blank, so the order is picked up at the store, which the old form showed alone.
            Assert.Equal("Farmington Hills MI STH", values[ImportConstants.StorehouseLabel]);
        }

        [Fact]
        public void ReadsEveryOrderedItem_AndNothingElse()
        {
            var read = Parse().Where(l => l.ColumnValue is int n && n != 0)
                              .ToDictionary(l => l.ColumnName.Trim(), l => (int)l.ColumnValue);

            foreach (var item in Ordered)
                Assert.True(read.TryGetValue(item.Key, out int qty) && qty == item.Value,
                    $"{item.Key}: expected {item.Value}, read {(read.TryGetValue(item.Key, out int q) ? q.ToString() : "nothing")}");

            Assert.DoesNotContain(read.Keys, k => !Ordered.ContainsKey(k) && !ImportConstants.IgnoredColumns.Contains(k));
        }

        [Fact]
        public void JoinsWrappedItems_AndSingleSpacesLabels()
        {
            var labels = Parse().Select(l => l.ColumnName.Trim()).ToList();

            Assert.Contains("Chicken flavored rotini soup 14.4 oz", labels);
            Assert.Contains("Great northern beans (canned) 14.8 oz", labels);
            Assert.Contains("Shampoo (with conditioner) 12 fl oz", labels);
            Assert.Contains("Automatic dishwasher liquid 42 fl oz", labels);
            Assert.Contains("Applesauce 26.5 oz", labels);
            Assert.Contains("Toilet paper pkg of 4", labels);
            Assert.DoesNotContain("oz", labels);
            Assert.DoesNotContain(labels, l => l.Contains("  "));
        }

        [Fact]
        public void WrappedItemsAreInTheirSections()
        {
            var sections = PdfLabelChecker.FindSections(Parse());

            Assert.Equal("Canned Soups", sections["Chicken flavored rotini soup 14.4 oz"]);
            Assert.Equal("Beans, Rice, and Potatoes", sections["Great northern beans (canned) 14.8 oz"]);
            Assert.Equal("Personal Products", sections["Shampoo (with conditioner) 12 fl oz"]);
        }
    }
}
