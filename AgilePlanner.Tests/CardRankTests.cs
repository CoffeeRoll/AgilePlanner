using AgilePlanner.ApiService.Services;

namespace AgilePlanner.Tests;

/// <summary>
/// The arithmetic of a card's rank: where a number between two others is, and when there is none.
/// </summary>
public class CardRankTests
{
    [Fact]
    public void Between_two_neighbours_is_halfway()
    {
        Assert.Equal(150, CardRank.Between(100, 200));
        Assert.Equal(101, CardRank.Between(100, 102));
        Assert.Equal(-5, CardRank.Between(-10, 0));
    }

    [Theory]
    [InlineData(100, 101)]
    [InlineData(100, 100)]
    public void Neighbours_that_are_adjacent_or_share_a_rank_leave_no_room(long before, long after)
    {
        Assert.Null(CardRank.Between(before, after));
    }

    [Fact]
    public void With_one_neighbour_missing_the_card_goes_a_gap_beyond_the_other()
    {
        Assert.Equal(1000 - CardRank.Gap, CardRank.Between(null, 1000));
        Assert.Equal(1000 + CardRank.Gap, CardRank.Between(1000, null));
        Assert.Equal(CardRank.Gap, CardRank.Between(null, null));
    }

    [Fact]
    public void Fresh_ranks_start_a_gap_in_and_follow_a_gap_apart()
    {
        Assert.Equal(CardRank.Gap, CardRank.At(0));
        Assert.Equal(3 * CardRank.Gap, CardRank.At(2));
        Assert.Equal(CardRank.Gap, CardRank.After(null));
        Assert.Equal(CardRank.At(2), CardRank.After(CardRank.At(1)));
    }

    /// <summary>
    /// The claim the type makes about itself: sixteen drops into the same spot before the
    /// project has to be ranked afresh.
    /// </summary>
    [Fact]
    public void A_fresh_gap_takes_sixteen_drops_in_the_same_spot()
    {
        long low = CardRank.At(0);
        long high = CardRank.At(1);
        var drops = 0;
        while (CardRank.Between(low, high) is long rank)
        {
            high = rank;
            drops++;
        }

        Assert.Equal(16, drops);
    }
}
