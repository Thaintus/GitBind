using GitBind.Domain.Common;
using GitBind.Domain.Projects;

namespace GitBind.Application.Projects;

public interface IProjectGroupRepository
{
    Task<IReadOnlyList<ProjectGroup>> GetAllAsync(CancellationToken ct = default);
    Task<IReadOnlyDictionary<Guid, Guid>> GetMembershipsAsync(CancellationToken ct = default);
    Task<Result> SaveAsync(ProjectGroup group, bool create, CancellationToken ct = default);
    Task<Result> DeleteAsync(Guid id, CancellationToken ct = default);
    Task<Result> AssignAsync(Guid projectId, Guid? groupId, CancellationToken ct = default);
}
