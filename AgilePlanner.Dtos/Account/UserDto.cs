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

        /// <summary>
        /// True when the caller holds the Keycloak realm role "admin" (set only on
        /// the /users/me response - it describes the requesting principal, not the row).
        /// </summary>
        public bool IsSystemAdmin { get; set; }

        /// <summary>
        /// Creator permissions, assigned by system admins on the System page.
        /// System admins implicitly hold both.
        /// </summary>
        public bool IsProjectCreator { get; set; }
        public bool IsProgramCreator { get; set; }

        public List<long> AssignedProjectIds { get; set; } = [];
    }
}
