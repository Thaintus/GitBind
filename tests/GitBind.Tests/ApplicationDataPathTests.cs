using GitBind.Platform;

namespace GitBind.Tests;

public sealed class ApplicationDataPathTests
{
    [Theory]
    [InlineData(false, false, "GitBind", "gitbind.db")]
    [InlineData(true, false, "GitBinder", "gitbinder.db")]
    [InlineData(false, true, "GitBind", "gitbind.db")]
    [InlineData(true, true, "GitBind", "gitbind.db")]
    public void ResolvesOneDataRootWithoutMigratingFiles(
        bool hasLegacy, bool hasCurrent, string expectedFolder, string expectedDatabase)
    {
        var temporary = Directory.CreateTempSubdirectory("gitbind-data-path-");
        try
        {
            var root = temporary.FullName;
            var legacy = Path.Combine(root, "GitBinder", "gitbinder.db");
            var current = Path.Combine(root, "GitBind", "gitbind.db");
            if (hasLegacy)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(legacy)!);
                File.WriteAllText(legacy, "legacy");
                // 空的新目录不能遮蔽已有数据库。
                Directory.CreateDirectory(Path.GetDirectoryName(current)!);
            }
            if (hasCurrent)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(current)!);
                File.WriteAllText(current, "current");
            }

            var paths = PlatformPaths.ResolveDataPaths(root);

            Assert.Equal(Path.Combine(root, expectedFolder), paths.DataDirectory);
            Assert.Equal(Path.Combine(paths.DataDirectory, expectedDatabase), paths.DatabasePath);
            Assert.Equal(hasLegacy, File.Exists(legacy));
            Assert.Equal(hasCurrent, File.Exists(current));
            if (hasLegacy) Assert.Equal("legacy", File.ReadAllText(legacy));
            if (hasCurrent) Assert.Equal("current", File.ReadAllText(current));
            if (!hasLegacy && !hasCurrent) Assert.Empty(temporary.EnumerateFileSystemInfos());
        }
        finally
        {
            temporary.Delete(recursive: true);
        }
    }
}
