using BSH_Import_Utility.Domain;
using BSH_Import_Utility.Services;
using BSH_Import_Utility.Tests.Fixtures;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace BSH_Import_Utility.Tests
{
    /// <summary>
    /// The first order from the first storehouse picklist on the updated form, checked against the printed
    /// PDF and the picklist's Bulk Delivery totals.
    /// </summary>
    public class RealPicklistOrderTests
    {
        private static List<ProcessedLine> Parse() =>
            OrderFormParser.Parse(new[] { RealPicklistOrderDec2026.Page1, RealPicklistOrderDec2026.Page2 });

        private static readonly Dictionary<string, int> Ordered = new()
        {
            ["Chili 14.4 oz"] = 6,
            ["Tuna 5 oz"] = 8,
            ["Chicken breast pieces 12.5 oz"] = 4,
            ["Cream of chicken soup 14.5 oz"] = 2,
            ["Cream of mushroom soup 14.5 oz"] = 2,
            ["Applesauce 26.5 oz"] = 1,
            ["Peaches 29 oz"] = 1,
            ["Pears 29 oz"] = 1,
            ["Corn 14.4 oz"] = 4,
            ["Green beans 14.4 oz"] = 4,
            ["Diced tomatoes 28 oz"] = 2,
            ["Hot cocoa 26 servings"] = 1,
            ["Strawberry gelatin 8 servings"] = 1,
            ["Chocolate pudding 6 servings"] = 1,
            ["Vanilla pudding 6 servings"] = 1,
            ["Yellow cake mix 18.2 oz"] = 1,
            ["Evaporated milk 12 fl oz"] = 1,
            ["Black olives 6 oz"] = 1,
            ["Ketchup 24 oz"] = 1,
            ["Honey 12 oz"] = 1,
            ["Mustard 10.5 oz"] = 1,
            ["Peanut butter 16 oz"] = 1,
            ["Mayo 15 oz"] = 1,
            ["Ranch dressing 16 oz"] = 1,
            ["Salsa 26.5 oz"] = 1,
            ["Granulated sugar 4 lb"] = 1,
            ["Powdered sugar 2 lb"] = 1,
            ["Macaroni 16 oz"] = 2,
            ["Ribbon pasta 16 oz"] = 2,
            ["Diapers, size 4 (22-37 lb) pkg of 31"] = 4,
            ["Baby wipes pkg"] = 5,
            ["Aluminum foil roll"] = 1,
            ["Cleanser 21 oz"] = 1,
            ["Liquid dish soap 22 fl oz"] = 2,
            ["Automatic dishwasher liquid 42 fl oz"] = 1,
            ["Laundry detergent 50 fl oz"] = 3,
            ["Purell Spray Disinfectant 32 oz"] = 2,
            ["Deodorant (men) ea"] = 2,
            ["Shampoo (with conditioner) 12 fl oz"] = 2,
            ["Apples bag, abt 4 lb"] = 1,
            ["Bananas bag, abt 3 lb"] = 2,
            ["Grapes bag, abt 2 lb"] = 2,
            ["Cucumbers ea"] = 2,
            ["Broccoli bag, abt 1 lb"] = 1,
            ["Carrots bag, abt 2 lb"] = 2,
            ["Potatoes bag, abt 5 lb"] = 1,
            ["Cottage cheese 16 oz"] = 1,
            ["Eggs doz"] = 1,
            ["Milk, 2% gal"] = 2,
            ["Sour cream 16 oz"] = 1,
            ["Vanilla yogurt 16 oz"] = 1,
            ["Beef franks 1 lb"] = 4,
            ["Ground beef 1 lb"] = 9,
            ["Chicken breasts 3 lb pkg"] = 1,
            ["Hot dog buns pkg of 8"] = 2,
            ["Tortillas (flour) pkg of 12"] = 1,
            ["Stuffing mix 6 oz"] = 1,
            ["Pumpkin (canned) 29 oz"] = 1,
            ["Candy 16 oz"] = 1,
        };

        [Fact]
        public void ReadsTheHeader_ThoughTheWardComesAfterPage1sItems()
        {
            var lines = Parse();
            var values = lines.Where(l => !(l.ColumnValue is int n && n == 0))
                              .ToDictionary(l => l.ColumnName.Trim(), l => l.ColumnValue);

            Assert.Equal("0481234567", values["Order Number"]);
            Assert.Equal("Acworth Ward (107581) Cartersville Georgia Stake (485438)", values["Ward"]);
            Assert.Equal("Example, Pat", values["Recipient"]);
            Assert.Equal("Farmington Hills MI STH | Acworth Ward Building", values[ImportConstants.StorehouseLabel]);
            Assert.Single(lines, l => l.ColumnName == "Order Number");
            Assert.Single(lines, l => l.ColumnName == "Ward");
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
        public void WrappedItemsAndUnitLinesAreNotLeftAsStrayLabels()
        {
            var labels = Parse().Select(l => l.ColumnName.Trim()).ToList();

            Assert.Contains("Automatic dishwasher liquid 42 fl oz", labels);
            Assert.Contains("Shampoo (with conditioner) 12 fl oz", labels);
            Assert.Contains("Chicken flavored rotini soup 14.4 oz", labels);
            Assert.Contains("Great northern beans (canned) 14.8 oz", labels);
            Assert.DoesNotContain("Acworth Ward (107581)", labels);
            Assert.DoesNotContain("Cartersville Georgia Stake (485438)", labels);
            Assert.DoesNotContain("123 Church St, Acworth, GA 30101", labels);
            Assert.DoesNotContain(labels, l => l.StartsWith("liquid") || l.StartsWith("conditioner)"));
        }

        [Fact]
        public void LigatureGlyphsOfTheFormFont_AreReadAsTheirLetters()
        {
            const string font = "AAAAAA+ZoramldsLat-Regular";

            Assert.Equal("ff", LigatureTextExtractionStrategy.LigatureText(font, 0x74));
            Assert.Equal("fi", LigatureTextExtractionStrategy.LigatureText(font, 0x75));
            Assert.Equal("fl", LigatureTextExtractionStrategy.LigatureText(font, 0x76));
            Assert.Equal("ffi", LigatureTextExtractionStrategy.LigatureText(font, 0x77));
            Assert.Equal("ffl", LigatureTextExtractionStrategy.LigatureText(font, 0x78));
            Assert.Equal("Th", LigatureTextExtractionStrategy.LigatureText("DAAAAA+ZoramldsLat-Bold", 0x7B));

            // Another font, or a glyph that isn't a known ligature: shown as a visible gap, never guessed.
            string unknown = LigatureTextExtractionStrategy.UnknownGlyph.ToString();
            Assert.Equal(unknown, LigatureTextExtractionStrategy.LigatureText("Helvetica", 0x76));
            Assert.Equal(unknown, LigatureTextExtractionStrategy.LigatureText(font, 0x79));
        }

        [Fact]
        public void FillLigatures_ReplacesEachGapInOrder()
        {
            var replacements = new Queue<string>(new[] { "fl", "fl", "fi" });

            Assert.Equal("White flour 5 lb, Vegetable oil 24 fl oz, Hatfield",
                LigatureTextExtractionStrategy.FillLigatures("White \0our 5 lb, Vegetable oil 24 \0 oz, Hat\0eld", replacements));
            Assert.Equal("Stu\uFFFDng", LigatureTextExtractionStrategy.FillLigatures("Stu\0ng", new Queue<string>()));
            Assert.Equal("No gaps", LigatureTextExtractionStrategy.FillLigatures("No gaps", new Queue<string>()));
        }
    }
}
