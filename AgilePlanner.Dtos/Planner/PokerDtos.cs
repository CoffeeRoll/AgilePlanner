using System;
using System.Collections.Generic;

namespace AgilePlanner.Dtos.Planner
{
    /// <summary>Planning-poker state for one card, from the requesting user's perspective.</summary>
    public class PokerStateDto
    {
        public bool Revealed { get; set; }

        public List<PokerVoterDto> Votes { get; set; } = [];
    }

    public class PokerVoterDto
    {
        public Guid UserId { get; set; }
        public string DisplayName { get; set; } = string.Empty;
        public string? ProfileImageUrl { get; set; }

        /// <summary>Null while hidden (only revealed votes and your own vote carry a value).</summary>
        public int? Points { get; set; }
    }

    public class CastPokerVoteDto
    {
        public int Points { get; set; }
    }
}
