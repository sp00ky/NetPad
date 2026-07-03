using System.Runtime.InteropServices;
using NetPad.DotNet.References;
using NetPad.Utilities;

namespace NetPad.Runtime.Tests.Utilities;

public class ReferenceUtilTests
{
    [Fact]
    public void SelectBestAssemblyAssetPaths_PrefersRuntimeAssetFromNetPadPackageCache()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            var packageRoot = Path.Combine(root, "Cache", "Packages", "NuGet", "some.package", "1.0.0");
            var libPath = CopyCurrentAssembly(packageRoot, "lib", "net9.0");
            var runtimePath = CopyCurrentAssembly(packageRoot, "runtimes", "unix", "lib", "net9.0");
            var refPath = CopyCurrentAssembly(packageRoot, "ref", "net9.0");

            var selected = new[]
                {
                    new ReferenceAsset(libPath),
                    new ReferenceAsset(runtimePath),
                    new ReferenceAsset(refPath)
                }
                .SelectBestAssemblyAssetPaths()
                .Single();

            Assert.Equal(runtimePath, selected);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void SelectBestAssemblyAssetPaths_PrefersCurrentPlatformRuntimeAsset()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            var packageRoot = Path.Combine(root, "Cache", "Packages", "NuGet", "some.package", "1.0.0");
            var winPath = CopyCurrentAssembly(packageRoot, "runtimes", "win", "lib", "net9.0");
            var unixPath = CopyCurrentAssembly(packageRoot, "runtimes", "unix", "lib", "net9.0");

            var selected = new[]
                {
                    new ReferenceAsset(winPath),
                    new ReferenceAsset(unixPath)
                }
                .SelectBestAssemblyAssetPaths()
                .Single();

            var expected = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? winPath
                : unixPath;

            Assert.Equal(expected, selected);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    private static string CopyCurrentAssembly(string root, params string[] segments)
    {
        var dir = Path.Combine(new[] { root }.Concat(segments).ToArray());
        Directory.CreateDirectory(dir);

        var path = Path.Combine(dir, Path.GetFileName(typeof(ReferenceUtilTests).Assembly.Location));
        File.Copy(typeof(ReferenceUtilTests).Assembly.Location, path);
        return path;
    }
}
