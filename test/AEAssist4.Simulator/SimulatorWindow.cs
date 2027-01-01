using System.Diagnostics;
using AEAssist4;
using AEAssist4.CombatReplay;
using AEAssist4.CombatRoutine;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Simulator.Automation;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Windows;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using AEAssist4.Simulator.Rendering;
using Dalamud.Bindings.ImGui;
using Microsoft.Extensions.DependencyInjection;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;
using OpenTK.Windowing.GraphicsLibraryFramework;
// 消除与 UseWindowsForms 引入的 System.Windows.Forms.Keys 的命名歧义。
using Keys = OpenTK.Windowing.GraphicsLibraryFramework.Keys;

namespace AEAssist4.Simulator;

// 模拟器主窗口：职业无关的 OpenTK GameWindow + OpenGL3 ImGui 宿主壳，驱动 MockFramework、宿主 UI 与通用模拟世界面板。
public class SimulatorWindow : GameWindow
{
    private const long DefaultAdvanceMs = 100;
    // 画布用中灰底，便于看清半透明浮层。
    private const float BackdropGray = 0.5f;

    private ImGuiRenderer _imGuiRenderer = null!;
    private IDisposable? _coreEntry;
    private ModuleManager? _moduleManager;
    private MockDalamudHost _host = null!;
    private SimulatedCombatWorld _world = null!;
    private MockKeyboardPanel _keyboardPanel = null!;
    private readonly HashSet<Keys> _pressedKeys = new();
    private readonly bool[] _mouseDown = new bool[5];
    private float _pendingWheelX;
    private float _pendingWheelY;
    private int _frameCount;
    private readonly bool _smokeMode;
    private readonly bool _combatSmokeMode;
    private readonly byte? _levelOverride;
    private readonly uint? _skillSpeedOverride;
    private readonly uint? _spellSpeedOverride;
    private readonly uint? _criticalHitOverride;
    private readonly uint? _directHitOverride;
    private readonly uint? _determinationOverride;
    private readonly FightSchedule? _schedule;
    private readonly ReplayFightTimeline? _replay;
    private readonly string? _acrDirectory;
    private readonly string? _targetFolder;
    private CombatSmokeCheck? _combatSmoke;
    private readonly List<string> _smokeFrameworkErrors = [];
    private ReplayWorldPlayer? _replayPlayer;
    private ReplayPreviewWindow? _replayPreview;
    private bool _replayRunToEnd;
    private RotationManager? _rotationManager;
    public bool SmokeSucceeded { get; private set; }

    private readonly GlIconProvider _icons = new();

    public SimulatorWindow(
        bool smokeMode = false,
        SimulatorMode mode = SimulatorMode.None,
        byte? level = null,
        uint? skillSpeed = null,
        uint? spellSpeed = null,
        uint? criticalHit = null,
        uint? directHit = null,
        uint? determination = null,
        FightSchedule? schedule = null,
        string? acrDirectory = null,
        string? targetFolder = null,
        ReplayFightTimeline? replay = null)
        : base(new GameWindowSettings
        {
            UpdateFrequency = 60,
        },
        new NativeWindowSettings
        {
            ClientSize = new Vector2i(1280, 800),
            Title = "AEAssist4 Simulator",
            API = ContextAPI.OpenGL,
            APIVersion = new Version(3, 3),
            Profile = ContextProfile.Core,
            Flags = ContextFlags.ForwardCompatible,
            StartVisible = true,
            WindowBorder = WindowBorder.Resizable,
        })
    {
        _smokeMode = smokeMode;
        _combatSmokeMode = mode == SimulatorMode.CombatSmoke;
        _levelOverride = level;
        _skillSpeedOverride = skillSpeed;
        _spellSpeedOverride = spellSpeed;
        _criticalHitOverride = criticalHit;
        _directHitOverride = directHit;
        _determinationOverride = determination;
        _schedule = schedule;
        _replay = replay;
        _acrDirectory = acrDirectory;
        _targetFolder = targetFolder;
    }

    protected override void OnLoad()
    {
        try
        {
            base.OnLoad();
            VSync = VSyncMode.Off;

            CoreLogger.Info("SimulatorWindow: OnLoad starting");

            ImGui.CreateContext();
            var io = ImGui.GetIO();
            io.BackendFlags |= ImGuiBackendFlags.HasMouseCursors;
            io.ConfigFlags |= ImGuiConfigFlags.NavEnableKeyboard;

            _imGuiRenderer = new ImGuiRenderer();
            // ImGui 的显示尺寸与鼠标坐标都以客户区为准；OpenTK 的 Size 还包含标题栏与边框，用它会整体错位。
            _imGuiRenderer.Initialize(ClientSize, FramebufferSize);
            CoreLogger.Info("SimulatorWindow: ImGuiRenderer initialized");

            _world = new SimulatedCombatWorld();
            ConfigureWorld(_world);
            var configDir = _smokeMode || _combatSmokeMode ? null : Path.Combine(Path.GetTempPath(), "AEAssist4Sim");
            _host = new MockDalamudHost(_world, configDir, isolateRuntimeDirectory: false);
            if ((_smokeMode || _combatSmokeMode) && _host.Log is MockPluginLog mockLog)
            {
                mockLog.MessageLogged += (lvl, message) =>
                {
                    if (lvl >= Serilog.Events.LogEventLevel.Error
                        && message.Contains("Framework update ", StringComparison.Ordinal))
                    {
                        _smokeFrameworkErrors.Add(message);
                    }
                };
            }
            _host.MockUiBuilder.SetWindowHandle(GetSimulatorWindowHandle());
            var services = new ServiceCollection();
            services.AddSingleton<IDalamudHost>(_host);
            _coreEntry = CoreEntry.Initialize(services, s =>
            {
                s.AddSingleton(_world);
                SimulatorEnvironment.Apply(s, _world, enableFileLogging: true);
                ReplaceSingleton<IWindowHost>(s, new MockWindowHost());
                ReplaceSingleton<IMemApiIcon>(s, _icons);
            });

            _moduleManager = App.Resolve<ModuleManager>();
            _keyboardPanel = new MockKeyboardPanel(_host.MockKeyState);
            _rotationManager = App.Resolve<RotationManager>();
            ReloadRotations();

            if (_combatSmokeMode)
                _combatSmoke = new CombatSmokeCheck(_world, _targetFolder, _levelOverride);

            CoreLogger.Info("SimulatorWindow: CoreEntry initialized");

            GL.ClearColor(BackdropGray, BackdropGray, BackdropGray, 1f);
            CoreLogger.Info("SimulatorWindow: OnLoad complete");
        }
        catch (Exception ex)
        {
            CoreLogger.Error($"SimulatorWindow OnLoad FAILED: {ex}");
            throw;
        }
    }

    private void ConfigureWorld(SimulatedCombatWorld world)
    {
        if (_levelOverride is { } level) world.SetPlayerLevel(level);
        world.SetSkillSpeed(_skillSpeedOverride);
        world.SetSpellSpeed(_spellSpeedOverride);
        var baseStats = SimulatedCombatStats.Level100Base;
        world.SetCombatStats(new SimulatedCombatStats(
            _criticalHitOverride ?? baseStats.CriticalHit,
            _directHitOverride ?? baseStats.DirectHit,
            _determinationOverride ?? baseStats.Determination));
        if (_replay is not null)
        {
            // The mock host owns the original event queue. Preview seeks use an isolated world.
            _replayPlayer = new ReplayWorldPlayer(world, _replay, _schedule, drainUnpublishedEvents: false);
            _replayPreview = new ReplayPreviewWindow(_replay, _schedule);
        }
        else if (_schedule is not null)
            world.SetSchedule(_schedule);
    }

    private void ReloadRotations()
    {
        if (_rotationManager is null)
            return;

        if (!string.IsNullOrWhiteSpace(_acrDirectory) && Directory.Exists(_acrDirectory))
            _rotationManager.SetAcrRootDirectory(_acrDirectory);

        _rotationManager.ReloadAll();
    }

    protected override void OnUpdateFrame(FrameEventArgs args)
    {
        base.OnUpdateFrame(args);
        try
        {
            if (_replayRunToEnd && _replayPlayer is { } replayPlayer && _replay is not null)
            {
                var remaining = _replay.DurationMs - replayPlayer.ElapsedMs;
                if (remaining <= 0)
                    _replayRunToEnd = false;
                else
                    replayPlayer.Advance(Math.Min(100L, remaining));
            }
            _replayPreview?.Tick(args.Time);
            _host?.MockFramework.TriggerFrame();
        }
        catch (Exception ex)
        {
            CoreLogger.Error($"OnUpdateFrame error: {ex.Message}");
            if (_smokeMode || _combatSmokeMode) throw;
        }
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        foreach (var c in e.AsString)
        {
            if (c >= 32)
                _imGuiRenderer.AddInputCharacter(c);
        }
    }

    protected override void OnKeyDown(KeyboardKeyEventArgs e)
    {
        base.OnKeyDown(e);
        _pressedKeys.Add(e.Key);
        var imKey = MapKey(e.Key);
        if (imKey != ImGuiKey.None)
            _imGuiRenderer.UpdateKey(imKey, true);
    }

    protected override void OnKeyUp(KeyboardKeyEventArgs e)
    {
        base.OnKeyUp(e);
        _pressedKeys.Remove(e.Key);
        var imKey = MapKey(e.Key);
        if (imKey != ImGuiKey.None)
            _imGuiRenderer.UpdateKey(imKey, false);
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if ((uint)e.Button < 5u)
            ImGui.GetIO().MouseDown[(int)e.Button] = true;
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if ((uint)e.Button < 5u)
            ImGui.GetIO().MouseDown[(int)e.Button] = false;
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        _pendingWheelX += e.OffsetX;
        _pendingWheelY += e.OffsetY;
    }

    protected override void OnResize(ResizeEventArgs e)
    {
        base.OnResize(e);
        _imGuiRenderer?.UpdateDisplaySize(ClientSize, FramebufferSize);
    }

    protected override void OnRenderFrame(FrameEventArgs args)
    {
        base.OnRenderFrame(args);
        _frameCount++;

        try
        {
            var mousePos = MousePosition;
            for (var i = 0; i < 5; i++)
                _mouseDown[i] = MouseState.IsButtonDown((MouseButton)i);

            var wheelX = _pendingWheelX;
            var wheelY = _pendingWheelY;
            _pendingWheelX = 0f;
            _pendingWheelY = 0f;
            var deltaSeconds = args.Time > 0d ? (float)args.Time : 1f / 60f;

            _imGuiRenderer.UpdateInput(
                ClientSize, FramebufferSize, mousePos, _mouseDown, wheelY,
                _pressedKeys.Contains(Keys.LeftControl) || _pressedKeys.Contains(Keys.RightControl),
                _pressedKeys.Contains(Keys.LeftShift) || _pressedKeys.Contains(Keys.RightShift),
                _pressedKeys.Contains(Keys.LeftAlt) || _pressedKeys.Contains(Keys.RightAlt),
                false,
                wheelH: wheelX,
                deltaSeconds: deltaSeconds
            );

            ImGui.NewFrame();

            // 单一订阅路径：生产窗口与浮层窗格统一挂在 IUiBuilder.Draw 上。
            _host.MockUiBuilder.NotifyDraw();

            DrawSimulatorTools();
            if (_replayPlayer is { } hostPlayer)
                _replayPreview?.Draw(hostPlayer, _world);

            ImGui.Render();

            GL.ClearColor(BackdropGray, BackdropGray, BackdropGray, 1f);
            GL.Clear(ClearBufferMask.ColorBufferBit);
            _imGuiRenderer.Render(FramebufferSize.X, FramebufferSize.Y);
            SwapBuffers();

            if (_frameCount == 1)
            {
                CoreLogger.Info("SimulatorWindow: First frame rendered");
                SmokeSucceeded = true;
                if (_smokeMode && !_combatSmokeMode) Close();
            }

            if (_combatSmokeMode && _combatSmoke!.Advance(_moduleManager!, _rotationManager!, _smokeFrameworkErrors))
                Close();
        }
        catch (Exception ex)
        {
            CoreLogger.Error($"OnRenderFrame error (frame {_frameCount}): {ex.Message}");
            if (_smokeMode) throw;
        }
    }

    private void DrawSimulatorTools()
    {
        if (!ImGui.Begin("Simulator##SimulatorTools"))
        {
            ImGui.End();
            return;
        }

        try
        {
            DrawLogo();
            ImGui.Separator();
            DrawKeyboard();
            ImGui.Separator();
            DrawWorldControls();
        }
        finally
        {
            ImGui.End();
        }
    }

    private void DrawLogo()
    {
        if (!_icons.TryGetLogo(out var logo) || logo is null || logo.Width <= 0)
            return;
        var width = ImGui.GetContentRegionAvail().X;
        ImGui.Image(logo.Handle, new System.Numerics.Vector2(width, width * logo.Height / logo.Width));
    }

    private void DrawKeyboard()
    {
        ImGui.TextUnformatted("Simulator keyboard");
        ImGui.TextDisabled("MockKeyState toggles - the same IKeyState instance the hotkey chain reads");
        _keyboardPanel.Draw();
    }

    private void DrawWorldControls()
    {
        ImGui.TextUnformatted("Simulator host controls");

        var loadedCount = _rotationManager?.Snapshot.LoadedRotationCount ?? 0;
        var currentKey = _rotationManager?.Snapshot.CurrentRotationKey ?? "<none>";
        ImGui.TextUnformatted($"Loaded rotations: {loadedCount}; current: {currentKey}");
        ImGui.TextUnformatted($"Requests: {_world.ActionRequests}; last action: {_world.LastActionId}");
        ImGui.TextUnformatted($"Sim time: {_world.MonotonicTimeMs} ms");

        if (_replayPlayer is { } replayPlayer && _replay is not null)
        {
            ImGui.TextUnformatted(
                $"Replay: {_replay.FightKey} {replayPlayer.ElapsedMs}/{_replay.DurationMs} ms; events {replayPlayer.AppliedEvents}/{_replay.Events.Count}");
            ImGui.TextUnformatted($"Replay phase: {_world.CurrentPhaseId ?? "<none>"} @{_world.PhaseElapsedMs} ms");
            if (ImGui.Button($"Advance +{DefaultAdvanceMs}ms")) replayPlayer.Advance(DefaultAdvanceMs);
            ImGui.SameLine();
            if (ImGui.Button("Run to end")) _replayRunToEnd = true;
            ImGui.SameLine();
            if (ImGui.Button("Reload ACR")) ReloadRotations();
        }
        else
        {
            if (ImGui.Button($"Advance +{DefaultAdvanceMs}ms")) _world.Advance(DefaultAdvanceMs);
            ImGui.SameLine();
            if (ImGui.Button("Advance +1000ms")) _world.Advance(1_000);
            ImGui.SameLine();
            if (ImGui.Button("Reload ACR")) ReloadRotations();
        }

        ImGui.NewLine();
        DrawWorldState();
    }

    private void DrawWorldState()
    {
        ImGui.TextDisabled($"World: level {_world.PlayerLevel}; GCD {_world.GetRemainingGCDMs():F0}/{_world.GetGCDDurationMs():F0} ms; " +
                           $"anim lock {_world.AnimationLock:F0} ms; declared {_world.DeclaredActionCount}");
        if (_world.LastActionId != 0)
            ImGui.TextUnformatted($"Last submitted: {_world.LastActionId}");
        if (_world.LastFailureReason is { } failure)
            ImGui.TextColored(new System.Numerics.Vector4(1, 0.6f, 0.2f, 1), $"Last failure: {_world.LastFailureActionId} - {failure}");
    }

    protected override void OnUnload()
    {
        CoreLogger.Info("SimulatorWindow stopping");
        _coreEntry?.Dispose();
        _host?.Dispose();
        _imGuiRenderer?.Dispose();
        _icons.Dispose();
        if (!ImGui.GetCurrentContext().IsNull)
            ImGui.DestroyContext();
        base.OnUnload();
    }

    private IntPtr GetSimulatorWindowHandle()
    {
        try
        {
            using var process = Process.GetCurrentProcess();
            process.Refresh();
            var handle = process.MainWindowHandle;
            CoreLogger.Info($"SimulatorWindow: native window handle 0x{handle.ToInt64():X}");
            return handle;
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"SimulatorWindow: failed to resolve native window handle: {ex.Message}");
            return IntPtr.Zero;
        }
    }

    private static ImGuiKey MapKey(Keys key) => key switch
    {
        Keys.Tab => ImGuiKey.Tab,
        Keys.Left => ImGuiKey.LeftArrow,
        Keys.Right => ImGuiKey.RightArrow,
        Keys.Up => ImGuiKey.UpArrow,
        Keys.Down => ImGuiKey.DownArrow,
        Keys.PageUp => ImGuiKey.PageUp,
        Keys.PageDown => ImGuiKey.PageDown,
        Keys.Home => ImGuiKey.Home,
        Keys.End => ImGuiKey.End,
        Keys.Insert => ImGuiKey.Insert,
        Keys.Delete => ImGuiKey.Delete,
        Keys.Backspace => ImGuiKey.Backspace,
        Keys.Space => ImGuiKey.Space,
        Keys.Enter => ImGuiKey.Enter,
        Keys.Escape => ImGuiKey.Escape,
        Keys.LeftControl => ImGuiKey.LeftCtrl,
        Keys.LeftShift => ImGuiKey.LeftShift,
        Keys.LeftAlt => ImGuiKey.LeftAlt,
        Keys.LeftSuper => ImGuiKey.LeftSuper,
        Keys.RightControl => ImGuiKey.RightCtrl,
        Keys.RightShift => ImGuiKey.RightShift,
        Keys.RightAlt => ImGuiKey.RightAlt,
        Keys.RightSuper => ImGuiKey.RightSuper,
        Keys.A => ImGuiKey.A,
        Keys.B => ImGuiKey.B,
        Keys.C => ImGuiKey.C,
        Keys.D => ImGuiKey.D,
        Keys.E => ImGuiKey.E,
        Keys.F => ImGuiKey.F,
        Keys.G => ImGuiKey.G,
        Keys.H => ImGuiKey.H,
        Keys.I => ImGuiKey.I,
        Keys.J => ImGuiKey.J,
        Keys.K => ImGuiKey.K,
        Keys.L => ImGuiKey.L,
        Keys.M => ImGuiKey.M,
        Keys.N => ImGuiKey.N,
        Keys.O => ImGuiKey.O,
        Keys.P => ImGuiKey.P,
        Keys.Q => ImGuiKey.Q,
        Keys.R => ImGuiKey.R,
        Keys.S => ImGuiKey.S,
        Keys.T => ImGuiKey.T,
        Keys.U => ImGuiKey.U,
        Keys.V => ImGuiKey.V,
        Keys.W => ImGuiKey.W,
        Keys.X => ImGuiKey.X,
        Keys.Y => ImGuiKey.Y,
        Keys.Z => ImGuiKey.Z,
        Keys.F1 => ImGuiKey.F1,
        Keys.F2 => ImGuiKey.F2,
        Keys.F3 => ImGuiKey.F3,
        Keys.F4 => ImGuiKey.F4,
        Keys.F5 => ImGuiKey.F5,
        Keys.F6 => ImGuiKey.F6,
        Keys.F7 => ImGuiKey.F7,
        Keys.F8 => ImGuiKey.F8,
        Keys.F9 => ImGuiKey.F9,
        Keys.F10 => ImGuiKey.F10,
        Keys.F11 => ImGuiKey.F11,
        Keys.F12 => ImGuiKey.F12,
        Keys.CapsLock => ImGuiKey.CapsLock,
        Keys.ScrollLock => ImGuiKey.ScrollLock,
        Keys.NumLock => ImGuiKey.NumLock,
        Keys.PrintScreen => ImGuiKey.PrintScreen,
        Keys.Pause => ImGuiKey.Pause,
        Keys.GraveAccent => ImGuiKey.GraveAccent,
        Keys.Minus => ImGuiKey.Minus,
        Keys.Equal => ImGuiKey.Equal,
        Keys.LeftBracket => ImGuiKey.LeftBracket,
        Keys.RightBracket => ImGuiKey.RightBracket,
        Keys.Semicolon => ImGuiKey.Semicolon,
        Keys.Apostrophe => ImGuiKey.Apostrophe,
        Keys.Comma => ImGuiKey.Comma,
        Keys.Period => ImGuiKey.Period,
        Keys.Slash => ImGuiKey.Slash,
        Keys.Backslash => ImGuiKey.Backslash,
        _ => ImGuiKey.None,
    };

    private static void ReplaceSingleton<TService>(IServiceCollection services, TService instance) where TService : class
    {
        for (var i = services.Count - 1; i >= 0; i--)
            if (services[i].ServiceType == typeof(TService)) services.RemoveAt(i);
        services.AddSingleton(instance);
    }
}
