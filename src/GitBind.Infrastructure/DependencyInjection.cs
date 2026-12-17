using GitBind.Application.Accounts;
using GitBind.Application.Bindings;
using GitBind.Application.Common;
using GitBind.Application.Git;
using GitBind.Application.GlobalMode;
using GitBind.Application.Projects;
using GitBind.Application.Security;
using GitBind.Application.Settings;
using GitBind.Infrastructure.Common;
using GitBind.Infrastructure.Git;
using GitBind.Infrastructure.Persistence;
using GitBind.Infrastructure.Ssh;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace GitBind.Infrastructure;

/// <summary>
/// Infrastructure 层依赖注入注册。
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        string databasePath)
    {
        // 数据库。
        services.AddSingleton(new DatabaseContext(databasePath));
        services.AddSingleton<DatabaseInitializer>();

        // 仓储。
        services.AddSingleton<IAccountRepository, AccountRepository>();
        services.AddSingleton<IProjectRepository, ProjectRepository>();
        services.AddSingleton<IProjectGroupRepository, ProjectGroupRepository>();
        services.AddSingleton<IBindingRepository, BindingRepository>();
        services.AddSingleton<ISettingsRepository, SettingsRepository>();
        services.AddSingleton<IRepositorySnapshotRepository, RepositorySnapshotRepository>();
        services.AddSingleton<IPlatformRepository, PlatformRepository>();

        // Git。
        services.AddSingleton<IGitLocator, GitLocator>();
        services.AddSingleton<GitService>();
        services.AddSingleton<IGitTransfer, GitTransfer>();
        services.AddSingleton<IGitService>(sp => sp.GetRequiredService<GitService>());
        services.AddSingleton<GitConfigApplier>();
        services.AddSingleton<IGitConfigApplier>(sp => sp.GetRequiredService<GitConfigApplier>());
        services.AddSingleton<IGlobalGitConfigApplier>(sp => sp.GetRequiredService<GitConfigApplier>());

        // SSH。
        services.AddSingleton<ISshLocator, SshLocator>();

        // 通用。
        services.AddSingleton<ICommandExecutor>(new CommandExecutor());

        return services;
    }
}

/// <summary>
/// 负责在启动时初始化数据库 Schema 并做旧库迁移。
/// </summary>
public sealed class DatabaseInitializer
{
    private readonly DatabaseContext _db;

    public DatabaseInitializer(DatabaseContext db) => _db = db;

    public void Initialize()
    {
        var directory = Path.GetDirectoryName(_db.DatabasePath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        using var connection = _db.OpenConnection();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = Schema.Sql;
            command.ExecuteNonQuery();
        }
        MigrateAccountsPlatform(connection);
        AddColumnIfMissing(connection, "platforms", "sort_order", "INTEGER NOT NULL DEFAULT 0");
        AddColumnIfMissing(connection, "platforms", "enabled", "INTEGER NOT NULL DEFAULT 1");
        AddColumnIfMissing(connection, "repository_snapshots", "email_config_json", "TEXT NULL");
    }

    private static void AddColumnIfMissing(SqliteConnection connection, string table, string column, string definition)
    {
        if (ColumnExists(connection, table, column)) return;
        using var command = connection.CreateCommand();
        command.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {definition}";
        command.ExecuteNonQuery();
    }

    /// <summary>旧库迁移：accounts.platform（整数枚举）→ platform_id/platform_name。</summary>
    private static void MigrateAccountsPlatform(SqliteConnection connection)
    {
        if (!ColumnExists(connection, "accounts", "platform") || ColumnExists(connection, "accounts", "platform_id"))
        {
            return; // 无需迁移。
        }

        // 旧表复制、替换必须一起成功，失败时保留原表并允许下次启动重试。
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            CREATE TABLE accounts_new (
                id TEXT PRIMARY KEY,
                alias TEXT NOT NULL,
                platform_id TEXT NULL,
                platform_name TEXT NOT NULL DEFAULT '',
                host TEXT NOT NULL DEFAULT '',
                username TEXT NOT NULL DEFAULT '',
                git_name TEXT NOT NULL DEFAULT '',
                git_email TEXT NOT NULL DEFAULT '',
                auth_type INTEGER NOT NULL DEFAULT 0,
                ssh_private_key_path TEXT NOT NULL DEFAULT '',
                ssh_public_key_path TEXT NOT NULL DEFAULT '',
                passphrase_secret_id TEXT NOT NULL DEFAULT '',
                https_username TEXT NOT NULL DEFAULT '',
                https_secret_id TEXT NOT NULL DEFAULT '',
                is_default INTEGER NOT NULL DEFAULT 0,
                enabled INTEGER NOT NULL DEFAULT 1,
                created_at TEXT NOT NULL,
                updated_at TEXT NOT NULL
            );

            INSERT INTO accounts_new (
                id, alias, platform_id, platform_name, host, username, git_name, git_email,
                auth_type, ssh_private_key_path, ssh_public_key_path,
                passphrase_secret_id, https_username, https_secret_id,
                is_default, enabled, created_at, updated_at
            )
            SELECT id, alias, NULL,
                CASE platform
                    WHEN 0 THEN 'GitHub'
                    WHEN 1 THEN 'Gitee'
                    WHEN 2 THEN 'GitLab'
                    WHEN 3 THEN '阿里云云效 Codeup'
                    WHEN 4 THEN '腾讯云代码托管'
                    ELSE '自定义'
                END,
                host, username, git_name, git_email, auth_type,
                ssh_private_key_path, ssh_public_key_path, passphrase_secret_id,
                https_username, https_secret_id, is_default, enabled, created_at, updated_at
            FROM accounts;

            DROP TABLE accounts;
            ALTER TABLE accounts_new RENAME TO accounts;
            """;
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    private static bool ColumnExists(SqliteConnection connection, string table, string column)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = $col";
        command.Parameters.AddWithValue("$col", column);
        var result = command.ExecuteScalar();
        return Convert.ToInt32(result) > 0;
    }
}
