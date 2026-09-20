using System;

namespace AgilePlanner.Dtos.Planner
{
    public class AddProjectMemberDto
    {
        public Guid UserId { get; set; }

        /// <summary>
        /// 0=Member, 1=Admin.
        /// </summary>
        public int Role { get; set; }
    }

    public class UpdateMemberRoleDto
    {
        /// <summary>
        /// 0=Member, 1=Admin.
        /// </summary>
        public int Role { get; set; }
    }
}
