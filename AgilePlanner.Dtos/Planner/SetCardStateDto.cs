namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// Sets only a card's workflow state - the narrow state-only update (used to check a
    /// subtask off without a full-replace update).
    /// </summary>
    public class SetCardStateDto
    {
        public string State { get; set; } = string.Empty;
    }
}
