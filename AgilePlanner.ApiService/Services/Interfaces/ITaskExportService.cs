using AgilePlanner.ApiService.Repositories.Search;
using AgilePlanner.Dtos.Planner;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    /// <summary>
    /// What set of work an export covers.
    /// </summary>
    public enum TaskExportScopeKind
    {
        /// <summary>
        /// Every item in the project (project settings).
        /// </summary>
        Project,

        /// <summary>
        /// The backlog bucket on the planning tab.
        /// </summary>
        Backlog,

        /// <summary>
        /// One sprint bucket.
        /// </summary>
        Sprint,

        /// <summary>
        /// One epic bucket, including the epic itself so the file stands on its own.
        /// </summary>
        Epic,

        /// <summary>
        /// Everything matching a search, re-run server-side.
        /// </summary>
        Query,
    }

    /// <summary>
    /// The set of work to export, named the way the UI names it.
    /// </summary>
    /// <remarks>
    /// Exporting never requires selecting tasks by hand: every place that already means "this set of
    /// work" - a planning bucket, a search, a project - becomes a scope here.
    ///
    /// The search case is the one to get right. The results page is PAGED, so exporting what is on
    /// screen would produce a file that silently depended on where somebody had scrolled to. The
    /// query travels instead, and the export re-runs it.
    /// </remarks>
    public sealed class TaskExportScope
    {
        public required long ProjectId { get; init; }
        public required TaskExportScopeKind Kind { get; init; }
        public long? SprintId { get; init; }
        public long? EpicId { get; init; }

        /// <summary>
        /// The search, for <see cref="TaskExportScopeKind.Query"/>. Its project scope has
        /// already been narrowed to what the caller may read; its paging is ignored.
        /// </summary>
        public CardSearch? Search { get; init; }
    }

    /// <summary>
    /// Turns a set of work items into a portable document (Specs/ImportExport.md).
    /// </summary>
    public interface ITaskExportService
    {
        /// <summary>
        /// How many items the scope holds, and whether that is within the item cap - what
        /// the export dialog shows before anyone downloads anything.
        /// </summary>
        Task<TaskExportCountDto> CountAsync(TaskExportScope scope);

        /// <summary>
        /// Builds the document. Throws <see cref="Errors.ApiErrorException"/> when the scope
        /// holds more items than an import would accept, because producing a file the product
        /// refuses is worse than refusing to produce it.
        /// </summary>
        Task<TaskExportDocument> ExportAsync(TaskExportScope scope, TaskExportOptionsDto options);
    }
}
