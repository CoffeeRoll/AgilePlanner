using System;

namespace AgilePlanner.Dtos.Planner
{
    public class ProjectMemberDto
    {
        public long ProjectId { get; set; }
        public Guid UserId { get; set; }
        public string Username { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string? ProfileImageUrl { get; set; }

        /// <summary>
        /// 0=Member, 1=Admin.
        /// </summary>
        public int Role { get; set; }
    }
}
