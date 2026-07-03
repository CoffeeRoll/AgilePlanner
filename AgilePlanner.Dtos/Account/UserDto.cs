using System;
using System.Collections.Generic;

namespace AgilePlanner.Dtos.Account
{
    public class UserDto
    {
        public Guid Id { get; set; }

        public string IdentityProviderId { get; set; } = default!;

        public string Username { get; set; } = default!;

        public string Email { get; set; } = default!;

        public string? FirstName { get; set; }

        public string? LastName { get; set; }

        public string? ProfileImageUrl { get; set; }

        public List<long> AssignedProjectIds { get; set; } = [];
    }
}
