using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ImGuiNET;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using OpenTK.Windowing.Desktop;
using OpenTK.Windowing.GraphicsLibraryFramework;
using ORBAIM.Core;
using NumVec2 = System.Numerics.Vector2;

namespace ORBAIM.Graphics;

public sealed class ImGuiController : IDisposable
{
    private static readonly ushort[] ExtendedUiGlyphRanges =
    [
        0x0020, 0x00FF, // Basic Latin + Latin-1 Supplement (°, ·, ×, ÷)
        0x0100, 0x017F, // Latin Extended-A
        0x2000, 0x206F, // General Punctuation (–, —, •, …)
        0x2190, 0x21FF, // Arrows (← ↑ → ↓)
        0x2500, 0x25FF, // Box Drawing & Geometric Shapes (▲ ▼ ◆ ●)
        0x2700, 0x27BF, // Dingbats (✓ ✕)
        0
    ];

    private static readonly ushort[] FallbackSymbolGlyphRanges =
    [
        0x2000, 0x206F,
        0x2190, 0x21FF,
        0x2500, 0x25FF,
        0x2700, 0x27BF,
        0
    ];

    private static readonly GCHandle PinnedUiRangesHandle = GCHandle.Alloc(ExtendedUiGlyphRanges, GCHandleType.Pinned);
    private static readonly GCHandle PinnedSymbolRangesHandle = GCHandle.Alloc(FallbackSymbolGlyphRanges, GCHandleType.Pinned);

    private bool _frameBegun;
    private int _vertexArray;
    private int _vertexBuffer;
    private int _indexBuffer;
    private int _fontTexture;
    private int _rankBadgeAtlasTexture;
    private int _shader;
    private int _attribLocationTex;
    private int _attribLocationProjMtx;
    private int _windowWidth;
    private int _windowHeight;

    public ImFontPtr BodyFont { get; private set; }
    public ImFontPtr HeadingFont { get; private set; }
    public ImFontPtr DisplayFont { get; private set; }
    public ImFontPtr MonoFont { get; private set; }
    public IntPtr RankBadgeAtlasTextureId { get; private set; }
    public RankBadgeAtlasHeader RankBadgeAtlas { get; private set; }

    public ImGuiController(int width, int height)
    {
        _windowWidth = Math.Max(1, width);
        _windowHeight = Math.Max(1, height);

        IntPtr ctx = ImGui.CreateContext();
        ImGui.SetCurrentContext(ctx);

        var io = ImGui.GetIO();
        io.ConfigFlags |= ImGuiConfigFlags.NavEnableKeyboard;
        io.BackendFlags |= ImGuiBackendFlags.RendererHasVtxOffset;

        LoadFonts(io);
        CreateDeviceResources();
        LoadRankBadgeAtlasTexture();
    }

    private unsafe void LoadFonts(ImGuiIOPtr io)
    {
        string winFonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        string segoe = Path.Combine(winFonts, "segoeui.ttf");
        string segoeSemi = Path.Combine(winFonts, "seguisb.ttf");
        string segoeSym = Path.Combine(winFonts, "seguisym.ttf");
        string consolas = Path.Combine(winFonts, "consola.ttf");
        string arial = Path.Combine(winFonts, "arial.ttf");

        IntPtr uiRangesPtr = PinnedUiRangesHandle.AddrOfPinnedObject();
        IntPtr symRangesPtr = PinnedSymbolRangesHandle.AddrOfPinnedObject();

        string primaryUi = File.Exists(segoe) ? segoe : (File.Exists(arial) ? arial : string.Empty);
        string headingUi = File.Exists(segoeSemi) ? segoeSemi : primaryUi;

        if (!string.IsNullOrEmpty(primaryUi))
        {
            BodyFont = LoadFontWithFallbacks(io, primaryUi, 16.5f, uiRangesPtr, symRangesPtr, segoeSym);
            HeadingFont = LoadFontWithFallbacks(io, headingUi, 21f, uiRangesPtr, symRangesPtr, segoeSym, primaryUi);
            DisplayFont = LoadFontWithFallbacks(io, headingUi, 28f, uiRangesPtr, symRangesPtr, segoeSym, primaryUi);
        }
        else
        {
            BodyFont = io.Fonts.AddFontDefault();
            HeadingFont = BodyFont;
            DisplayFont = BodyFont;
        }

        MonoFont = File.Exists(consolas)
            ? LoadFontWithFallbacks(io, consolas, 14.5f, uiRangesPtr, symRangesPtr, primaryUi, segoeSym)
            : BodyFont;

        RecreateFontDeviceTexture(io);
    }

    private static unsafe ImFontPtr LoadFontWithFallbacks(
        ImGuiIOPtr io,
        string primaryPath,
        float sizePx,
        IntPtr primaryRangesPtr,
        IntPtr fallbackRangesPtr,
        params string[] fallbackPaths)
    {
        var baseCfg = new ImFontConfigPtr(ImGuiNative.ImFontConfig_ImFontConfig());
        ImFontPtr font;
        try
        {
            baseCfg.MergeMode = false;
            baseCfg.PixelSnapH = true;
            baseCfg.OversampleH = 2;
            baseCfg.OversampleV = 2;
            font = io.Fonts.AddFontFromFileTTF(primaryPath, sizePx, baseCfg, primaryRangesPtr);
        }
        finally
        {
            ImGuiNative.ImFontConfig_destroy(baseCfg.NativePtr);
        }

        foreach (string fbPath in fallbackPaths)
        {
            if (string.IsNullOrEmpty(fbPath) ||
                string.Equals(fbPath, primaryPath, StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(fbPath))
            {
                continue;
            }

            var mergeCfg = new ImFontConfigPtr(ImGuiNative.ImFontConfig_ImFontConfig());
            try
            {
                mergeCfg.MergeMode = true;
                mergeCfg.PixelSnapH = true;
                mergeCfg.OversampleH = 2;
                mergeCfg.OversampleV = 2;
                io.Fonts.AddFontFromFileTTF(fbPath, sizePx, mergeCfg, fallbackRangesPtr);
            }
            finally
            {
                ImGuiNative.ImFontConfig_destroy(mergeCfg.NativePtr);
            }
        }

        return font;
    }

    private void RecreateFontDeviceTexture(ImGuiIOPtr io)
    {
        io.Fonts.GetTexDataAsRGBA32(out IntPtr pixels, out int width, out int height, out _);

        _fontTexture = GL.GenTexture();
        GL.BindTexture(TextureTarget.Texture2D, _fontTexture);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        GL.PixelStore(PixelStoreParameter.UnpackRowLength, 0);
        GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba, width, height, 0, PixelFormat.Rgba, PixelType.UnsignedByte, pixels);
        GL.BindTexture(TextureTarget.Texture2D, 0);

        io.Fonts.SetTexID((IntPtr)_fontTexture);
        io.Fonts.ClearTexData();
    }

    private unsafe void LoadRankBadgeAtlasTexture()
    {
        try
        {
            byte[]? raw = LoadEmbeddedOrDiskResource(
                "ORBAIM.Resources.rank_badges.rgba",
                Path.Combine("Resources", "rank_badges.rgba"));
            if (raw is null || !RankBadgeAtlasLayout.TryParseHeader(raw, out var header))
                return;

            _rankBadgeAtlasTexture = GL.GenTexture();
            GL.BindTexture(TextureTarget.Texture2D, _rankBadgeAtlasTexture);
            GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
            GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
            GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
            GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
            GL.PixelStore(PixelStoreParameter.UnpackRowLength, 0);
            GL.PixelStore(PixelStoreParameter.UnpackAlignment, 4);

            fixed (byte* pxPtr = &raw[RankBadgeAtlasLayout.HeaderBytes])
            {
                GL.TexImage2D(
                    TextureTarget.Texture2D,
                    0,
                    PixelInternalFormat.Rgba,
                    header.Width,
                    header.Height,
                    0,
                    PixelFormat.Rgba,
                    PixelType.UnsignedByte,
                    (IntPtr)pxPtr);
            }

            GL.BindTexture(TextureTarget.Texture2D, 0);
            RankBadgeAtlasTextureId = (IntPtr)_rankBadgeAtlasTexture;
            RankBadgeAtlas = header;
        }
        catch
        {
            if (_rankBadgeAtlasTexture != 0)
            {
                GL.DeleteTexture(_rankBadgeAtlasTexture);
                _rankBadgeAtlasTexture = 0;
            }
            RankBadgeAtlasTextureId = IntPtr.Zero;
            RankBadgeAtlas = default;
        }
    }

    private static byte[]? LoadEmbeddedOrDiskResource(string resourceName, string relativeDiskFallback)
    {
        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream(resourceName);
        if (stream is not null)
        {
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            return ms.ToArray();
        }

        string diskPath = Path.Combine(AppContext.BaseDirectory, relativeDiskFallback);
        return File.Exists(diskPath) ? File.ReadAllBytes(diskPath) : null;
    }

    private void CreateDeviceResources()
    {
        const string vertSrc = """
            #version 330 core
            uniform mat4 projection_matrix;
            layout(location = 0) in vec2 in_position;
            layout(location = 1) in vec2 in_texCoord;
            layout(location = 2) in vec4 in_color;
            out vec4 color;
            out vec2 texCoord;
            void main()
            {
                gl_Position = projection_matrix * vec4(in_position, 0, 1);
                color = in_color;
                texCoord = in_texCoord;
            }
            """;

        const string fragSrc = """
            #version 330 core
            uniform sampler2D in_fontTexture;
            in vec4 color;
            in vec2 texCoord;
            out vec4 outputColor;
            void main()
            {
                outputColor = color * texture(in_fontTexture, texCoord);
            }
            """;

        int vert = GL.CreateShader(ShaderType.VertexShader);
        GL.ShaderSource(vert, vertSrc);
        GL.CompileShader(vert);

        int frag = GL.CreateShader(ShaderType.FragmentShader);
        GL.ShaderSource(frag, fragSrc);
        GL.CompileShader(frag);

        _shader = GL.CreateProgram();
        GL.AttachShader(_shader, vert);
        GL.AttachShader(_shader, frag);
        GL.LinkProgram(_shader);
        GL.DetachShader(_shader, vert);
        GL.DetachShader(_shader, frag);
        GL.DeleteShader(vert);
        GL.DeleteShader(frag);

        _attribLocationTex = GL.GetUniformLocation(_shader, "in_fontTexture");
        _attribLocationProjMtx = GL.GetUniformLocation(_shader, "projection_matrix");

        _vertexArray = GL.GenVertexArray();
        _vertexBuffer = GL.GenBuffer();
        _indexBuffer = GL.GenBuffer();

        GL.BindVertexArray(_vertexArray);
        GL.BindBuffer(BufferTarget.ArrayBuffer, _vertexBuffer);
        GL.BindBuffer(BufferTarget.ElementArrayBuffer, _indexBuffer);

        int stride = Unsafe.SizeOf<ImDrawVert>();
        GL.EnableVertexAttribArray(0);
        GL.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, stride, 0);
        GL.EnableVertexAttribArray(1);
        GL.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, stride, 8);
        GL.EnableVertexAttribArray(2);
        GL.VertexAttribPointer(2, 4, VertexAttribPointerType.UnsignedByte, true, stride, 16);

        GL.BindVertexArray(0);
    }

    public void WindowResized(int width, int height)
    {
        _windowWidth = Math.Max(1, width);
        _windowHeight = Math.Max(1, height);
    }

    public void Update(GameWindow wnd, float deltaSeconds, bool allowMouseInteraction = true)
    {
        if (_frameBegun) ImGui.Render();

        var io = ImGui.GetIO();
        io.DisplaySize = new NumVec2(_windowWidth, _windowHeight);
        io.DisplayFramebufferScale = NumVec2.One;
        io.DeltaTime = deltaSeconds > 0f ? deltaSeconds : 1f / 60f;

        if (allowMouseInteraction)
        {
            var m = wnd.MouseState;
            io.AddMousePosEvent(m.X, m.Y);
            io.AddMouseButtonEvent(0, m.IsButtonDown(MouseButton.Left));
            io.AddMouseButtonEvent(1, m.IsButtonDown(MouseButton.Right));
            io.AddMouseButtonEvent(2, m.IsButtonDown(MouseButton.Middle));
        }
        else
        {
            io.AddMousePosEvent(-10000f, -10000f);
            io.AddMouseButtonEvent(0, false);
            io.AddMouseButtonEvent(1, false);
            io.AddMouseButtonEvent(2, false);
        }

        var kb = wnd.KeyboardState;
        io.AddKeyEvent(ImGuiKey.ModCtrl, kb.IsKeyDown(Keys.LeftControl) || kb.IsKeyDown(Keys.RightControl));
        io.AddKeyEvent(ImGuiKey.ModShift, kb.IsKeyDown(Keys.LeftShift) || kb.IsKeyDown(Keys.RightShift));
        io.AddKeyEvent(ImGuiKey.ModAlt, kb.IsKeyDown(Keys.LeftAlt) || kb.IsKeyDown(Keys.RightAlt));
        io.AddKeyEvent(ImGuiKey.ModSuper, kb.IsKeyDown(Keys.LeftSuper) || kb.IsKeyDown(Keys.RightSuper));

        ImGui.NewFrame();
        _frameBegun = true;
    }

    public void KeyEvent(Keys key, bool isDown)
    {
        ImGuiKey mapped = MapKey(key);
        if (mapped != ImGuiKey.None)
        {
            ImGui.GetIO().AddKeyEvent(mapped, isDown);
        }
    }

    public void PressChar(char c)
    {
        ImGui.GetIO().AddInputCharacter(c);
    }

    public void MouseScroll(OpenTK.Mathematics.Vector2 offset)
    {
        ImGui.GetIO().AddMouseWheelEvent(offset.X, offset.Y);
    }

    public unsafe void Render()
    {
        if (!_frameBegun) return;
        _frameBegun = false;

        ImGui.Render();
        var drawData = ImGui.GetDrawData();
        if (drawData.CmdListsCount == 0) return;

        int prevProgram = GL.GetInteger(GetPName.CurrentProgram);
        int prevVao = GL.GetInteger(GetPName.VertexArrayBinding);
        int prevTex = GL.GetInteger(GetPName.TextureBinding2D);
        bool prevBlend = GL.IsEnabled(EnableCap.Blend);
        bool prevCull = GL.IsEnabled(EnableCap.CullFace);
        bool prevDepth = GL.IsEnabled(EnableCap.DepthTest);
        bool prevScissor = GL.IsEnabled(EnableCap.ScissorTest);

        GL.Enable(EnableCap.Blend);
        GL.BlendEquation(BlendEquationMode.FuncAdd);
        GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        GL.Disable(EnableCap.CullFace);
        GL.Disable(EnableCap.DepthTest);
        GL.Enable(EnableCap.ScissorTest);

        float l = drawData.DisplayPos.X;
        float r = drawData.DisplayPos.X + drawData.DisplaySize.X;
        float t = drawData.DisplayPos.Y;
        float b = drawData.DisplayPos.Y + drawData.DisplaySize.Y;
        Matrix4 ortho = Matrix4.CreateOrthographicOffCenter(l, r, b, t, -1f, 1f);

        GL.UseProgram(_shader);
        GL.Uniform1(_attribLocationTex, 0);
        GL.UniformMatrix4(_attribLocationProjMtx, false, ref ortho);
        GL.ActiveTexture(TextureUnit.Texture0);
        GL.BindVertexArray(_vertexArray);

        for (int n = 0; n < drawData.CmdListsCount; n++)
        {
            ImDrawListPtr cmdList = drawData.CmdLists[n];
            int vtxBytes = cmdList.VtxBuffer.Size * Unsafe.SizeOf<ImDrawVert>();
            int idxBytes = cmdList.IdxBuffer.Size * sizeof(ushort);

            GL.BindBuffer(BufferTarget.ArrayBuffer, _vertexBuffer);
            GL.BufferData(BufferTarget.ArrayBuffer, vtxBytes, cmdList.VtxBuffer.Data, BufferUsageHint.StreamDraw);

            GL.BindBuffer(BufferTarget.ElementArrayBuffer, _indexBuffer);
            GL.BufferData(BufferTarget.ElementArrayBuffer, idxBytes, cmdList.IdxBuffer.Data, BufferUsageHint.StreamDraw);

            for (int cmdI = 0; cmdI < cmdList.CmdBuffer.Size; cmdI++)
            {
                ImDrawCmdPtr pcmd = cmdList.CmdBuffer[cmdI];
                if (pcmd.UserCallback != IntPtr.Zero) continue;

                var clip = pcmd.ClipRect;
                int x = (int)(clip.X - drawData.DisplayPos.X);
                int y = (int)(_windowHeight - (clip.W - drawData.DisplayPos.Y));
                int w = Math.Max(0, (int)(clip.Z - clip.X));
                int h = Math.Max(0, (int)(clip.W - clip.Y));
                GL.Scissor(x, y, w, h);

                GL.BindTexture(TextureTarget.Texture2D, (int)pcmd.TextureId);
                GL.DrawElementsBaseVertex(
                    PrimitiveType.Triangles,
                    (int)pcmd.ElemCount,
                    DrawElementsType.UnsignedShort,
                    (IntPtr)(pcmd.IdxOffset * sizeof(ushort)),
                    (int)pcmd.VtxOffset);
            }
        }

        GL.UseProgram(prevProgram);
        GL.BindVertexArray(prevVao);
        GL.BindTexture(TextureTarget.Texture2D, prevTex);
        if (!prevBlend) GL.Disable(EnableCap.Blend);
        if (prevCull) GL.Enable(EnableCap.CullFace);
        if (prevDepth) GL.Enable(EnableCap.DepthTest);
        if (!prevScissor) GL.Disable(EnableCap.ScissorTest);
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
        Keys.KeyPadEnter => ImGuiKey.KeypadEnter,
        Keys.Escape => ImGuiKey.Escape,
        Keys.Apostrophe => ImGuiKey.Apostrophe,
        Keys.Comma => ImGuiKey.Comma,
        Keys.Minus => ImGuiKey.Minus,
        Keys.Period => ImGuiKey.Period,
        Keys.Slash => ImGuiKey.Slash,
        Keys.Semicolon => ImGuiKey.Semicolon,
        Keys.Equal => ImGuiKey.Equal,
        Keys.LeftBracket => ImGuiKey.LeftBracket,
        Keys.Backslash => ImGuiKey.Backslash,
        Keys.RightBracket => ImGuiKey.RightBracket,
        Keys.GraveAccent => ImGuiKey.GraveAccent,
        Keys.LeftControl or Keys.RightControl => ImGuiKey.ModCtrl,
        Keys.LeftShift or Keys.RightShift => ImGuiKey.ModShift,
        Keys.LeftAlt or Keys.RightAlt => ImGuiKey.ModAlt,
        Keys.LeftSuper or Keys.RightSuper => ImGuiKey.ModSuper,
        >= Keys.D0 and <= Keys.D9 => ImGuiKey._0 + (key - Keys.D0),
        >= Keys.A and <= Keys.Z => ImGuiKey.A + (key - Keys.A),
        >= Keys.F1 and <= Keys.F12 => ImGuiKey.F1 + (key - Keys.F1),
        >= Keys.KeyPad0 and <= Keys.KeyPad9 => ImGuiKey.Keypad0 + (key - Keys.KeyPad0),
        _ => ImGuiKey.None
    };

    public void Dispose()
    {
        if (_rankBadgeAtlasTexture != 0)
        {
            GL.DeleteTexture(_rankBadgeAtlasTexture);
            _rankBadgeAtlasTexture = 0;
            RankBadgeAtlasTextureId = IntPtr.Zero;
        }
        GL.DeleteTexture(_fontTexture);
        GL.DeleteBuffer(_vertexBuffer);
        GL.DeleteBuffer(_indexBuffer);
        GL.DeleteVertexArray(_vertexArray);
        GL.DeleteProgram(_shader);
    }
}
