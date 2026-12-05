namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// The work that sits in no container on one level: what the level's page lists as
    /// "No {level}". A story straight in an epic is in no feature, so it counts for the Feature
    /// level, but not for the Epic level.
    /// </summary>
    public class OutsideLevelDto
    {
        public long LevelId { get; set; }
        public int ItemCount { get; set; }
        public int DoneItemCount { get; set; }
        public int TotalPoints { get; set; }
        public int DonePoints { get; set; }
    }
}
