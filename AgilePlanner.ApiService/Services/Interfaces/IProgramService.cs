using AgilePlanner.Dtos.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    public interface IProgramService
    {
        /// <summary>
        /// Direct children (projects and programs) of a program.
        /// </summary>
        Task<IReadOnlyList<ProjectDto>> GetChildrenAsync(long programId);

        /// <summary>
        /// Parents a project/program under a program. Throws
        /// InvalidOperationException with a user-presentable reason on rule violations
        /// (not a program, child already parented, cycle).
        /// </summary>
        Task AttachChildAsync(long programId, long childProjectId);

        /// <summary>
        /// Removes the parent link; false when the child wasn't under this program.
        /// </summary>
        Task<bool> DetachChildAsync(long programId, long childProjectId);

        /// <summary>
        /// The program's master timeline with task-based progress rollups; null when
        /// the id isn't a Program.
        /// </summary>
        Task<ProgramTimelineDto?> GetTimelineAsync(long programId);

        /// <summary>
        /// Per-child-project health rollup (tasks/epics/milestones, overdue counts);
        /// null when the id isn't a Program.
        /// </summary>
        Task<ProgramReportDto?> GetReportAsync(long programId);
    }
}
