using GitBind.Application.Git;
using GitBind.Domain.Bindings;
using GitBind.Domain.Common;
using GitBind.Domain.Services;

namespace GitBind.Application.Bindings;

public sealed partial class BindingService
{
    /// <summary>用户手动刷新时，按读取的姓名/邮箱及项目主机唯一匹配账号，只同步绑定记录。</summary>
    public async Task<Result<Binding>> SynchronizeRecordedBindingAsync(Guid projectId, RepositoryIdentity identity,
        CancellationToken ct = default)
    {
        try
        {
            var project = await _projectRepository.GetByIdAsync(projectId, ct);
            if (project is null) return Result<Binding>.Failure(new DomainError("PROJECT_NOT_FOUND"));
            if (project.IsLocalDirectory)
                return Result<Binding>.Failure(new DomainError("PROJECT_GIT_NOT_INITIALIZED"));
            if (string.IsNullOrWhiteSpace(identity.UserName) || string.IsNullOrWhiteSpace(identity.UserEmail))
                return Result<Binding>.Failure(new DomainError("BINDING_REFRESH_NO_MATCH"));
            var name = identity.UserName.Trim();
            var email = identity.UserEmail.Trim();
            var host = string.IsNullOrWhiteSpace(project.RemoteHost) ? null : project.RemoteHost.Trim().TrimEnd('.');
            Guid? matchedId = null;
            foreach (var account in await _accountRepository.GetAllAsync(ct))
            {
                if (!account.Enabled || !string.Equals(account.GitName.Trim(), name, StringComparison.Ordinal)
                    || !string.Equals(account.GitEmail.Trim(), email, StringComparison.OrdinalIgnoreCase)
                    || (host is not null && !string.Equals(account.Host.Trim().TrimEnd('.'), host, StringComparison.OrdinalIgnoreCase)))
                    continue;
                if (matchedId.HasValue) return Result<Binding>.Failure(new DomainError("BINDING_REFRESH_AMBIGUOUS"));
                matchedId = account.Id;
            }
            if (matchedId is not Guid accountId)
                return Result<Binding>.Failure(new DomainError("BINDING_REFRESH_NO_MATCH"));
            var stored = await _repository.GetByProjectIdAsync(projectId, ct);
            if (stored?.AccountId == accountId) return Result<Binding>.Success(stored);
            // 全局覆盖不能反推项目原绑定，禁止把全局账号批量登记成项目绑定。
            if (_effectiveAccountResolver?.ResolveReason(project) == EffectiveReason.GlobalMode)
                return Result<Binding>.Failure(new DomainError("BINDING_REFRESH_GLOBAL_MODE"));

            // 仅捕获原快照，保留最早的解绑恢复点；绝不调用 Apply/Restore 或 BindAsync。
            await EnsureSnapshotAsync(project, ct);
            var updated = stored is null ? new Binding { ProjectId = projectId } : CopyBinding(stored);
            updated.AccountId = accountId;
            updated.Status = BindingStatus.Active;
            updated.AppliedAt = DateTimeOffset.UtcNow;
            updated.VerifiedAt = null;
            updated.LastTestResult = string.Empty;
            if (stored is null) await _repository.AddAsync(updated, ct);
            else await _repository.UpdateAsync(updated, ct);
            return Result<Binding>.Success(updated);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return Result<Binding>.Failure(new DomainError("BINDING_REFRESH_FAILED"));
        }
    }
}
