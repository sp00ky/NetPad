using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.InteropServices;
using NetPad.DotNet;
using NetPad.DotNet.References;
using NetPad.Packages;

namespace NetPad.Utilities;

public static class ReferenceUtil
{
    private static readonly ConcurrentDictionary<string, Task<HashSet<PackageAsset>>> _assetCache = new();

    /// <summary>
    /// Gets the file assets that belong to the specified <paramref name="references"/>.
    /// </summary>
    public static async Task<HashSet<ReferenceAsset>> GetAssetsAsync(
        this IEnumerable<Reference> references,
        DotNetFrameworkVersion dotNetFrameworkVersion,
        IPackageProvider packageProvider,
        CancellationToken cancellationToken = default)
    {
        var assets = new HashSet<ReferenceAsset>();

        foreach (var reference in references.Distinct())
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (reference is AssemblyImageReference)
            {
                // AssemblyImages don't have file assets
            }
            else if (reference is AssemblyFileReference assemblyFileReference &&
                     assemblyFileReference.AssemblyPath != null)
            {
                assets.Add(new ReferenceAsset(assemblyFileReference.AssemblyPath));
            }
            else if (reference is PackageReference packageReference)
            {
                var cacheKey = $"{packageReference.PackageId}:{packageReference.Version}:{dotNetFrameworkVersion}";
                var cached = _assetCache.GetOrAdd(cacheKey, _ => packageProvider
                    .GetRecursivePackageAssetsAsync(
                        packageReference.PackageId,
                        packageReference.Version,
                        dotNetFrameworkVersion));

                var packageAssets = await cached.ConfigureAwait(false);
                assets.AddRange(packageAssets);
            }
        }

        return assets;
    }

    /// <summary>
    /// Gets the file assets that belong to the specified <paramref name="reference"/>.
    /// </summary>
    public static Task<HashSet<ReferenceAsset>> GetAssetsAsync(
        this Reference reference,
        DotNetFrameworkVersion dotNetFrameworkVersion,
        IPackageProvider packageProvider,
        CancellationToken cancellationToken = default)
    {
        return GetAssetsAsync([reference], dotNetFrameworkVersion, packageProvider, cancellationToken);
    }

    public static HashSet<string> SelectBestAssemblyAssetPaths(this IEnumerable<ReferenceAsset> assets)
    {
        return assets
            .DistinctBy(x => x.Path)
            .Where(x => x.IsManagedAssembly)
            .Select(x => new
            {
                x.Path,
                AssemblyName = AssemblyName.GetAssemblyName(x.Path)
            })
            .GroupBy(a => a.AssemblyName.Name ?? a.AssemblyName.FullName)
            .Select(grp => grp
                .OrderBy(x => x.AssemblyName.Version)
                .ThenBy(x => GetAssemblyAssetPriority(x.Path))
                .Last())
            .Select(x => x.Path)
            .ToHashSet();
    }

    private static int GetAssemblyAssetPriority(string path)
    {
        var normalized = path.Replace('\\', '/');

        if (!IsPackageCachePath(normalized))
            return 6;

        if (normalized.Contains("/runtimes/", StringComparison.OrdinalIgnoreCase))
            return IsCurrentPlatformRuntimeAsset(normalized) ? 5 : 4;

        if (normalized.Contains("/lib/", StringComparison.OrdinalIgnoreCase))
            return 3;

        if (normalized.Contains("/ref/", StringComparison.OrdinalIgnoreCase))
            return 0;

        return 1;
    }

    private static bool IsCurrentPlatformRuntimeAsset(string normalizedPath)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return normalizedPath.Contains("/runtimes/win/", StringComparison.OrdinalIgnoreCase);

        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            return normalizedPath.Contains("/runtimes/osx/", StringComparison.OrdinalIgnoreCase)
                   || normalizedPath.Contains("/runtimes/unix/", StringComparison.OrdinalIgnoreCase);
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            return normalizedPath.Contains("/runtimes/linux/", StringComparison.OrdinalIgnoreCase)
                   || normalizedPath.Contains("/runtimes/unix/", StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }

    private static bool IsPackageCachePath(string normalizedPath)
    {
        return normalizedPath.Contains("/.nuget/packages/", StringComparison.OrdinalIgnoreCase)
               || normalizedPath.Contains("/Cache/Packages/NuGet/", StringComparison.OrdinalIgnoreCase);
    }
}
