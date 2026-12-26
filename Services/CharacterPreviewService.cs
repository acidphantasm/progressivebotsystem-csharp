using System.Buffers.Text;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using ProgressiveBotSystem.Models;
using ProgressiveBotSystem.Services.Preview;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using Path = System.IO.Path;

namespace ProgressiveBotSystem.Services;

[Injectable(InjectionType.Singleton)]
public class CharacterPreviewService(ItemHelper itemHelper, ModHelper modHelper, TemplateTable templateTable) : IDisposable
{
    private readonly string _bundleRoot = Path.GetFullPath(
        Path.Combine(
            modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly()),
            "..",
            "..",
            "..",
            "..",
            "EscapeFromTarkov_Data",
            "StreamingAssets",
            "Windows"
        )
    );
    private readonly SemaphoreSlim _decoder = new(1);
    private readonly MemoryCache _requests = new(new MemoryCacheOptions { SizeLimit = 256 });
    private readonly Guid _session = Guid.NewGuid();
    private ClientBundles? _bundles;

    public bool BundlesAvailable
    {
        get { return File.Exists(Path.Combine(_bundleRoot, "Windows.json")); }
    }

    public void Dispose()
    {
        _bundles?.Dispose();
        _requests.Dispose();
        _decoder.Dispose();
    }

    public string RegisterPreview(List<BotPreviewPart> parts, bool firearmsOnly)
    {
        var fingerprint = SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(
                new
                {
                    Session = _session,
                    firearmsOnly,
                    parts,
                }
            )
        );
        var key = Base64Url.EncodeToString(fingerprint.AsSpan(0, 12));
        _requests.Set(
            key,
            new PreviewRequest(parts, firearmsOnly),
            new MemoryCacheEntryOptions().SetSize(1).SetAbsoluteExpiration(TimeSpan.FromMinutes(5))
        );
        return key;
    }

    public async Task<Stream?> DecodeAsync(string key, CancellationToken cancellationToken)
    {
        if (!_requests.TryGetValue<PreviewRequest>(key, out var request) || request is null)
        {
            return null;
        }
        var items = request.Parts.Select(GetPreviewItem).ToList();

        await _decoder.WaitAsync(cancellationToken);
        try
        {
            return await Task.Run(() => BuildSceneStream(_bundleRoot, items, request.FirearmsOnly, cancellationToken), cancellationToken);
        }
        finally
        {
            _decoder.Release();
        }
    }

    private PreviewItem GetPreviewItem(BotPreviewPart part)
    {
        var clothing = part.Slot is "Head" or "Body" or "Feet" or "Hands";
        var bundle = clothing ? GetClothingBundle(part) : itemHelper.GetItem(part.Template).Value?.Properties.Prefab?.Path;
        var optic =
            !clothing
            && itemHelper.IsOfBaseclass(part.Template, BaseClasses.SIGHTS)
            && !itemHelper.IsOfBaseclass(part.Template, BaseClasses.IRON_SIGHT);
        return new PreviewItem(bundle ?? "", part.Slot, clothing ? part.Slot : itemHelper.GetItemName(part.Template), part.Parent, optic);
    }

    private string? GetClothingBundle(BotPreviewPart part)
    {
        var properties = templateTable.Customization.GetValueOrDefault(part.Template)?.Properties;
        if (properties?.Prefab?.Value is Prefab prefab)
        {
            return prefab.Path;
        }

        var clothingId = part.Slot switch
        {
            "Body" => properties?.Body,
            "Hands" => properties?.Hands,
            "Feet" => properties?.Feet,
            _ => null,
        };
        return clothingId.HasValue
            ? (templateTable.Customization.GetValueOrDefault(clothingId.Value)?.Properties.Prefab?.Value as Prefab)?.Path
            : null;
    }

    private async Task<Stream> BuildSceneStream(
        string root,
        List<PreviewItem> items,
        bool firearmsOnly,
        CancellationToken cancellationToken
    )
    {
        _bundles ??= new ClientBundles(root, cancellationToken);
        var scene = new CharacterScene(_bundles, items, cancellationToken).Build(firearmsOnly);
        var result = new MemoryStream();
        try
        {
            await using (var gzip = new GZipStream(result, CompressionLevel.Fastest, true))
            {
                await JsonSerializer.SerializeAsync(gzip, scene, JsonSerializerOptions.Web, cancellationToken);
            }
            cancellationToken.ThrowIfCancellationRequested();
            result.Position = 0;
            return result;
        }
        catch
        {
            await result.DisposeAsync();
            throw;
        }
    }

    private sealed record PreviewRequest(List<BotPreviewPart> Parts, bool FirearmsOnly);
}
