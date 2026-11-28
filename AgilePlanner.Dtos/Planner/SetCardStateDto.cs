namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// Sets only a card's workflow state - the narrow state-only update, which leaves every other
    /// field as it is.
    /// </summary>
    public class SetCardStateDto
    {
        public string State { get; set; } = string.Empty;
    }
}
