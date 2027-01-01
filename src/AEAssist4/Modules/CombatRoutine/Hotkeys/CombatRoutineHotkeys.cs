using AEAssist4.Config;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.Windows;
using AEAssist4.Framework.Services;
using AEAssist4.TankSupportBar;

namespace AEAssist4.CombatRoutine;

// CombatRoutine 热键：接收宿主输入并派发命中热键。
[Service]
public sealed class CombatRoutineHotkeys
{
    private readonly IRotationUiService _ui;
    private readonly IBindingDispatcher _dispatcher;
    private readonly ICombatHotkeyInput _input;
    private readonly HotkeyCapture _capture;
    private readonly TankSupportBarInput? _tankSupport;
    private readonly Func<HotkeyDispatch, bool> _dispatchHandler;
    private IRotationUiSession? _activeSession;

    public CombatRoutineHotkeys(IRotationUiService ui, IBindingDispatcher dispatcher, ICombatHotkeyInput input,
        HotkeyCapture capture, TankSupportBarInput? tankSupport = null)
    {
        _ui = ui;
        _dispatcher = dispatcher;
        _input = input;
        _capture = capture;
        _tankSupport = tankSupport;
        _dispatchHandler = DispatchActive;
    }

    public void Process(bool enabled, bool paused, bool stopped, bool inCombat, long monotonicMs)
    {
        var session = _ui.Current;
        var wasRecording = _capture.IsRecording;
        _capture.ValidatePanelRecording();
        // 会话卸载也可能取消录制；无会话时就消费旧抑制标记，不留给后续新会话。
        wasRecording |= _capture.TakeDispatchSuppression();
        // 没有 ACR 会话时沿用旧行为直接返回；只有正在录制支援栏键位时才需要读键盘。
        if (session is null && _tankSupport?.IsRecording != true)
            return;

        var snapshot = _input.Capture(paused, inCombat) with { IsEnabled = enabled, IsStopped = stopped, MonotonicMs = monotonicMs };

        // 边沿先采、且不受录制状态影响：录制期间"上一帧按住的集合"照样每帧推进，
        // 否则退出录制的那一帧会把录制时按着的那个键算成一次新按下。
        // 正在聊天或 ImGui 文本框输入时仍推进 _previous，但不记录为捕获热键。
        _capture.Observe(snapshot.PressedKeys, snapshot.IsTyping);
        // 支援栏录制不依赖会话。两套热键共用一次采样，先让原录制器观察按键。
        var tankWasRecording = _tankSupport?.IsRecording == true;
        var tankConsumed = _tankSupport?.Process(snapshot,
            allowDispatch: session is not null && enabled && !paused && !stopped && !wasRecording && !_capture.IsRecording) == true;
        if (session is null)
            return;

        // 录制结束帧和支援键命中帧也只推进会话按键状态，避免重复派发。
        if (wasRecording || _capture.IsRecording || tankWasRecording || _tankSupport?.IsRecording == true || tankConsumed)
        {
            // 录制期间一次都不派发：改键时按下去的那一下真的打出动作（或喝掉一瓶药），在副本里是事故。
            // 但输入仍要交给会话——它据此把按住的键记进抑制集合、并把这些键标成"这一帧已经按过了"，
            // 于是录制结束那一帧还按着的键不会被当成新边沿派发一次（`Process` 早返回的话，
            // 会话根本不知道这些键已经按过）。
            // 录到的新键可能尚未绑定任何热键，必须按物理键抑制到松手；
            // 只让候选回调返回 false 无法阻止下一帧新绑定的键或长按重复补发。
            session.EvaluateHotkeys(snapshot with { SuppressDispatch = true }, static _ => false);
            return;
        }

        // 触发它的热键 key 一起传下去，只用于诊断来源——声明式模板那条路本来就这么记。
        _activeSession = session;
        try
        {
            session.EvaluateHotkeys(snapshot, _dispatchHandler);
        }
        finally
        {
            _activeSession = null;
        }
    }

    private bool DispatchActive(HotkeyDispatch candidate)
        => _activeSession is { } session && Dispatch(_dispatcher, session, candidate);

    // 一个命中候选 → 一次派发。**按键路径与"点浮层按钮"共用这一张映射表**：
    // 分成两份的那天，同一个热键会按"你是按的还是点的"给出两种行为，而那种不一致是最难解释的
    // 一类缺陷（浮层按钮的价值恰恰是"和热键完全等价"）。
    //
    // 派发类别 → 绑定档的映射逐档写出来：预设档落进一个兜底分支，按下去就只是"被拒绝"。
    internal static bool Dispatch(IBindingDispatcher dispatcher, IRotationUiSession session, HotkeyDispatch candidate)
        => candidate.PriorityRequest is { } request
            ? dispatcher.Dispatch(request, InvocationKind.Hotkey, candidate.HotkeyKey, session.SessionKey).Accepted
            : candidate.Kind switch
            {
                HotkeyDispatchKind.NamedCommand => dispatcher.Dispatch(new Binding(BindingKind.Command, candidate.Name), session.SessionKey, candidate.HotkeyKey).Accepted,
                HotkeyDispatchKind.Mutation => dispatcher.Dispatch(new Binding(BindingKind.Mutation, candidate.Name), session.SessionKey, candidate.HotkeyKey).Accepted,
                HotkeyDispatchKind.Preset => dispatcher.Dispatch(new Binding(BindingKind.Preset, candidate.Name), session.SessionKey, candidate.HotkeyKey).Accepted,
                HotkeyDispatchKind.CustomAction when candidate.CustomHotkey is { } custom => dispatcher.Dispatch(custom, session.SessionKey).Accepted,
                _ => false
            };
}
