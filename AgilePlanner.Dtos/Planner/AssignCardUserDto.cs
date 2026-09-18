using System;

namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// Narrow assignment change (board "by assignee" lanes): only the assignee moves.
    /// </summary>
    public class AssignCardUserDto
    {
        /// <summary>
        /// The member to assign, or null to unassign.
        /// </summary>
        public Guid? UserId { get; set; }
    }
}
