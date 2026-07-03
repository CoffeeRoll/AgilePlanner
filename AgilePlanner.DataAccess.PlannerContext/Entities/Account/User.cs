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

        public ICollection<Project> Projects { get; set; } = [];
    }
}
