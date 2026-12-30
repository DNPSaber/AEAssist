using Dalamud.Game.Chat;
using Dalamud.Game.Gui;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Plugin.Services;

namespace AEAssist4.Simulator.Mocks;

// IChatGui 的模拟实现。
public class MockChatGui : IChatGui
{
    public uint LastLinkedItemId => 0;
    public byte LastLinkedItemFlags => 0;
    public IReadOnlyDictionary<(string PluginName, uint CommandId), Action<uint, SeString>> RegisteredLinkHandlers
        => new Dictionary<(string PluginName, uint CommandId), Action<uint, SeString>>();

    public DalamudLinkPayload AddChatLinkHandler(uint commandId, Action<uint, SeString> commandAction)
        => throw new NotImplementedException();
    public void RemoveChatLinkHandler(uint commandId) { }
    public void RemoveChatLinkHandler() { }

    public void Print(XivChatEntry chat) { }
    public void Print(string message, string? messageTag = null, ushort? tagColor = null) { }
    public void Print(SeString message, string? messageTag = null, ushort? tagColor = null) { }
    public void PrintError(string message, string? messageTag = null, ushort? tagColor = null) { }
    public void PrintError(SeString message, string? messageTag = null, ushort? tagColor = null) { }
    public void Print(ReadOnlySpan<byte> message, string? messageTag = null, ushort? tagColor = null) { }
    public void PrintError(ReadOnlySpan<byte> message, string? messageTag = null, ushort? tagColor = null) { }

    /// <summary>触发一条模拟的可拦截聊天消息事件，供离线测试验证模块监听链路。</summary>
    public void RaiseChatMessage(IHandleableChatMessage message) => ChatMessage?.Invoke(message);

    public event IChatGui.OnHandleableChatMessageDelegate? ChatMessage;
    public event IChatGui.OnHandleableChatMessageDelegate? CheckMessageHandled;
    public event IChatGui.OnChatMessageDelegate? ChatMessageHandled;
    public event IChatGui.OnChatMessageDelegate? ChatMessageUnhandled;
    public event IChatGui.OnLogMessageDelegate? LogMessage;
}
