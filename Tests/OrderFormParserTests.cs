using BSH_Import_Utility.Domain;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace BSH_Import_Utility.Tests
{
    /// <summary>
    /// Text as iText's simple extraction returns it, one string per line, for the form used until
    /// December 2026 and the updated form. Names and numbers are made up.
    /// </summary>
    public class OrderFormParserTests
    {
        private static List<ProcessedLine> Parse(params string[][] pages) =>
            OrderFormParser.Parse(pages);

        /// <summary>Labels with a value, as the import sees them (zero-quantity lines are skipped there).</summary>
        private static Dictionary<string, object> Values(List<ProcessedLine> lines) =>
            lines.Where(l => !(l.ColumnValue is int n && n == 0))
                 .GroupBy(l => l.ColumnName.Trim())
                 .ToDictionary(g => g.Key, g => g.First().ColumnValue);

        [Fact]
        public void OldForm_ReadsHeaderAndItems()
        {
            var page1 = new[]
            {
                "Bishop's Order for Food and Supplies",
                "Order #0430324139",
                "Pontiac Branch (Spanish) (48305) Grand Blanc Michigan Stake (510114)",
                "Order Type",
                "Recipient # in household",
                "Doe, Jane",
                "Address",
                "Notify via Text (# below) Notify via Email (address below) Storehouse | Pickup location",
                "Farmington Hills MI STH",
                "Filled by",
                "Qty", "Ordered", "Qty", "Filled",
                "CANNED MEATS",
                "Beef stew 14.4 oz",
                "2",
                "Chili 14.4 oz",
                "Hamburger buns pkg of 8",
                "3",
            };
            var page2 = new[]
            {
                "Bishop's Order for Food and Supplies",
                "Order #0430324139",
                "Qty", "Ordered", "Qty", "Filled",
                "BREADS",
                "(continued)",
                "White bread loaf",
                "1",
                "FOR INFORMATION ONLY",
                "Initiated",
                "3 Nov 2026",
                "Roe, Pat",
                "Printed on 3 Nov 2026 c 2026 by Intellectual Reserve, Inc. All rights reserved. Page 2 of 2",
            };

            var values = Values(Parse(page1, page2));

            Assert.Equal("0430324139", values["Order Number"]);
            Assert.Equal("Pontiac Branch (Spanish) (48305) Grand Blanc Michigan Stake (510114)", values["Ward"]);
            Assert.Equal("Doe, Jane", values["Recipient"]);
            Assert.Equal("Farmington Hills MI STH", values[ImportConstants.StorehouseLabel]);
            Assert.Equal(2, values["Beef stew 14.4 oz"]);
            Assert.Equal(3, values["Hamburger buns pkg of 8"]);
            Assert.Equal(1, values["White bread loaf"]);
            Assert.False(values.ContainsKey("Chili 14.4 oz"));
        }

        private static readonly string[] NewHeader =
        {
            "Acworth Ward (107581)",
            "Cartersville Georgia Stake (485438)",
            "Order Type",
            "Food & Supplies",
            "Recipient",
            "Sample, Tamra",
            "# in household",
            "4",
            "Account number",
            "123456",
            "Address",
            "123 Main St, Acworth GA 30101",
            "Notify via Text Notify via Email",
            "Store",
            "Marietta Georgia BSH",
            "Pickup Location",
            "Acworth Ward Building",
            "Filled by",
            "Storehouse Instructions",
            "Please call when you arrive",
            "Preferred Day",
            "Tuesday, December 2, 2026",
            "Preferred Time",
            "10:00 AM",
        };

        private static string[] NewPage(string titleLines, params string[] items) =>
            titleLines.Split('\n').Concat(NewHeader).Concat(new[] { "Canned Meats", "Qty", "Ordered", "Qty", "Filled" }).Concat(items).ToArray();

        [Fact]
        public void NewForm_ReadsHeaderFields()
        {
            var values = Values(Parse(NewPage("Bishop's Order for Food and Supplies Order #0473748516", "Beef stew 14.4 oz", "2")));

            Assert.Equal("0473748516", values["Order Number"]);
            Assert.Equal("Acworth Ward (107581) Cartersville Georgia Stake (485438)", values["Ward"]);
            Assert.Equal("Sample, Tamra", values["Recipient"]);
            Assert.Equal("Marietta Georgia BSH | Acworth Ward Building", values[ImportConstants.StorehouseLabel]);
            Assert.Equal(4, values["# in household"]);
            Assert.Equal(123456, values["Account number"]);
            Assert.Equal(2, values["Beef stew 14.4 oz"]);
            Assert.Contains("Account number", ImportConstants.IgnoredColumns);
            Assert.Contains("# in household", ImportConstants.IgnoredColumns);
        }

        [Fact]
        public void NewForm_OrderNumberOnTheLineAfterItsLabel()
        {
            var values = Values(Parse(NewPage("Bishop's Order for Food and Supplies Order #\n0473748516")));
            Assert.Equal("0473748516", values["Order Number"]);
        }

        [Fact]
        public void NewForm_OrderNumberOnlyInTheFooter()
        {
            var page = NewPage("Bishop's Order for Food and Supplies", "Beef stew 14.4 oz", "2")
                .Concat(new[] { "FOR INFORMATION ONLY", "Recipient Sample, Tamra Order #0473748516", "Printed on 24 Nov 2026" })
                .ToArray();

            var values = Values(Parse(page));
            Assert.Equal("0473748516", values["Order Number"]);
            Assert.Equal("Sample, Tamra", values["Recipient"]);
        }

        [Fact]
        public void NewForm_FooterDoesNotReplaceTheRecipientOrOrderNumber()
        {
            var page = NewPage("Order #0473748516", "Beef stew 14.4 oz", "2")
                .Concat(new[] { "FOR INFORMATION ONLY", "Recipient Sample, Tamra", "Order #", "0499999999", "Printed on 24 Nov 2026" })
                .ToArray();

            var lines = Parse(page);
            Assert.Single(lines, l => l.ColumnName == "Recipient");
            Assert.Single(lines, l => l.ColumnName == "Order Number");
            Assert.Equal("0473748516", Values(lines)["Order Number"]);
        }

        [Fact]
        public void NewForm_WrappedValueIsJoined_AndBlankValueStaysBlank()
        {
            var lines = Parse(new[]
            {
                "Order #0473748516",
                "Recipient", "Sample-Longname,", "Tamra Jo", "# in household", "4",
                "Pickup Location", "Filled by",
            });

            var values = lines.ToDictionary(l => l.ColumnName, l => l.ColumnValue);
            Assert.Equal("Sample-Longname, Tamra Jo", values["Recipient"]);
            Assert.Equal("", values[ImportConstants.StorehouseLabel]);
        }

        [Fact]
        public void NewForm_StorehouseIsTheStore_WhenPickupLocationIsBlank()
        {
            var values = Values(Parse(new[]
            {
                "Order #1", "Store", "Farmington Hills MI STH", "Pickup Location", " ", "Filled by",
            }));
            Assert.Equal("Farmington Hills MI STH", values[ImportConstants.StorehouseLabel]);
        }

        [Fact]
        public void NewForm_StorehouseIsTheStore_WhenThereIsNoPickupLocationLabel()
        {
            var lines = Parse(new[] { "Order #1", "Store", "Farmington Hills MI STH", "Filled by" });
            Assert.Single(lines, l => l.ColumnName == ImportConstants.StorehouseLabel);
            Assert.Equal("Farmington Hills MI STH", Values(lines)[ImportConstants.StorehouseLabel]);
        }

        [Fact]
        public void NewForm_StorehouseJoinsStoreAndPickupLocation_LikeTheOldForm()
        {
            var values = Values(Parse(new[]
            {
                "Order #1", "Store", "Farmington Hills MI STH", "Pickup Location", "Lansing Stake Center", "Filled by",
            }));
            Assert.Equal("Farmington Hills MI STH | Lansing Stake Center", values[ImportConstants.StorehouseLabel]);
        }

        [Fact]
        public void NewForm_ValueThatStartsLikeALabelIsStillAValue()
        {
            var values = Values(Parse(new[] { "Order #1", "Pickup Location", "Storehouse West", "Filled by" }));
            Assert.Equal("Storehouse West", values[ImportConstants.StorehouseLabel]);
        }

        [Fact]
        public void NewForm_QuantityOnTheItemLine()
        {
            var values = Values(Parse(NewPage("Order #0473748516",
                "Beef stew 14.4 oz 2",
                "Chili 14.4 oz",
                "Hamburger buns pkg of 8",       // not ordered: the 8 is part of its size
                "Hot dog buns pkg of 8 3",
                "Eggs doz 1",
                "FOR INFORMATION ONLY",
                "Initiated",
                "24 Nov 2026")));                // a date, not "24 Nov" × 2026

            Assert.Equal(2, values["Beef stew 14.4 oz"]);
            Assert.Equal(3, values["Hot dog buns pkg of 8"]);
            Assert.Equal(1, values["Eggs doz"]);
            Assert.False(values.ContainsKey("Hamburger buns pkg of"));
            Assert.False(values.ContainsKey("Hamburger buns pkg of 8"));
            Assert.False(values.ContainsKey("24 Nov"));
        }

        [Fact]
        public void NewForm_WrappedItemNamesAreJoined()
        {
            var lines = Parse(NewPage("Order #0473748516",
                "Sanitary napkins pkg of 24",
                "Shampoo (with ",
                "Conditioner) ",
                "12 fl ",
                "oz",
                "1",
                "Household Products",
                "Automatic dishwasher ",
                "liquid ",
                "42 fl ",
                "oz",
                "Laundry detergent 50 fl oz",
                "2"));

            var labels = lines.Select(l => l.ColumnName.Trim()).ToList();
            var values = Values(lines);

            Assert.Equal(1, values["Shampoo (with Conditioner) 12 fl oz"]);
            Assert.Equal(2, values["Laundry detergent 50 fl oz"]);
            Assert.Contains("Automatic dishwasher liquid 42 fl oz", labels);   // listed, not ordered
            Assert.Contains("Sanitary napkins pkg of 24", labels);
            Assert.Contains("Household Products", labels);
            Assert.DoesNotContain("oz", labels);
        }

        [Fact]
        public void NewForm_WrappedNameAndSizeNumberAreJoined()
        {
            // The size's number is on its own line before its unit: "14.4" then "oz".
            var lines = Parse(NewPage("Order #0473748516",
                "Chicken flavored rotini ",
                "soup ",
                "14.4 ",
                "oz",
                "3",
                "Great northern beans ",
                "(canned) ",
                "14.8 ",
                "oz",
                "Pinto beans (dry) 16 oz"));

            var labels = lines.Select(l => l.ColumnName.Trim()).ToList();
            Assert.Equal(3, Values(lines)["Chicken flavored rotini soup 14.4 oz"]);
            Assert.Contains("Great northern beans (canned) 14.8 oz", labels);
            Assert.Contains("Pinto beans (dry) 16 oz", labels);
            Assert.DoesNotContain("soup 14.4 oz", labels);
        }

        [Fact]
        public void NewForm_DoubledSpacesInItemNamesAreMadeSingle()
        {
            var values = Values(Parse(NewPage("Order #0473748516", "Applesauce  26.5 oz 2", "Toilet paper  pkg of 4", "1")));
            Assert.Equal(2, values["Applesauce 26.5 oz"]);
            Assert.Equal(1, values["Toilet paper pkg of 4"]);
        }

        [Fact]
        public void NewForm_ItemWithoutASizeStillTakesItsQuantity()
        {
            var values = Values(Parse(NewPage("Order #0473748516", "Pinto beans ", "2", "White beans (canned) 14.8 oz")));
            Assert.Equal(2, values["Pinto beans"]);
        }

        [Fact]
        public void NegativeQuantity_IsReadAsNegative_AndFoundForTheImportToRefuse()
        {
            // An adjustment order: "Turkeys were not loaded on delivery truck - remove from order".
            var lines = Parse(NewPage("Order #0481186063", "Candy 16 oz", "Turkey (whole) ea -1", "Pumpkin (canned) 29 oz"));
            var values = Values(lines);

            Assert.Equal(-1, values["Turkey (whole) ea"]);
            Assert.False(values.ContainsKey("Candy 16 oz"));
            Assert.Equal(new[] { "Turkey (whole) ea -1" }, PdfLabelChecker.FindNegativeQuantities(lines));
        }

        [Fact]
        public void NegativeQuantity_OnTheLineAfterTheItem()
        {
            var lines = Parse(NewPage("Order #0481186063", "Turkey (whole) ea", "-1"));

            Assert.Equal(-1, Values(lines)["Turkey (whole) ea"]);
            Assert.Single(PdfLabelChecker.FindNegativeQuantities(lines));
        }

        [Fact]
        public void PositiveQuantities_AreNotFoundAsNegative()
        {
            var lines = Parse(NewPage("Order #0473748516", "Beef stew 14.4 oz 2", "Diapers, size 1 (8-14 lb) pkg of 50"));

            Assert.Empty(PdfLabelChecker.FindNegativeQuantities(lines));
        }
    }
}
