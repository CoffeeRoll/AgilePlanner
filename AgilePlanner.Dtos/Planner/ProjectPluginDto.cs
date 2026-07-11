namespace AgilePlanner.Dtos.Planner
{
    /// <summary>One system-enabled plugin's availability for a specific project.</summary>
    public class ProjectPluginDto
    {
        public string Name { get; set; } = string.Empty;

        /// <summary>False when this project turned the plugin off in project settings.</summary>
        public bool Enabled { get; set; }
    }
}
