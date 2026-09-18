namespace AgilePlanner.Dtos.Account
{
    /// <summary>
    /// Self-service profile edits (username/email stay owned by Keycloak).
    /// </summary>
    public class UpdateProfileDto
    {
        public string? FirstName { get; set; }

        public string? LastName { get; set; }

        /// <summary>
        /// Small data-URL (data:image/...;base64,...) for the avatar.
        /// </summary>
        public string? ProfileImageUrl { get; set; }
    }
}
