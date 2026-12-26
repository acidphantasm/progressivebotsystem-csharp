using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace ProgressiveBotSystem.Services.Preview;

internal sealed class ClientBundles : IDisposable
{
    private readonly MemoryCache _assetCache = new(new MemoryCacheOptions { SizeLimit = 192L * 1024 * 1024 });
    private readonly Dictionary<string, string> _bundleByCabName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string[]> _dependencies;
    private readonly HashSet<string> _indexedBundles = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _root;

    internal ClientBundles(string root, CancellationToken cancellationToken = default)
    {
        _root = Path.GetFullPath(root);
        var path = Path.Combine(_root, "Windows.json");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Client bundle manifest unavailable.", path);
        }
        using var manifest = JsonDocument.Parse(UnityBundle.ReadFile(path, cancellationToken));
        _dependencies = manifest
            .RootElement.EnumerateObject()
            .ToDictionary(
                p => p.Name,
                p => p.Value.GetProperty("Dependencies").EnumerateArray().Select(d => d.GetString()!).ToArray(),
                StringComparer.OrdinalIgnoreCase
            );
    }

    public void Dispose()
    {
        _assetCache.Dispose();
    }

    internal UnityAssets Open(string key, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_dependencies.ContainsKey(key) || Path.IsPathRooted(key) || key.Split('/', '\\').Contains(".."))
        {
            throw new FileNotFoundException("Unknown client bundle.");
        }
        if (_assetCache.TryGetValue<UnityAssets>(key, out var cached) && cached is not null)
        {
            return cached;
        }
        var bundle = new UnityBundle(Path.Combine(_root, key), cancellationToken);
        var cab = bundle.Files.First(f => !f.Key.Contains('.'));
        var file = new UnityAssets(cab.Key, cab.Value, bundle, cancellationToken);
        _bundleByCabName[cab.Key] = key;
        _indexedBundles.Add(key);
        _assetCache.Set(key, file, new MemoryCacheEntryOptions().SetSize(bundle.Files.Values.Sum(f => (long)f.Count) + 65536));
        return file;
    }

    internal (UnityAssets File, Field Value) Resolve(UnityAssets source, Field pointer, string key, CancellationToken cancellationToken)
    {
        var file = source;
        var index = pointer["m_FileID"].Int;
        if (index != 0)
        {
            var name = source.Externals[index - 1];
            if (!_bundleByCabName.TryGetValue(name, out var owner))
            {
                var folder = key[..(key.LastIndexOf('/') + 1)];
                foreach (
                    var dependency in _dependencies[key]
                        .Where(d => d.StartsWith("assets/") && !d.Contains("/audio/"))
                        .OrderByDescending(d => d.StartsWith(folder, StringComparison.OrdinalIgnoreCase))
                )
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!_dependencies.ContainsKey(dependency) || _indexedBundles.Contains(dependency))
                    {
                        continue;
                    }
                    if (Path.IsPathRooted(dependency) || dependency.Split('/', '\\').Contains(".."))
                    {
                        throw new InvalidDataException("Invalid bundle dependency path.");
                    }
                    var cab = UnityBundle.ReadCabName(Path.Combine(_root, dependency));
                    _indexedBundles.Add(dependency);
                    if (cab is null)
                    {
                        continue;
                    }
                    _bundleByCabName[cab] = dependency;
                    if (cab.Equals(name, StringComparison.OrdinalIgnoreCase))
                    {
                        owner = dependency;
                        break;
                    }
                }
            }
            file = Open(owner ?? throw new FileNotFoundException($"Referenced client bundle {name} unavailable."), cancellationToken);
        }
        return (file, file.Objects[pointer.PathId].Read(cancellationToken));
    }

    internal static byte[] Resource(UnityAssets file, Field stream, byte[] embedded)
    {
        if (embedded.Length > 0)
        {
            return embedded;
        }
        var resource = file.Bundle.Files[Path.GetFileName(stream["path"].Text)];
        return resource.AsSpan(checked((int)stream["offset"].Number), stream["size"].Int).ToArray();
    }
}
