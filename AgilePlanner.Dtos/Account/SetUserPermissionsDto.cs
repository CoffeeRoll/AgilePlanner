namespace AgilePlanner.Dtos.Account
{
    /// <summary>
    /// System-admin assignment of a user's creator permissions.
    /// </summary>
    public class SetUserPermissionsDto
    {
        public bool IsProjectCreator { get; set; }
        public bool IsProgramCreator { get; set; }
    }
}
