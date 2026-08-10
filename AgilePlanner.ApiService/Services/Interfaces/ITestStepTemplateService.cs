using AgilePlanner.Dtos.TestManagement;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    public interface ITestStepTemplateService
    {
        Task<long?> GetProjectIdAsync(long id);
        Task<IReadOnlyList<TestStepTemplateDto>> GetByProjectAsync(long projectId);
        Task<TestStepTemplateDto> AddAsync(CreateTestStepTemplateDto dto, string createdBy);
        Task<TestStepTemplateDto?> UpdateAsync(long id, UpdateTestStepTemplateDto dto);
        Task<bool> DeleteAsync(long id);
    }
}
