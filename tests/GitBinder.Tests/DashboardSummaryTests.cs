using GitBinder.Desktop.ViewModels;
using GitBinder.Domain.Accounts;
using GitBinder.Infrastructure;
using GitBinder.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace GitBinder.Tests;

public sealed class DashboardSummaryTests
{
    [Fact]
    public async Task Dashboard_ReadsOnlyCountsAndEnabledDefaultDisplayName()
    {
        var path = Path.Combine(Path.GetTempPath(), $"gitbinder-dashboard-{Guid.NewGuid():N}.db");
        var db = new DatabaseContext(path);
        using var connection = db.OpenConnection();
        try
        {
            new DatabaseInitializer(db).Initialize();
            var accounts = new AccountRepository(db);
            var dashboard = new DashboardViewModel(accounts, new ProjectRepository(db), new BindingRepository(db));
            await dashboard.LoadAsync();
            Assert.Equal((0, 0, 0, ""), Values());

            await accounts.AddAsync(new Account { Alias = "disabled", IsDefault = true, Enabled = false });
            await dashboard.LoadAsync();
            Assert.Equal((1, 0, 0, ""), Values());

            var account = new Account { Alias = "  ", Username = "fallback", IsDefault = true };
            await accounts.AddAsync(account);
            // 统计不应解析无关的实体字段，使用非 GUID 标识及非时间戳值检测全量映射回归。
            using var command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO accounts (id, alias, created_at, updated_at) VALUES ('other', 'other', '', '');
                INSERT INTO projects (id, created_at, updated_at) VALUES ('p1', '', ''), ('p2', '', '');
                INSERT INTO bindings (id, project_id, account_id, applied_at) VALUES ('b', 'p1', 'other', '');
                """;
            await command.ExecuteNonQueryAsync();
            await dashboard.LoadAsync();
            Assert.Equal((3, 2, 1, "fallback"), Values());

            account.Alias = "renamed";
            await accounts.UpdateAsync(account);
            await dashboard.LoadAsync();
            Assert.Equal((3, 2, 1, "renamed"), Values());

            (int, int, int, string) Values() => (dashboard.AccountCount, dashboard.ProjectCount,
                dashboard.BindingCount, dashboard.DefaultAccountAlias);
        }
        finally
        {
            SqliteConnection.ClearPool(connection);
            connection.Close();
            File.Delete(path);
        }
    }
}
