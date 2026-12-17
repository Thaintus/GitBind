using GitBind.Domain.Projects;

namespace GitBind.Application.Projects;

/// <summary>
/// 项目仓储接口。
/// </summary>
public interface IProjectRepository
{
    Task<Project?> GetByIdAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<Project>> GetAllAsync(CancellationToken ct = default);

    async Task<IReadOnlyList<string>> GetRegisteredPathsAsync(Guid? exceptProjectId, CancellationToken ct = default)
        => (await GetAllAsync(ct)).Where(p => p.Id != exceptProjectId).Select(p => p.RepositoryPath).ToArray();

    async Task<int> CountAsync(CancellationToken ct = default) => (await GetAllAsync(ct)).Count;

    Task<Project?> FindByPathAsync(string canonicalPath, CancellationToken ct = default);

    Task AddAsync(Project project, CancellationToken ct = default);

    Task UpdateAsync(Project project, CancellationToken ct = default);

    Task DeleteAsync(Guid id, CancellationToken ct = default);
}
