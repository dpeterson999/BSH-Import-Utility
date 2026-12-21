using BSH_Import_Utility.Services;
using System.Collections.Generic;
using Xunit;

namespace BSH_Import_Utility.Tests
{
    /// <summary>Which pages of a picklist make up each order.</summary>
    public class PdfSplitServiceTests
    {
        private static List<(int First, int Last)> Ranges(int startPage, int totalPages, int[] markers, params int[] blanks) =>
            PdfSplitService.OrderPageRanges(startPage, totalPages, new HashSet<int>(markers), new HashSet<int>(blanks));

        [Fact]
        public void WithoutMarkers_EveryOrderIsTwoPages()
        {
            // Picklists made before December 2026: summary pages, then two-page orders.
            Assert.Equal(new[] { (3, 4), (5, 6), (7, 8) }, Ranges(3, 8, new int[0]));
        }

        [Fact]
        public void WithoutMarkers_AnOddLastPageIsAnOrderOnItsOwn()
        {
            Assert.Equal(new[] { (1, 2), (3, 3) }, Ranges(1, 3, new int[0]));
        }

        [Fact]
        public void WithMarkers_EachMarkedPageStartsAnOrder()
        {
            // The 17 Dec 2026 picklist: summary, blank, bulk sheet (3 pages), blank, then orders from page 7.
            Assert.Equal(new[] { (7, 8), (9, 10), (11, 12) }, Ranges(7, 12, new[] { 1, 3, 7, 9, 11 }, 2, 6));
        }

        [Fact]
        public void WithMarkers_OrdersOfOneOrThreePagesStayTogether_AndPaddingIsLeftOut()
        {
            // A three-page order padded with a blank page, then a one-page order padded the same way.
            Assert.Equal(new[] { (7, 9), (11, 11), (13, 14) },
                Ranges(7, 14, new[] { 7, 11, 13 }, 10, 12));
        }

        [Fact]
        public void WithMarkers_TheFirstOrderStartsWhereTheCallerFoundIt()
        {
            Assert.Equal(new[] { (7, 8), (9, 10) }, Ranges(7, 10, new[] { 9 }));
        }

        [Fact]
        public void WithMarkers_AnAllBlankOrderKeepsItsFirstPage()
        {
            Assert.Equal(new[] { (7, 7), (9, 10) }, Ranges(7, 10, new[] { 7, 9 }, 7, 8));
        }
    }
}
