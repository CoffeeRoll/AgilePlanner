namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// Hides an inherited card type from a project's pickers, or shows it again. Cards that have the
    /// type keep it.
    /// </summary>
    public class SetCardTypeHiddenDto
    {
        public bool Hidden { get; set; }
    }
}
