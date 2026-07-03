namespace AgilePlanner.Dtos.Account
{
    public class UpdateUserDto
    {
        public required string Username { get; set; }

        public required string Email { get; set; }

        public string? FirstName { get; set; }

        public string? LastName { get; set; }

        public string? ProfileImageUrl { get; set; }
    }
}
