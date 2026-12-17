using GitBind.Domain.Accounts;
using GitBind.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace GitBind.Tests;

public sealed class CredentialLookupTests
{
    [Fact]
    public void ReadOnlyLookup_DoesNotCreateMissingDatabase()
    {
        var path = Path.Combine(Path.GetTempPath(), $"gitbind-missing-{Guid.NewGuid():N}.db");
        var db = new DatabaseContext(path, readOnly: true);
        Assert.Throws<SqliteException>(() => new AccountRepository(db).FindHttpsCredential(null, ""));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void Lookup_UsesSharedColumnsAndDoesNotFallBackFromASpecifiedOrDisabledAccount()
    {
        var path = Path.Combine(Path.GetTempPath(), $"gitbind;lookup-{Guid.NewGuid():N}.db");
        var selected = Guid.NewGuid();
        var first = Guid.NewGuid();
        var database = new DatabaseContext(path);
        using var connection = database.OpenConnection();
        try
        {
            // 只提供新旧账号表共有的凭据列，避免依赖平台迁移、界面展示数据或真实密钥。
            using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE accounts (
                    id TEXT PRIMARY KEY, alias TEXT, host TEXT, enabled INTEGER, auth_type INTEGER,
                    https_username TEXT, username TEXT, https_secret_id TEXT, is_default INTEGER
                );
                INSERT INTO accounts VALUES ($first, 'first', 'Example.ORG', 0, $https, 'a', '', 'ref-a', 1);
                INSERT INTO accounts VALUES ($selected, 'other', 'example.org', 1, $both, ' ', 'b', 'ref-b', 0);
                """;
            command.Parameters.AddWithValue("$first", first.ToString());
            command.Parameters.AddWithValue("$selected", selected.ToString());
            command.Parameters.AddWithValue("$https", (int)AuthenticationType.Https);
            command.Parameters.AddWithValue("$both", (int)AuthenticationType.Both);
            command.ExecuteNonQuery();

            var readOnly = new DatabaseContext(path, readOnly: true);
            var accounts = new AccountRepository(readOnly);
            Assert.Null(accounts.FindHttpsCredential(null, "EXAMPLE.org"));
            Assert.Null(accounts.FindHttpsCredential(null, ""));
            Assert.Null(accounts.FindHttpsCredential(first, "example.org"));
            Assert.Null(accounts.FindHttpsCredential(Guid.NewGuid(), "example.org"));
            Assert.Equal(("b", "ref-b"), accounts.FindHttpsCredential(selected, "example.org")!.Value);

            command.CommandText = "UPDATE accounts SET enabled = 1 WHERE id = $first";
            command.ExecuteNonQuery();
            Assert.Equal(("a", "ref-a"), accounts.FindHttpsCredential(null, "EXAMPLE.org")!.Value);
            Assert.Equal(("a", "ref-a"), accounts.FindHttpsCredential(null, "")!.Value);
            Assert.Null(accounts.FindHttpsCredential(null, "missing.example.org"));
            command.CommandText = "UPDATE accounts SET auth_type = $ssh WHERE id = $first";
            command.Parameters.AddWithValue("$ssh", (int)AuthenticationType.Ssh);
            command.ExecuteNonQuery();
            Assert.Null(accounts.FindHttpsCredential(null, "example.org"));
        }
        finally
        {
            SqliteConnection.ClearPool(connection);
            connection.Close();
            File.Delete(path);
        }
    }
}
