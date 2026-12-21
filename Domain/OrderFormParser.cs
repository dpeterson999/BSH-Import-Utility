using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

#nullable enable

namespace BSH_Import_Utility.Domain
{
    /// <summary>
    /// Turns the text lines of one order form into label/value lines. iText returns the form one
    /// text line at a time; an item's quantity (when there is one) is usually the line right after
    /// its label. Lines without a value, including section headings, come back with a value of 0,
    /// which the import skips.
    ///
    /// Reads both the form used until December 2026 and the updated form that replaced it (printed
    /// orders in the old layout can still arrive). The updated form differs in ways that matter here:
    /// "Order #" can share a line with the page title or sit apart from its number; the ward and stake
    /// are on two lines; "Storehouse | Pickup location" became separate "Store" and "Pickup Location"
    /// fields; long values and item names wrap onto more lines; and the quantity may share the item's line.
    ///
    /// Picklists made by the storehouse system (from December 2026) differ again from the same order
    /// printed in a browser: the page title, order number, ward and stake come out after page 1's items
    /// instead of first, and a "Pickup Location Address" field follows the pickup location.
    /// </summary>
    public static class OrderFormParser
    {
        private static readonly Regex OrderNumberRegex = new(@"Order #\s*(\d+)", RegexOptions.Compiled);
        private static readonly Regex DigitsOnlyRegex = new(@"^\d+$", RegexOptions.Compiled);

        // Updated form: "Acworth Ward (107581)" then "Cartersville Georgia Stake (485438)".
        private static readonly Regex UnitOnlyLineRegex = new(@"\b(Ward|Branch)\b.*\(\d+\)\s*$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex StakeOnlyLineRegex = new(@"\bStake\b.*\(\d+\)\s*$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // An item's quantity on the same line as its label: "Beef stew 14.4 oz 2", or an adjustment
        // that takes items off another order: "Turkey (whole) ea -1".
        private static readonly Regex TrailingNumberRegex = new(@"^(.*\S)\s+(-?\d+)$", RegexOptions.Compiled);

        // A piece of an item's size left on its own line when the size wraps: "12 fl", "oz".
        private static readonly Regex SizeFragmentRegex = new(
            @"^(\d+(\.\d+)?\s+fl|fl\s+oz|fl|oz\.?|lbs?|ea|pkg|packs?|servings|loaf|roll|doz|gal|head)$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // The number of a wrapped size, alone on its line before its unit: "14.4" then "oz".
        private static readonly Regex SizeNumberRegex = new(@"^\d+(\.\d+)?$", RegexOptions.Compiled);

        private static readonly Regex RepeatedSpacesRegex = new(@"(?<=\S) {2,}(?=\S)", RegexOptions.Compiled);

        private static readonly Regex EndsWithPackCountRegex = new(@"\bof \d+$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>The last word of an item's size, as printed on the form ("14.4 oz", "pkg of 3", "loaf").</summary>
        private static readonly HashSet<string> UnitWords = new(StringComparer.OrdinalIgnoreCase)
        {
            "oz", "oz.", "lb", "lbs", "ea", "pkg", "pack", "packs", "servings", "loaf", "roll", "doz", "gal", "head"
        };

        /// <summary>Field labels at the top of the updated form. A field's value ends where the next label starts.</summary>
        private static readonly string[] HeaderLabels =
        {
            "Order Type", "Recipient", "# in household", "Account number", "Address", "Notify via Text",
            "Notify via Email", "Store", "Pickup Location", "Pickup Location Address", "Filled by",
            "Storehouse Instructions", "Instructions to storehouse and recipient", "Preferred Day",
            "Preferred Time", "Qty"
        };

        private const string NewStoreLabel = "Store";
        private const string NewPickupLocationLabel = "Pickup Location";
        private const string NewPickupAddressLabel = "Pickup Location Address";
        private const string NewNotifyLine = "Notify via Text Notify via Email";
        private const int MaxValueLines = 3;

        private sealed class State
        {
            public bool OrderNumberFound;
            public bool WardFound;
            public bool InItemList;
            public bool PastItemList;
            public string? Store;
            public bool StorehouseAdded;
        }

        public static List<ProcessedLine> Parse(IEnumerable<IReadOnlyList<string>> pages)
        {
            var state = new State();
            var processedLines = new List<ProcessedLine>();

            foreach (var lines in pages)
            {
                // The footer follows the sign-off area on the same page; a picklist's next page starts a new order.
                state.PastItemList = false;

                for (int i = 0; i < lines.Count; i++)
                    ProcessLine(lines, ref i, state, processedLines);
            }

            // Updated form with a Store but no Pickup Location label: the store alone, as the old form had it.
            if (state.Store != null && !state.StorehouseAdded)
                processedLines.Add(new ProcessedLine(ImportConstants.StorehouseLabel, state.Store));

            return processedLines;
        }

        /// <summary>
        /// Turns the line at index into ProcessedLines. When following lines are used as this line's
        /// value, index is advanced past them so they are not read again as labels.
        /// </summary>
        private static void ProcessLine(IReadOnlyList<string> lines, ref int index, State state, List<ProcessedLine> processedLines)
        {
            string line = lines[index];
            string? nextLine = index + 1 < lines.Count ? lines[index + 1] : null;
            string trimmed = line.Trim();

            // The item list starts after the first "Qty Ordered / Qty Filled" heading and ends at the sign-off area.
            if (trimmed.Equals("Filled", StringComparison.OrdinalIgnoreCase))
                state.InItemList = true;
            else if (trimmed.StartsWith("FOR INFORMATION ONLY", StringComparison.OrdinalIgnoreCase))
            {
                state.InItemList = false;
                state.PastItemList = true;
            }

            // iText sometimes merges two adjacent field labels onto one extracted line,
            // especially when the email value is blank.
            // Example: "Notify via Email (address below) Storehouse | Pickup location"
            if (line.IndexOf(ImportConstants.EmailLabel, StringComparison.OrdinalIgnoreCase) >= 0 &&
                line.IndexOf(ImportConstants.StorehouseLabel, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                // Treat email as blank (merged label indicates email field had no value)
                processedLines.Add(new ProcessedLine(ImportConstants.EmailLabel, ""));

                // Treat storehouse value as the next line (typical PDF layout)
                processedLines.Add(new ProcessedLine(ImportConstants.StorehouseLabel, nextLine?.Trim() ?? ""));

                // Consume nextLine (since we used it as the storehouse value)
                index++;
                return;
            }

            if (IsWardLine(line))
            {
                processedLines.Add(new ProcessedLine("Ward", trimmed));
                return;
            }

            // Updated form: the ward or branch and its stake are on two lines; store them as one, like the old form.
            // A browser print puts them at the top; a storehouse picklist puts them after page 1's items.
            if (!state.WardFound &&
                UnitOnlyLineRegex.IsMatch(line) && nextLine != null && StakeOnlyLineRegex.IsMatch(nextLine))
            {
                processedLines.Add(new ProcessedLine("Ward", trimmed + " " + nextLine.Trim()));
                state.WardFound = true;
                index++;
                return;
            }

            if (line.IndexOf("Order #", StringComparison.Ordinal) >= 0 && HandleOrderNumber(line, nextLine, ref index, state, processedLines))
                return;

            if (line.StartsWith("Notify via Text (# below) Notify via Email (address below)"))
            {
                processedLines.Add(new ProcessedLine(ImportConstants.TextLabel, "")); // Always blank

                // Only add the email notify if the nextLine looks like an email
                if (!string.IsNullOrEmpty(nextLine) && IsValidEmail(nextLine!))
                {
                    processedLines.Add(new ProcessedLine(ImportConstants.EmailLabel, nextLine!.Trim()));
                    index++;
                }
                else
                {
                    processedLines.Add(new ProcessedLine(ImportConstants.EmailLabel, ""));
                }
                return;
            }

            // Updated form: the two notify checkboxes have no values and come out as one line.
            if (trimmed.Equals(NewNotifyLine, StringComparison.OrdinalIgnoreCase))
            {
                processedLines.Add(new ProcessedLine("Notify via Text", 0));
                processedLines.Add(new ProcessedLine("Notify via Email", 0));
                return;
            }

            // Updated form: the recipient's name and the order number repeat at the bottom of the last page.
            if (state.PastItemList && line.StartsWith("Recipient", StringComparison.OrdinalIgnoreCase))
            {
                processedLines.Add(new ProcessedLine(line, 0));
                return;
            }

            // Updated form: "Recipient", "Store" and "Pickup Location" are labels on their own line, and a
            // long value wraps onto more lines, up to the next field's label.
            if (trimmed.Equals("Recipient", StringComparison.OrdinalIgnoreCase))
            {
                processedLines.Add(new ProcessedLine("Recipient", ReadFieldValue(lines, ref index)));
                return;
            }

            if (!state.InItemList && !state.PastItemList && trimmed.Equals(NewStoreLabel, StringComparison.OrdinalIgnoreCase))
            {
                processedLines.Add(new ProcessedLine(line, 0));
                state.Store = ReadFieldValue(lines, ref index);
                return;
            }

            // Picklists: the pickup location's street address. Nothing stores it; read it so it isn't taken for other text.
            if (!state.InItemList && trimmed.Equals(NewPickupAddressLabel, StringComparison.OrdinalIgnoreCase))
            {
                processedLines.Add(new ProcessedLine(trimmed, 0));
                ReadFieldValue(lines, ref index);
                return;
            }

            // The old form's "Storehouse | Pickup location" held both, e.g. "Farmington Hills MI STH | Lansing
            // Stake Center", or only the store when the order is picked up there. RouteInfo.StopName uses the
            // same values, so the updated form's two fields are put back together the same way.
            if (trimmed.Equals(NewPickupLocationLabel, StringComparison.OrdinalIgnoreCase))
            {
                string pickup = ReadFieldValue(lines, ref index);
                string storehouse = string.Join(" | ", new[] { state.Store, pickup }.Where(v => !string.IsNullOrEmpty(v)));
                processedLines.Add(new ProcessedLine(ImportConstants.StorehouseLabel, storehouse));
                state.StorehouseAdded = true;
                return;
            }

            if (line.StartsWith("Recipient") ||
                line.StartsWith(ImportConstants.StorehouseLabel) ||
                line.StartsWith(ImportConstants.TextLabel) ||
                line.StartsWith(ImportConstants.EmailLabel))
            {
                // Header fields on the old form: the value is the next line.
                string value = nextLine?.Trim() ?? "";
                index++;

                processedLines.Add(new ProcessedLine(NormalizeLabel(line), value));
                return;
            }

            if (state.InItemList && TryReadWrappedItem(lines, ref index, processedLines))
                return;

            // An item with a quantity: the quantity is the next line. If an item had no quantity
            // and the next item's label were only a number, the two would be paired; no current
            // label is a bare number.
            if (int.TryParse(nextLine?.Trim(), out int nextValue) && nextValue != 0)
            {
                processedLines.Add(new ProcessedLine(ItemLabel(line, state), nextValue));
                index++;
                return;
            }

            // Updated form: the quantity may be on the item's own line, after its size.
            if (state.InItemList && TrySplitTrailingQuantity(trimmed, out string itemLabel, out int quantity))
            {
                processedLines.Add(new ProcessedLine(ItemLabel(itemLabel, state), quantity));
                return;
            }

            processedLines.Add(new ProcessedLine(ItemLabel(line, state), 0));
        }

        /// <summary>
        /// An item's label with doubled spaces made single. The updated form prints some names with two
        /// spaces before the size ("Applesauce  26.5 oz"); the old form never did, so its labels don't change.
        /// </summary>
        private static string ItemLabel(string line, State state) =>
            state.InItemList ? RepeatedSpacesRegex.Replace(line, " ") : line;

        /// <summary>
        /// Reads the order number from a line containing "Order #". Only the first one counts: every page
        /// of the old form repeats it, and the updated form repeats it at the bottom of the last page.
        /// Returns true when the line was used up.
        /// </summary>
        private static bool HandleOrderNumber(string line, string? nextLine, ref int index, State state, List<ProcessedLine> processedLines)
        {
            if (!state.OrderNumberFound)
            {
                // "Order #0430324139", alone or after the page title.
                var match = OrderNumberRegex.Match(line);
                if (match.Success)
                {
                    processedLines.Add(new ProcessedLine(ImportConstants.OrderNumberColumn, match.Groups[1].Value));
                    state.OrderNumberFound = true;
                    return true;
                }

                // "Order #" with the number on the next line.
                if (line.TrimEnd().EndsWith("Order #", StringComparison.Ordinal) &&
                    nextLine != null && DigitsOnlyRegex.IsMatch(nextLine.Trim()))
                {
                    processedLines.Add(new ProcessedLine(ImportConstants.OrderNumberColumn, nextLine.Trim()));
                    state.OrderNumberFound = true;
                    index++;
                    return true;
                }

                // Old form: "Order #" opens the line but no number followed it.
                if (line.StartsWith("Order #", StringComparison.Ordinal))
                {
                    processedLines.Add(new ProcessedLine(ImportConstants.OrderNumberColumn, line.Substring(6).TrimStart('#')));
                    state.OrderNumberFound = true;
                    return true;
                }

                return false;
            }

            // A later repeat is page furniture: "Order #" with its number on the next line, or merged
            // with other text (the page title, or the recipient in the footer).
            if (line.TrimEnd().EndsWith("Order #", StringComparison.Ordinal) &&
                nextLine != null && DigitsOnlyRegex.IsMatch(nextLine.Trim()))
            {
                processedLines.Add(new ProcessedLine(line, 0));
                index++;
                return true;
            }

            if (!line.StartsWith("Order #", StringComparison.Ordinal))
            {
                processedLines.Add(new ProcessedLine(line, 0));
                return true;
            }

            // Old form: every page repeats "Order #0430324139"; it goes through like any other line, as before.
            return false;
        }

        /// <summary>
        /// The value of an updated-form field whose label is on the line at index: the following lines
        /// up to the next field's label, joined with spaces. Blank when the next line is a label.
        /// </summary>
        private static string ReadFieldValue(IReadOnlyList<string> lines, ref int index)
        {
            var parts = new List<string>();
            while (parts.Count < MaxValueLines && index + 1 < lines.Count && !IsHeaderLabelLine(lines[index + 1]))
            {
                string part = lines[index + 1].Trim();
                if (part.Length > 0)
                    parts.Add(part);
                index++;
            }
            return string.Join(" ", parts);
        }

        /// <summary>
        /// True when the line is made up only of field labels: "Filled by", or labels whose fields were
        /// blank and so came out together, like "Store Pickup Location Filled by". A value that merely
        /// starts like a label ("Storehouse West") is not one.
        /// </summary>
        private static bool IsHeaderLabelLine(string line)
        {
            string rest = line.Trim();
            if (rest.Length == 0)
                return false;

            while (rest.Length > 0)
            {
                string? label = HeaderLabels
                    .Where(l => rest.StartsWith(l, StringComparison.OrdinalIgnoreCase) &&
                                (rest.Length == l.Length || rest[l.Length] == ' '))
                    .OrderByDescending(l => l.Length)
                    .FirstOrDefault();
                if (label == null)
                    return false;
                rest = rest.Substring(label.Length).TrimStart();
            }
            return true;
        }

        /// <summary>
        /// An item whose name or size wrapped, which iText returns as the name's lines followed by the
        /// size's lines: "Shampoo (with" / "Conditioner)" / "12 fl" / "oz", or "Chicken flavored rotini" /
        /// "soup" / "14.4" / "oz". Joins them into one label, "Shampoo (with Conditioner) 12 fl oz", and
        /// reads its quantity from the line after.
        /// Only tried for a line that doesn't already end with a size; the name may take one more line.
        /// </summary>
        private static bool TryReadWrappedItem(IReadOnlyList<string> lines, ref int index, List<ProcessedLine> processedLines)
        {
            string first = lines[index].Trim();
            if (first.Length == 0 || EndsWithSize(first) || IsFragmentOrNumber(first) || IsSizeStart(lines, index))
                return false;

            int end = index + 1;
            // At most one more line of the name.
            if (end < lines.Count && !IsFragmentOrNumber(lines[end]) && !IsSizeStart(lines, end) && !EndsWithSize(lines[end].Trim()))
                end++;

            if (end >= lines.Count || !(SizeFragmentRegex.IsMatch(lines[end].Trim()) || IsSizeStart(lines, end)))
                return false;

            while (end + 1 < lines.Count && SizeFragmentRegex.IsMatch(lines[end + 1].Trim()))
                end++;

            string label = Regex.Replace(string.Join(" ", lines.Skip(index).Take(end - index + 1).Select(l => l.Trim())), @"\s+", " ");
            index = end;

            string? next = index + 1 < lines.Count ? lines[index + 1] : null;
            if (int.TryParse(next?.Trim(), out int quantity) && quantity != 0)
            {
                processedLines.Add(new ProcessedLine(label, quantity));
                index++;
            }
            else
            {
                processedLines.Add(new ProcessedLine(label, 0));
            }
            return true;
        }

        /// <summary>
        /// True when the line is only a number and the next line is a unit ("14.4" then "oz"): the start of a
        /// wrapped size. A number followed by anything else is a quantity.
        /// </summary>
        private static bool IsSizeStart(IReadOnlyList<string> lines, int index) =>
            index + 1 < lines.Count &&
            SizeNumberRegex.IsMatch(lines[index].Trim()) &&
            SizeFragmentRegex.IsMatch(lines[index + 1].Trim()) &&
            !SizeNumberRegex.IsMatch(lines[index + 1].Trim());

        private static bool IsFragmentOrNumber(string line)
        {
            string trimmed = line.Trim();
            return SizeFragmentRegex.IsMatch(trimmed) || DigitsOnlyRegex.IsMatch(trimmed);
        }

        /// <summary>
        /// Splits "Beef stew 14.4 oz 2" into "Beef stew 14.4 oz" and 2. Only when the number follows a
        /// unit word, so "Hamburger buns pkg of 8" (not ordered) keeps its 8 and dates are left alone.
        /// A negative quantity ("Turkey (whole) ea -1") is kept as it is; the import refuses such orders.
        /// </summary>
        private static bool TrySplitTrailingQuantity(string line, out string label, out int quantity)
        {
            label = line;
            quantity = 0;

            var match = TrailingNumberRegex.Match(line);
            if (!match.Success || !int.TryParse(match.Groups[2].Value, out int value) || value == 0)
                return false;

            // "pkg of 8 2": the rest still ends with a size, so the 2 is the quantity.
            // "pkg of 8": the rest ends with "of", so the 8 is part of the size.
            string rest = match.Groups[1].Value;
            if (!EndsWithSize(rest))
                return false;

            label = rest;
            quantity = value;
            return true;
        }

        /// <summary>True when text ends with an item size: a unit word ("14.4 oz", "loaf") or a pack count ("pkg of 8").</summary>
        public static bool EndsWithSize(string text)
        {
            string trimmed = text.Trim();
            if (trimmed.Length == 0)
                return false;
            if (EndsWithPackCountRegex.IsMatch(trimmed))
                return true;
            int lastSpace = trimmed.LastIndexOf(' ');
            string lastWord = lastSpace < 0 ? trimmed : trimmed.Substring(lastSpace + 1);
            return UnitWords.Contains(lastWord);
        }

        private static string NormalizeLabel(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return "";

            raw = raw.Trim();

            if (raw.StartsWith(ImportConstants.EmailLabel, StringComparison.OrdinalIgnoreCase)) return ImportConstants.EmailLabel;
            if (raw.StartsWith(ImportConstants.StorehouseLabel, StringComparison.OrdinalIgnoreCase)) return ImportConstants.StorehouseLabel;
            if (raw.StartsWith(ImportConstants.TextLabel, StringComparison.OrdinalIgnoreCase)) return ImportConstants.TextLabel;

            if (raw.StartsWith("Recipient", StringComparison.OrdinalIgnoreCase)) return "Recipient";
            if (raw.StartsWith("Ward", StringComparison.OrdinalIgnoreCase)) return "Ward";

            return raw;
        }

        private static readonly Regex EmailRegex = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static bool IsValidEmail(string input) => EmailRegex.IsMatch(input);

        /// <summary>
        /// The unit line under the order number, e.g. "Pontiac Branch (Spanish) (48305) Grand Blanc
        /// Michigan Stake (510114)": a ward or branch plus its stake, or a Community Service
        /// Organization. It has no label of its own on the form.
        /// </summary>
        private static bool IsWardLine(string line)
        {
            if (string.IsNullOrWhiteSpace(line))
                return false;

            return
                (
                    (
                        line.IndexOf("Ward", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        line.IndexOf("Branch", StringComparison.OrdinalIgnoreCase) >= 0
                    )
                    &&
                    line.IndexOf("Stake", StringComparison.OrdinalIgnoreCase) >= 0
                )
                ||
                line.IndexOf("Community Service Organization", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
