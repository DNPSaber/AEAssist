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
    private readonly IDataManager _dataManager;
    private readonly ITextureProvider _textureProvider;
    // 技能图标 ID 缓存：避免热路径每帧重复查 Lumina Excel 表。
    private readonly Dictionary<uint, (bool Found, uint IconId)> _actionIconIds = [];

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

        if (!_textureProvider.TryGetFromGameIcon(
                new GameIconLookup(cached.IconId, false, true), out var texture))
            return false;

        textureWrap = texture.GetWrapOrDefault();
        return textureWrap != null;
    }

    public bool GetIconTexture(int iconId, out IDalamudTextureWrap? textureWrap, bool hq = true)
    {
        if (iconId <= 0 || !_textureProvider.TryGetFromGameIcon(new GameIconLookup((uint)iconId, hq), out var texture))
        {
            textureWrap = null;
            return false;
        }

        textureWrap = texture.GetWrapOrDefault();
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
        textureWrap = _textureProvider.GetFromGame(path).GetWrapOrDefault();
        return textureWrap is not null;
    }

    public bool TryGetLogo(out IDalamudTextureWrap? textureWrap)
    {
        textureWrap = _textureProvider.GetFromManifestResource(typeof(ResourcePaths).Assembly, ResourcePaths.Logo).GetWrapOrDefault();
        return textureWrap is not null;
    }

    public uint GetJobIconIdByJob(byte jobId) => (uint)jobId + 62000;

    public int GetPotionIconId(uint itemId)
    {
        return _dataManager.GetExcelSheet<Lumina.Excel.Sheets.Item>() is { } sheet
            && sheet.TryGetRow(itemId, out var item)
            ? (int)item.Icon
            : 0;
    }
}
