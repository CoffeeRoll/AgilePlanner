using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System;
using System.Collections.Generic;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Account
{
    public class User
    {
        public Guid Id { get; set; }

        // Keycloak User ID
        public required string IdentityProviderId { get; set; }

        public required string Email { get; set; }

        public required string Username { get; set; }

        public string? FirstName { get; set; }

        public string? LastName { get; set; }

        public string? ProfileImageUrl { get; set; }

        /// <summary>
        /// Creator permissions (assigned by system admins on the System page).
        /// System admins implicitly hold both regardless of these flags; everyone else
        /// starts with neither.
        /// </summary>
        public bool IsProjectCreator { get; set; }
        public bool IsProgramCreator { get; set; }

        public ICollection<Project> Projects { get; set; } = [];
    }
}
