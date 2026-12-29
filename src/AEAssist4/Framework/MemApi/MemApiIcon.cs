using AEAssist4.Config;
using AEAssist4.Framework.Di;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;

namespace AEAssist4.Framework.MemApi;

// 图标 MemApi 适配器。
[Service(typeof(IMemApiIcon))]
internal sealed class MemApiIcon : IMemApiIcon
{
    private const int MaxCachedGameIcons = 1024;
    private const int MaxCachedGameTextures = 128;

    private readonly IDataManager _dataManager;
    private readonly ITextureProvider _textureProvider;
    // 技能图标 ID 缓存：避免热路径每帧重复查 Lumina Excel 表。
    private readonly Dictionary<uint, (bool Found, uint IconId)> _actionIconIds = [];
    // 物品图标 ID 缓存：避免下拉框展开时每帧查 Item 表。
    private readonly Dictionary<uint, int> _potionIconIds = [];
    // 仅缓存 ISharedImmediateTexture 句柄（不缓存 IDalamudTextureWrap，每帧仍调 GetWrapOrDefault 遵循纹理生命周期）。
    private readonly Dictionary<(uint IconId, bool Hq, bool HiRes), ISharedImmediateTexture> _gameIconTextures = [];
    private readonly Dictionary<string, ISharedImmediateTexture> _gameTextures = new(StringComparer.Ordinal);
    private ISharedImmediateTexture? _logoTexture;

    public MemApiIcon(IDataManager dataManager, ITextureProvider textureProvider)
    {
        _dataManager = dataManager;
        _textureProvider = textureProvider;
    }

    public bool GetActionTexture(uint spellId, out IDalamudTextureWrap? textureWrap)
    {
        textureWrap = null;

        if (!_actionIconIds.TryGetValue(spellId, out var cached))
        {
            if (_dataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>() is not { } sheet)
                return false;
            cached = sheet.TryGetRow(spellId, out var action) ? (true, action.Icon) : (false, 0u);
            _actionIconIds[spellId] = cached;
        }

        if (!cached.Found)
            return false;

        textureWrap = GetGameIconWrap(cached.IconId, hq: false, hiRes: true);
        return textureWrap != null;
    }

    public bool GetIconTexture(int iconId, out IDalamudTextureWrap? textureWrap, bool hq = true)
    {
        if (iconId <= 0)
        {
            textureWrap = null;
            return false;
        }

        textureWrap = GetGameIconWrap((uint)iconId, hq, hiRes: false);
        return textureWrap != null;
    }

    public bool TryGetTexture(string path, out IDalamudTextureWrap? textureWrap)
    {
        textureWrap = null;
        if (string.IsNullOrWhiteSpace(path)) return false;

        var texture = Path.IsPathRooted(path)
            ? _textureProvider.GetFromFileAbsolute(path)
            : _textureProvider.GetFromFile(path);

        textureWrap = texture.GetWrapOrDefault();
        return textureWrap != null;
    }

    public bool TryGetGameTexture(string path, out IDalamudTextureWrap? textureWrap)
    {
        if (!_gameTextures.TryGetValue(path, out var texture))
        {
            texture = _textureProvider.GetFromGame(path);
            if (_gameTextures.Count >= MaxCachedGameTextures)
                _gameTextures.Clear();
            _gameTextures[path] = texture;
        }

        textureWrap = texture.GetWrapOrDefault();
        return textureWrap is not null;
    }

    public bool TryGetLogo(out IDalamudTextureWrap? textureWrap)
    {
        _logoTexture ??= _textureProvider.GetFromManifestResource(typeof(ResourcePaths).Assembly, ResourcePaths.Logo);
        textureWrap = _logoTexture.GetWrapOrDefault();
        return textureWrap is not null;
    }

    public uint GetJobIconIdByJob(byte jobId) => (uint)jobId + 62000;

    public int GetPotionIconId(uint itemId)
    {
        if (_potionIconIds.TryGetValue(itemId, out var cached))
            return cached;
        if (_dataManager.GetExcelSheet<Lumina.Excel.Sheets.Item>() is not { } sheet)
            return 0;
        var iconId = sheet.TryGetRow(itemId, out var item) ? (int)item.Icon : 0;
        _potionIconIds[itemId] = iconId;
        return iconId;
    }

    private IDalamudTextureWrap? GetGameIconWrap(uint iconId, bool hq, bool hiRes)
    {
        var key = (iconId, hq, hiRes);
        if (!_gameIconTextures.TryGetValue(key, out var texture))
        {
            if (!_textureProvider.TryGetFromGameIcon(new GameIconLookup(iconId, hq, hiRes), out texture))
                return null;
            if (_gameIconTextures.Count >= MaxCachedGameIcons)
                _gameIconTextures.Clear();
            _gameIconTextures[key] = texture;
        }

        return texture.GetWrapOrDefault();
    }
}
