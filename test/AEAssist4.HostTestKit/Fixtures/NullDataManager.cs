using Dalamud.Game;
using Dalamud.Plugin.Services;
using Lumina;
using Lumina.Data;
using Lumina.Excel;

namespace AEAssist4.CombatRoutine.Tests;

// `IDataManager` 的空表测试替身：无头环境下不含 Lumina 数据表，查询返回空或抛未实现异常以触发兜底路径。
public sealed class NullDataManager : IDataManager
{
    public ExcelModule Excel => null!;

    public GameData GameData => null!;

    public bool HasModifiedGameDataFiles => false;

    public ClientLanguage Language => ClientLanguage.English;

    public bool FileExists(string path) => false;

    public FileResource GetFile(string path) => throw new NotImplementedException();

    public T GetFile<T>(string path) where T : FileResource => throw new NotImplementedException();

    public Task<T> GetFileAsync<T>(string path, CancellationToken cancellationToken) where T : FileResource => throw new NotImplementedException();

    public ExcelSheet<T> GetExcelSheet<T>(ClientLanguage? language = null, string? name = null) where T : struct, IExcelRow<T> => null!;

    public SubrowExcelSheet<T> GetSubrowExcelSheet<T>(ClientLanguage? language = null, string? name = null) where T : struct, IExcelSubrow<T> => null!;
}
