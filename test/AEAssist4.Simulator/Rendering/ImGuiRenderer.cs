using System.Runtime.InteropServices;
using System.Text;
using Dalamud.Bindings.ImGui;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;
using OTKVector2 = OpenTK.Mathematics.Vector2;

// 手写 OpenGL3 的 ImGui 渲染后端（shader + VBO/IBO + 字体纹理）。
namespace AEAssist4.Simulator.Rendering;

public unsafe class ImGuiRenderer : IDisposable
{
    private int _shaderProgram;
    private int _vertexArray;
    private int _vertexBuffer;
    private int _indexBuffer;
    private int _fontTexture;
    private int _uniformProjection;
    private int _vboCapacity;
    private int _iboCapacity;
    private bool _disposed;

    // 固定的 UTF-8 缓冲区，为 io.IniFilename 提供后端存储，使 ImGui 将布局文件读写在模拟器可执行文件旁而非工作目录。
    private byte[]? _iniFilenameBytes;
    private GCHandle _iniFilenameHandle;

    private static readonly string VertexShader = """
        #version 330 core
        layout (location = 0) in vec2 aPosition;
        layout (location = 1) in vec2 aUV;
        layout (location = 2) in vec4 aColor;
        uniform mat4 uProjection;
        out vec2 vUV;
        out vec4 vColor;
        void main() {
            vUV = aUV;
            vColor = aColor;
            gl_Position = uProjection * vec4(aPosition, 0.0, 1.0);
        }
        """;

    private static readonly string FragmentShader = """
        #version 330 core
        in vec2 vUV;
        in vec4 vColor;
        out vec4 fColor;
        uniform sampler2D uTexture;
        void main() {
            fColor = vColor * texture(uTexture, vUV);
        }
        """;

    public void Initialize(Vector2i clientSize, Vector2i framebufferSize)
    {
        var io = ImGui.GetIO();
        ApplyDisplaySize(io, clientSize, framebufferSize);
        ApplyIniFilename(io);

        // 强制使用较宽图集，使完整 CJK 字形范围落在单张纹理页内。
        // Dalamud 的 cimgui 在高度超过 4096 时会拆分为多页 4k 图集，而下文仅上传第 0 页，因此保持单页。
        io.Fonts.TexDesiredWidth = 4096;

        AddFonts(io);

        CompileShaders();
        CreateFontTexture();

        _vertexArray = GL.GenVertexArray();
        _vertexBuffer = GL.GenBuffer();
        _indexBuffer = GL.GenBuffer();

        // 配置 VAO 顶点属性指针（设置属性前必须先绑定 VAO）。
        GL.BindVertexArray(_vertexArray);
        GL.BindBuffer(BufferTarget.ArrayBuffer, _vertexBuffer);
        GL.BindBuffer(BufferTarget.ElementArrayBuffer, _indexBuffer);

        GL.EnableVertexAttribArray(0);
        GL.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, 20, 0);
        GL.EnableVertexAttribArray(1);
        GL.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, 20, 8);
        GL.EnableVertexAttribArray(2);
        GL.VertexAttribPointer(2, 4, VertexAttribPointerType.UnsignedByte, true, 20, 16);

        GL.BindVertexArray(0);
    }

    public void UpdateDisplaySize(Vector2i clientSize, Vector2i framebufferSize)
    {
        ApplyDisplaySize(ImGui.GetIO(), clientSize, framebufferSize);
    }

    public void UpdateInput(Vector2i clientSize, Vector2i framebufferSize,
        OTKVector2 mousePos, bool[] mouseDown, float wheel,
        bool ctrl, bool shift, bool alt, bool super,
        float wheelH = 0f, float deltaSeconds = 1f / 60f)
    {
        var io = ImGui.GetIO();
        ApplyDisplaySize(io, clientSize, framebufferSize);
        io.DeltaTime = deltaSeconds > 0f ? deltaSeconds : 1f / 60f;
        io.MousePos = new System.Numerics.Vector2(mousePos.X, mousePos.Y);

        for (var i = 0; i < 5 && i < mouseDown.Length; i++)
            io.MouseDown[i] = mouseDown[i];

        io.MouseWheel = wheel;
        io.MouseWheelH = wheelH;
        io.KeyCtrl = ctrl;
        io.KeyShift = shift;
        io.KeyAlt = alt;
        io.KeySuper = super;
    }

    private static void ApplyDisplaySize(ImGuiIOPtr io, Vector2i clientSize, Vector2i framebufferSize)
    {
        // 必须传客户区尺寸（OpenTK 的 ClientSize），不能传 Size：后者含标题栏和边框，会和客户区坐标系的鼠标位置错位。
        io.DisplaySize = new System.Numerics.Vector2(clientSize.X, clientSize.Y);
        var sx = clientSize.X > 0 ? (float)framebufferSize.X / clientSize.X : 1f;
        var sy = clientSize.Y > 0 ? (float)framebufferSize.Y / clientSize.Y : 1f;
        io.DisplayFramebufferScale = new System.Numerics.Vector2(sx, sy);
    }

    private void ApplyIniFilename(ImGuiIOPtr io)
    {
        // 将 imgui.ini 放在模拟器 exe 旁，避免污染仓库根目录（无论从哪个工作目录启动）。
        var path = Path.Combine(AppContext.BaseDirectory, "simulator_imgui.ini") + "\0";
        _iniFilenameBytes = Encoding.UTF8.GetBytes(path);
        _iniFilenameHandle = GCHandle.Alloc(_iniFilenameBytes, GCHandleType.Pinned);
        io.IniFilename = (byte*)_iniFilenameHandle.AddrOfPinnedObject();
    }

    private static void AddFonts(ImGuiIOPtr io)
    {
        // 按优先级查找支持中文的字体：
        //   1. Dalamud 资源目录（先 XIVLauncherCN 后 XIVLauncher）— Noto Sans CJK SC
        //   2. Windows 系统字体 — 微软雅黑 / 黑体
        //   3. ImGui 默认字体（无 CJK 字形，兜底）
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var candidates = new[]
        {
            Path.Combine(appData, @"XIVLauncherCN\dalamudAssets\dev\UIRes\NotoSansCJKsc-Medium.otf"),
            Path.Combine(appData, @"XIVLauncher\dalamudAssets\dev\UIRes\NotoSansCJKsc-Medium.otf"),
            Path.Combine(appData, @"XIVLauncherCN\dalamudAssets\dev\UIRes\NotoSansCJK-Regular.ttc"),
            Path.Combine(appData, @"XIVLauncher\dalamudAssets\dev\UIRes\NotoSansCJK-Regular.ttc"),
            @"C:\Windows\Fonts\msyh.ttc",
            @"C:\Windows\Fonts\simhei.ttf",
        };

        var fontPath = candidates.FirstOrDefault(File.Exists);
        if (fontPath == null)
        {
            io.Fonts.AddFontDefault();
            return;
        }

        var ranges = io.Fonts.GetGlyphRangesChineseFull();
        io.Fonts.AddFontFromFileTTF(fontPath, 22f, null, ranges);
    }

    public void UpdateKey(ImGuiKey key, bool down)
    {
        ImGui.GetIO().AddKeyEvent(key, down);
    }

    public void AddInputCharacter(char c)
    {
        ImGui.GetIO().AddInputCharacter(c);
    }

    public void Render(int displayW, int displayH)
    {
        if (displayW <= 0 || displayH <= 0)
            return;

        var drawData = ImGui.GetDrawData();
        if (drawData.CmdListsCount == 0 || drawData.DisplaySize.X <= 0f || drawData.DisplaySize.Y <= 0f)
            return;

        GL.Enable(EnableCap.Blend);
        GL.BlendEquation(BlendEquationMode.FuncAdd);
        GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        GL.Disable(EnableCap.CullFace);
        GL.Disable(EnableCap.DepthTest);
        GL.Enable(EnableCap.ScissorTest);

        GL.Viewport(0, 0, displayW, displayH);

        var l = drawData.DisplayPos.X;
        var r = drawData.DisplayPos.X + drawData.DisplaySize.X;
        var t = drawData.DisplayPos.Y;
        var b = drawData.DisplayPos.Y + drawData.DisplaySize.Y;

        var projection = new Matrix4(
            2f / (r - l), 0f, 0f, 0f,
            0f, 2f / (t - b), 0f, 0f,
            0f, 0f, -1f, 0f,
            (r + l) / (l - r), (t + b) / (b - t), 0f, 1f
        );

        GL.UseProgram(_shaderProgram);
        GL.UniformMatrix4(_uniformProjection, false, ref projection);
        GL.BindVertexArray(_vertexArray);

        var clipOff = drawData.DisplayPos;
        var clipScale = drawData.FramebufferScale;

        for (var n = 0; n < drawData.CmdListsCount; n++)
        {
            var cmdListPtr = drawData.CmdLists[n];
            var vtxBufferPtr = &cmdListPtr->VtxBuffer;
            var idxBufferPtr = &cmdListPtr->IdxBuffer;
            var cmdBufferPtr = &cmdListPtr->CmdBuffer;

            var vtxSize = vtxBufferPtr->Size * 20;
            var vtxData = vtxBufferPtr->Data;

            GL.BindBuffer(BufferTarget.ArrayBuffer, _vertexBuffer);
            if (vtxSize > _vboCapacity)
            {
                _vboCapacity = vtxSize + 4096;
                GL.BufferData(BufferTarget.ArrayBuffer, _vboCapacity, IntPtr.Zero, BufferUsageHint.DynamicDraw);
            }
            GL.BufferSubData(BufferTarget.ArrayBuffer, IntPtr.Zero, vtxSize, (IntPtr)vtxData);

            var idxSize = idxBufferPtr->Size * sizeof(ushort);
            var idxData = idxBufferPtr->Data;

            GL.BindBuffer(BufferTarget.ElementArrayBuffer, _indexBuffer);
            if (idxSize > _iboCapacity)
            {
                _iboCapacity = idxSize + 4096;
                GL.BufferData(BufferTarget.ElementArrayBuffer, _iboCapacity, IntPtr.Zero, BufferUsageHint.DynamicDraw);
            }
            GL.BufferSubData(BufferTarget.ElementArrayBuffer, IntPtr.Zero, idxSize, (IntPtr)idxData);

            var cmdCount = cmdBufferPtr->Size;
            var cmds = (ImDrawCmd*)cmdBufferPtr->Data;

            for (var cmd_i = 0; cmd_i < cmdCount; cmd_i++)
            {
                var cmd = cmds[cmd_i];
                if ((IntPtr)cmd.UserCallback != IntPtr.Zero) continue;

                var clipRect = cmd.ClipRect;
                var clipX = (int)((clipRect.X - clipOff.X) * clipScale.X);
                var clipY = (int)((clipRect.Y - clipOff.Y) * clipScale.Y);
                var clipW = (int)((clipRect.Z - clipRect.X) * clipScale.X);
                var clipH = (int)((clipRect.W - clipRect.Y) * clipScale.Y);

                if (clipW <= 0 || clipH <= 0) continue;

                GL.Scissor(clipX, displayH - (clipY + clipH), clipW, clipH);
                GL.BindTexture(TextureTarget.Texture2D, (int)cmd.TextureId.Handle);

                GL.DrawElementsBaseVertex(PrimitiveType.Triangles, (int)cmd.ElemCount,
                    DrawElementsType.UnsignedShort, (IntPtr)(cmd.IdxOffset * sizeof(ushort)),
                    (int)cmd.VtxOffset);
            }
        }

        GL.Disable(EnableCap.ScissorTest);
        GL.Disable(EnableCap.Blend);
        GL.BindVertexArray(0);
        GL.UseProgram(0);
    }

    private void CompileShaders()
    {
        var vs = GL.CreateShader(ShaderType.VertexShader);
        GL.ShaderSource(vs, VertexShader);
        GL.CompileShader(vs);
        CheckShader(vs, "vertex");

        var fs = GL.CreateShader(ShaderType.FragmentShader);
        GL.ShaderSource(fs, FragmentShader);
        GL.CompileShader(fs);
        CheckShader(fs, "fragment");

        _shaderProgram = GL.CreateProgram();
        GL.AttachShader(_shaderProgram, vs);
        GL.AttachShader(_shaderProgram, fs);
        GL.LinkProgram(_shaderProgram);
        CheckProgram(_shaderProgram);

        GL.DetachShader(_shaderProgram, vs);
        GL.DetachShader(_shaderProgram, fs);
        GL.DeleteShader(vs);
        GL.DeleteShader(fs);

        _uniformProjection = GL.GetUniformLocation(_shaderProgram, "uProjection");
    }

    private void CreateFontTexture()
    {
        var fonts = ImGui.GetIO().Fonts;
        if (!fonts.Build())
        {
            System.Diagnostics.Debug.WriteLine("ImGuiRenderer: ImFontAtlas.Build() failed — no font texture will be created (text will render as black blocks).");
            return;
        }

        byte* pixels = null;
        int width = 0, height = 0, bpp = 0;
        var nativePtr = (ImFontAtlas*)fonts.Handle;
        nativePtr->GetTexDataAsRGBA32(0, ref pixels, ref width, ref height, ref bpp);

        _fontTexture = GL.GenTexture();
        GL.BindTexture(TextureTarget.Texture2D, _fontTexture);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba, width, height, 0,
            PixelFormat.Rgba, PixelType.UnsignedByte, (IntPtr)pixels);

        fonts.SetTexID(0, CreateTextureId(_fontTexture));
    }

    private static ImTextureID CreateTextureId(int handle)
    {
        var id = default(ImTextureID);
        *(int*)&id = handle;
        return id;
    }

    /// <summary>
    /// 将 OpenGL 纹理句柄包装为 <see cref="ImTextureID"/>，供 <see cref="ImGui.Image(ImTextureID, System.Numerics.Vector2)"/> 使用。
    /// </summary>
    public static ImTextureID WrapTexture(int handle) => CreateTextureId(handle);

    private static void CheckShader(int shader, string name)
    {
        GL.GetShader(shader, ShaderParameter.CompileStatus, out int status);
        if (status == 0)
            throw new InvalidOperationException($"Shader '{name}' compile error: {GL.GetShaderInfoLog(shader)}");
    }

    private static void CheckProgram(int program)
    {
        GL.GetProgram(program, GetProgramParameterName.LinkStatus, out int status);
        if (status == 0)
            throw new InvalidOperationException($"Program link error: {GL.GetProgramInfoLog(program)}");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_fontTexture != 0) GL.DeleteTexture(_fontTexture);
        if (_vertexBuffer != 0) GL.DeleteBuffer(_vertexBuffer);
        if (_indexBuffer != 0) GL.DeleteBuffer(_indexBuffer);
        if (_vertexArray != 0) GL.DeleteVertexArray(_vertexArray);
        if (_shaderProgram != 0) GL.DeleteProgram(_shaderProgram);
        if (_iniFilenameHandle.IsAllocated)
        {
            if (!ImGui.GetCurrentContext().IsNull)
            {
                var io = ImGui.GetIO();
                io.IniFilename = null;
            }
            _iniFilenameHandle.Free();
        }
    }
}
