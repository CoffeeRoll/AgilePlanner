using AgilePlanner.Dtos.Planner;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    /// <summary>
    /// Puts a portable document back into a project (Specs/ImportExport.md).
    /// </summary>
    /// <remarks>
    /// Two calls rather than one, and the split is the safety story: <see cref="PreviewAsync"/>
    /// resolves the whole file against the target and writes nothing, so a person sees what will
    /// happen before it does. <see cref="ImportAsync"/> resolves it the same way - the same code -
    /// and then applies it.
    /// </remarks>
    public interface ITaskImportService
    {
        /// <summary>
        /// What this file would do to this project. Writes nothing.
        /// </summary>
        /// <remarks>
        /// Takes the decisions too, so changing one (create that sprint, replace that item) and
        /// asking again shows the consequence rather than requiring a leap of faith.
        /// </remarks>
        Task<ImportPreviewDto> PreviewAsync(
            long projectId, TaskExportDocument document, ImportDecisionsDto decisions);

        /// <summary>
        /// Applies it. Throws <see cref="System.InvalidOperationException"/> when the file cannot be
        /// imported at all - the same conditions the preview reports as blockers.
        /// </summary>
        /// <param name="importedBy">The caller's display name. Items keep their original author as
        /// text; this is who is doing the importing, which is what the audit trail records.</param>
        Task<ImportResultDto> ImportAsync(
            long projectId, TaskExportDocument document, ImportDecisionsDto decisions, string importedBy);
    }
}
