using System.Globalization;
using System.Reflection;
using AEAssist4.Framework.Localization;

namespace AEAssist4.CombatRoutine.Tests;

// `ILocalization` 的轻量替身：带参数时按格式串展开，无参时原样返回 key，不查表不注册资源。
// 需要验证真实 overlay 或损坏资源行为时，应使用真实 `LocalizationService`。
public sealed class StubLocalization : ILocalization
{
    public string CurrentLanguage => "en";

    public string Translate(string key, params object?[] args) => args.Length > 0 ? string.Format(CultureInfo.InvariantCulture, key, args) : key;

    public event Action? LanguageChanged { add { } remove { } }

    public void RegisterTranslations(string sourceId, Assembly assembly) { }

    public void UnregisterTranslations(string sourceId) { }

    public void Reload() { }
}
