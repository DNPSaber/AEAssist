// 模块统一接口：Info 元数据 + OnSelected/OnDeselected + DrawContent。
namespace AEAssist4.Framework.Modules;

// 模块统一接口：元数据、绘制、更新与选中/聊天回调。
public interface IModule
{
    ModuleInfo Info { get; }
    void DrawContent();
    void Update() { }
    bool WantsChatMessage(int chatType) => true;
    void OnChatMessage(int chatType, string message) { }
    void OnSelected();
    void OnDeselected();
}
