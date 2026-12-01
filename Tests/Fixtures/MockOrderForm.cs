using iText.IO.Font.Constants;
using iText.Kernel.Font;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace BSH_Import_Utility.Tests.Fixtures
{
    /// <summary>
    /// How a mock draws the parts of the updated form that the church's sample didn't show.
    /// OrderNumberApart: "Order #" and the number are drawn separately (else "Order #0473748516").
    /// QuantityOnItemLine: the quantity shares the item's baseline (else it sits a little lower, like the old form).
    /// OrderNumberInHeader: false leaves it out of the page header, so only the footer has it.
    /// </summary>
    public record MockLayout(bool OrderNumberApart, bool QuantityOnItemLine, bool OrderNumberInHeader = true);

    /// <summary>
    /// Draws a filled-in order on the updated Bishop's Order Form (effective December 2026), copying the
    /// layout and field order of the church's blank sample: header fields drawn label-then-value, items in
    /// three columns that flow onto a second page, long names and sizes wrapped onto two lines, and the
    /// recipient and order number repeated at the bottom of the last page. Only text is drawn; no lines,
    /// boxes or logo. The recipient and address are made up.
    /// </summary>
    public static class MockOrderForm
    {
        public const string OrderNumber = "0473748516";
        public const string Ward = "Acworth Ward (107581) Cartersville Georgia Stake (485438)";
        public const string Recipient = "Sample, Tamra";
        public const string Store = "Marietta Georgia BSH";
        public const string PickupLocation = "Acworth Ward Building";
        public const string Storehouse = Store + " | " + PickupLocation;

        private record Item(string Name, string Size, int Qty);
        private record Section(string Title, Item[] Items);

        private static Item I(string name, string size, int qty = 0) => new(name, size, qty);

        // '|' marks where a wrapped name or size breaks onto its second line.
        private static readonly Section[][] Page1 =
        {
            new[] {
                new Section("Canned Meats", new[] { I("Fully cooked beef (canned)", "14.4 oz"), I("Beef stew", "14.4 oz", 2), I("Chili", "14.4 oz"), I("Pork and beans", "14.8 oz"), I("Tuna", "5 oz", 4), I("Chicken breast pieces", "12.5 oz") }),
                new Section("Canned Soups", new[] { I("Chicken rotini soup", "14.4 oz"), I("Cream of chicken soup", "14.5 oz"), I("Cream of mushroom soup", "14.5 oz", 1), I("Tomato soup", "14.4 oz") }),
                new Section("Canned Fruits", new[] { I("Applesauce", "26.5 oz"), I("Peaches", "29 oz", 2), I("Pears", "29 oz") }),
                new Section("Canned Vegetables", new[] { I("Corn", "14.4 oz"), I("Green beans", "14.4 oz", 3), I("Spaghetti sauce", "27.7 oz"), I("Tomato sauce", "14.4 oz"), I("Diced tomatoes", "28 oz") }),
                new Section("Drinks", new[] { I("Hot cocoa", "26 servings"), I("Powdered milk", "27 servings", 1) }) },
            new[] {
                new Section("Jams and Condiments", new[] { I("Black olives", "6 oz"), I("Ketchup", "24 oz"), I("Honey", "12 oz"), I("Raspberry jam", "20.5 oz"), I("Strawberry jam", "20.5 oz", 1), I("Mustard", "10.5 oz"), I("Pancake syrup", "20.4 fl oz"), I("Peanut butter", "16 oz", 1), I("Mayo", "15 oz"), I("Ranch dressing", "16 oz"), I("Salsa", "26.5 oz") }),
                new Section("Sugars", new[] { I("Brown sugar", "2 lb"), I("Granulated sugar", "4 lb", 1), I("Powdered sugar", "2 lb") }),
                new Section("Flours", new[] { I("Pancake mix", "4 lb"), I("White flour", "10 lb", 1) }),
                new Section("Pastas", new[] { I("Macaroni", "16 oz"), I("Macaroni and cheese", "7 oz", 3), I("Ribbon pasta", "16 oz"), I("Spaghetti", "16 oz", 2) }),
                new Section("Cereals", new[] { I("Rolled oats", "32 oz"), I("Honey nut o's", "24.5 oz", 1), I("Raisin bran", "22 oz") }) },
            new[] {
                new Section("Personal Products", new[] { I("Women's deodorant", "ea"), I("Hand soap", "pkg of 3"), I("Disposable razor", "ea"), I("Sanitary napkins", "pkg of 24"), I("Shampoo (with |Conditioner)", "12 fl|oz", 1), I("Shaving cream", "10 oz."), I("Tampons, regular", "pkg of 32"), I("Tampons, super", "pkg of 32"), I("Toilet paper", "pkg of 4", 2), I("Adult toothbrush", "ea"), I("Child toothbrush", "ea"), I("Toothpaste", "4 oz", 1) }),
                new Section("Fresh Fruits", new[] { I("Apples", "bag, abt 4 lb", 1), I("Bananas", "bag, abt 3 lb"), I("Grapes", "bag, abt 2 lb"), I("Oranges", "bag, abt 4 lb") }),
                new Section("Fresh Vegetables", new[] { I("Cucumbers", "ea"), I("Lettuce", "head"), I("Bell peppers", "bag, abt 1 lb"), I("Broccoli", "bag, abt 1 lb"), I("Carrots", "bag, abt 2 lb"), I("Onions", "bag, abt 3 lb"), I("Potatoes", "bag, abt 5 lb", 1), I("Tomatoes", "bag, abt 2 lb") }) },
        };

        private static readonly Section[][] Page2 =
        {
            new[] {
                new Section("Desserts", new[] { I("Strawberry gelatin", "8 servings"), I("Chocolate pudding", "6 servings", 2), I("Vanilla pudding", "6 servings"), I("Chocolate cake mix", "18.2 oz"), I("Yellow cake mix", "18.2 oz") }),
                new Section("Seasonings", new[] { I("Cinnamon", "2.37 oz"), I("Black pepper", "2.2 oz"), I("Salt", "26 oz", 1), I("Vanilla extract", "4 fl oz") }),
                new Section("Beans, Rice, and Potatoes", new[] { I("Black beans (canned)", "14.8 oz"), I("White beans (canned)", "14.8 oz"), I("Pinto beans (dry)", "16 oz", 1), I("Refried beans (dehydrated)", "2 lb"), I("Instant potatoes", "28 oz"), I("Rice", "32 oz", 2) }),
                new Section("Cooking Products", new[] { I("Baking powder", "8.1 oz"), I("Baking soda", "12 oz"), I("Canned milk", "12 fl oz"), I("Raisins", "16 oz"), I("Vegetable oil", "24 fl oz", 1), I("Yeast", "3 packs") }) },
            new[] {
                new Section("Baby Products", new[] { I("Baby cereal", "16 oz"), I("Baby formula", "12.4 oz"), I("Diapers, size 2 (12-18 lbs)", "pack", 1), I("Diapers, 8-14 lb", "pkg of 50"), I("Baby wipes", "pkg of 80", 1) }),
                new Section("Household Products", new[] { I("Aluminum foil", "roll"), I("Liquid bleach", "43 fl oz"), I("Liquid dish soap", "22 fl oz", 1), I("Automatic dishwasher |liquid", "42 fl|oz", 1), I("Laundry detergent", "50 fl oz"), I("Plastic wrap", "roll") }) },
            new[] {
                new Section("Dairy and Eggs", new[] { I("Butter", "1 lb"), I("Cheddar cheese", "1 lb", 1), I("Eggs", "doz", 1), I("Milk, Whole", "gal", 2), I("2% milk", "gal"), I("Sour cream", "16 oz") }),
                new Section("Meats (ordered by lb)", new[] { I("Franks", "1 lb"), I("Ground beef", "1 lb", 3), I("Pork sausage", "1 lb") }),
                new Section("Meats (ordered by pkg)", new[] { I("Beef roast", "3.75 lb pkg"), I("Chicken", "3 lb pkg", 1), I("Sliced ham", "2 lb pkg") }),
                new Section("Breads", new[] { I("Whole wheat bread", "loaf"), I("White bread", "loaf", 1), I("Hamburger buns", "pkg of 8"), I("Hot dog buns", "pkg of 8", 2), I("Tortillas, White", "pkg of 10", 1) }) },
        };

        private static IEnumerable<Item> AllItems => Page1.Concat(Page2).SelectMany(c => c).SelectMany(s => s.Items);

        private static string Label(Item item) =>
            Regex.Replace(item.Name.Replace('|', ' ') + " " + item.Size.Replace('|', ' '), @"\s+", " ").Trim();

        /// <summary>Each item's label as the parser should read it, with the quantity drawn (0 when not ordered).</summary>
        public static Dictionary<string, int> ExpectedItems() => AllItems.ToDictionary(Label, i => i.Qty);

        /// <summary>The section heading each item is listed under.</summary>
        public static Dictionary<string, string> ExpectedSections() =>
            Page1.Concat(Page2).SelectMany(c => c).SelectMany(s => s.Items.Select(i => (Label(i), s.Title)))
                 .ToDictionary(p => p.Item1, p => p.Title);

        public static void Write(string path, MockLayout layout)
        {
            using var pdf = new PdfDocument(new PdfWriter(path));
            var regular = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
            var bold = PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD);

            void Text(PdfCanvas canvas, PdfFont font, float size, float x, float y, string s) =>
                canvas.BeginText().SetFontAndSize(font, size).MoveText(x, y).ShowText(s).EndText();

            // ---------- page 1: header ----------
            var p1 = new PdfCanvas(pdf.AddNewPage(PageSize.LETTER));
            Text(p1, bold, 9, 143, 762, "Bishop's Order for Food and Supplies");
            if (layout.OrderNumberInHeader)
            {
                if (layout.OrderNumberApart) { Text(p1, regular, 8, 366, 762, "Order #"); Text(p1, bold, 9, 366, 750, OrderNumber); }
                else Text(p1, regular, 8, 366, 762, "Order #" + OrderNumber);
            }
            Text(p1, regular, 8, 143, 745, "Acworth Ward"); Text(p1, regular, 8, 430, 745, "(107581)");
            Text(p1, regular, 8, 143, 730, "Cartersville Georgia Stake"); Text(p1, regular, 8, 430, 730, "(485438)");

            void Field(float x, float y, string label, string value)
            {
                Text(p1, bold, 9, x, y, label);
                if (value.Length > 0) Text(p1, regular, 9, x, y - 16, value);
            }
            Field(27, 700, "Order Type", "Food & Supplies");
            Field(107, 700, "Recipient", Recipient);
            Field(430, 700, "# in household", "4");
            Field(510, 700, "Account number", "123456");
            Field(27, 655, "Address", "123 Main St, Acworth GA 30101");
            Field(330, 655, "Notify via Text", "");
            Field(450, 655, "Notify via Email", "");
            Field(27, 612, "Store", Store);
            Field(277, 612, "Pickup Location", PickupLocation);
            Field(525, 612, "Filled by", "");
            Field(27, 572, "Storehouse Instructions", "Please call when you arrive");
            Field(27, 512, "Preferred Day", "Tuesday, December 2, 2026");
            Field(313, 512, "Preferred Time", "10:00 AM");

            // ---------- item columns ----------
            void Columns(PdfCanvas canvas, Section[][] columns, float top, bool qtyHeadings)
            {
                for (int c = 0; c < columns.Length; c++)
                {
                    float x = 22 + c * 190, y = top;
                    bool first = true;
                    foreach (var section in columns[c])
                    {
                        Text(canvas, bold, 8, x + 2, y, section.Title);
                        if (first && qtyHeadings)
                        {
                            Text(canvas, regular, 5, x + 145, y + 4, "Qty"); Text(canvas, regular, 5, x + 142, y - 2, "Ordered");
                            Text(canvas, regular, 5, x + 172, y + 4, "Qty"); Text(canvas, regular, 5, x + 172, y - 2, "Filled");
                        }
                        first = false;
                        y -= 14;
                        foreach (var item in section.Items)
                        {
                            var names = item.Name.Split('|');
                            var sizes = item.Size.Split('|');
                            for (int k = 0; k < names.Length; k++) Text(canvas, regular, 8, x + 2, y - k * 11, names[k]);
                            for (int k = 0; k < sizes.Length; k++) Text(canvas, regular, 8, x + 136 - regular.GetWidth(sizes[k], 8), y - k * 11, sizes[k]);
                            if (item.Qty > 0) Text(canvas, regular, 8, x + 150, layout.QuantityOnItemLine ? y : y - 3, item.Qty.ToString());
                            y -= 14 + (names.Length - 1) * 11;
                        }
                    }
                }
            }
            Columns(p1, Page1, 470, qtyHeadings: true);

            // ---------- page 2: more items, sign-off area, footer ----------
            var p2 = new PdfCanvas(pdf.AddNewPage(PageSize.LETTER));
            Columns(p2, Page2, 760, qtyHeadings: false);
            Text(p2, bold, 6, 22, 360, "FOR INFORMATION ONLY");
            string[] stages = { "Initiated", "Prepared", "Approved", "In progress", "Received by" };
            for (int s = 0; s < stages.Length; s++)
            {
                Text(p2, regular, 6, 24 + s * 113, 350, stages[s]);
                if (s < 4) { Text(p2, regular, 6, 24 + s * 113, 340, "24 Nov 2026"); Text(p2, regular, 6, 24 + s * 113, 332, "Lee, Pat"); }
            }
            Text(p2, bold, 10, 24, 305, "Recipient"); Text(p2, bold, 10, 82, 305, Recipient);
            if (layout.OrderNumberApart) { Text(p2, bold, 10, 460, 305, "Order #"); Text(p2, bold, 10, 505, 305, OrderNumber); }
            else Text(p2, bold, 10, 460, 305, "Order #" + OrderNumber);
            Text(p2, regular, 6, 22, 290, "Printed on 24 Nov 2026");
            Text(p2, regular, 6, 420, 290, "c 2026 by Intellectual Reserve, Inc. All rights reserved.");
        }
    }
}
