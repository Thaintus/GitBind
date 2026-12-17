using GitBind.Application.Common;
using GitBind.Platform;
using GitBind.Platform.MacOS;
using GitBind.Platform.Linux;
using GitBind.Platform.Windows;

namespace GitBind.Tests;

public sealed class MacPlatformTests
{
    [Theory]
    [InlineData("/", "/")]
    [InlineData("///", "/")]
    [InlineData("/Users/Dev/Project///", "/Users/Dev/Project")]
    [InlineData("/Volumes/CaseSensitive/Project", "/Volumes/CaseSensitive/Project")]
    [InlineData("", "")]
    public void Normalize_PreservesRootAndCase(string input, string expected)
        => Assert.Equal(expected, new MacPathNormalizer().Normalize(input));

    [Fact]
    public void DataPathFactory_SelectsHostPlatformWithoutCreatingFiles()
    {
        if (OperatingSystem.IsWindows())
            Assert.IsType<WindowsApplicationDataPath>(PlatformPaths.CreateApplicationDataPath());
        else if (OperatingSystem.IsMacOS())
        {
            var data = Assert.IsType<MacApplicationDataPath>(PlatformPaths.CreateApplicationDataPath());
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Library", "Application Support");
            var expected = PlatformPaths.ResolveDataPaths(root);
            Assert.Equal(expected.DataDirectory, data.DataDirectory);
            Assert.Equal(expected.DatabasePath, data.DatabasePath);
        }
        else if (OperatingSystem.IsLinux())
            Assert.IsType<LinuxApplicationDataPath>(PlatformPaths.CreateApplicationDataPath());
        else Assert.Throws<PlatformNotSupportedException>(() => PlatformPaths.CreateApplicationDataPath());
    }

    [Fact]
    public async Task PrivateKeyImport_OnMac_CreatesRestrictedDirectoryAndFile()
    {
        if (!OperatingSystem.IsMacOS()) return;
        var root = Path.Combine(Path.GetTempPath(), "gitbind-key-import-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var source = Path.Combine(root, "dummy-key");
            await File.WriteAllTextAsync(source, "not-a-real-private-key");
            var data = new IsolatedDataPath(Path.Combine(root, "app"));
            var imported = await new MacPrivateKeyImporter(data).ImportAsync(source);
            Assert.Equal("not-a-real-private-key", await File.ReadAllTextAsync(imported));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(imported));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
                File.GetUnixFileMode(data.KeysDirectory));
            Assert.True(File.Exists(source));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private sealed class IsolatedDataPath(string root) : IApplicationDataPath
    {
        public string DataDirectory => root;
        public string DatabasePath => Path.Combine(root, "gitbind.db");
        public string LogDirectory => Path.Combine(root, "logs");
        public string KeysDirectory => Path.Combine(root, "keys");
    }
}
