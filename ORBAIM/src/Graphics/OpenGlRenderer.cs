using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;

namespace ORBAIM.Graphics;

public sealed class ShaderProgram : IDisposable
{
    public int Handle { get; }

    public ShaderProgram(string vertexPath, string fragmentPath)
    {
        string vertSource = File.ReadAllText(vertexPath);
        string fragSource = File.ReadAllText(fragmentPath);

        int vert = CompileShader(ShaderType.VertexShader, vertSource, vertexPath);
        int frag = CompileShader(ShaderType.FragmentShader, fragSource, fragmentPath);

        Handle = GL.CreateProgram();
        GL.AttachShader(Handle, vert);
        GL.AttachShader(Handle, frag);
        GL.LinkProgram(Handle);

        GL.GetProgram(Handle, GetProgramParameterName.LinkStatus, out int status);
        if (status == 0)
        {
            string log = GL.GetProgramInfoLog(Handle);
            throw new InvalidOperationException($"OpenGL program link failed: {log}");
        }

        GL.DetachShader(Handle, vert);
        GL.DetachShader(Handle, frag);
        GL.DeleteShader(vert);
        GL.DeleteShader(frag);
    }

    private static int CompileShader(ShaderType type, string source, string path)
    {
        int shader = GL.CreateShader(type);
        GL.ShaderSource(shader, source);
        GL.CompileShader(shader);
        GL.GetShader(shader, ShaderParameter.CompileStatus, out int status);
        if (status == 0)
        {
            string log = GL.GetShaderInfoLog(shader);
            throw new InvalidOperationException($"OpenGL shader compile failed ({path}): {log}");
        }
        return shader;
    }

    public void Use() => GL.UseProgram(Handle);

    public void SetMatrix4(string name, Matrix4 value)
    {
        int loc = GL.GetUniformLocation(Handle, name);
        if (loc >= 0) GL.UniformMatrix4(loc, false, ref value);
    }

    public void SetVector3(string name, Vector3 value)
    {
        int loc = GL.GetUniformLocation(Handle, name);
        if (loc >= 0) GL.Uniform3(loc, value);
    }

    public void SetFloat(string name, float value)
    {
        int loc = GL.GetUniformLocation(Handle, name);
        if (loc >= 0) GL.Uniform1(loc, value);
    }

    public void Dispose() => GL.DeleteProgram(Handle);
}

public sealed class MeshBuffer : IDisposable
{
    public int Vao { get; }
    public int Vbo { get; }
    public int Ebo { get; }
    public int IndexCount { get; }

    public MeshBuffer(float[] vertices, uint[] indices)
    {
        IndexCount = indices.Length;
        Vao = GL.GenVertexArray();
        Vbo = GL.GenBuffer();
        Ebo = GL.GenBuffer();

        GL.BindVertexArray(Vao);
        GL.BindBuffer(BufferTarget.ArrayBuffer, Vbo);
        GL.BufferData(BufferTarget.ArrayBuffer, vertices.Length * sizeof(float), vertices, BufferUsageHint.StaticDraw);

        GL.BindBuffer(BufferTarget.ElementArrayBuffer, Ebo);
        GL.BufferData(BufferTarget.ElementArrayBuffer, indices.Length * sizeof(uint), indices, BufferUsageHint.StaticDraw);

        const int stride = 6 * sizeof(float);
        GL.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, stride, 0);
        GL.EnableVertexAttribArray(0);
        GL.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, stride, 3 * sizeof(float));
        GL.EnableVertexAttribArray(1);
        GL.BindVertexArray(0);
    }

    public void Draw()
    {
        GL.BindVertexArray(Vao);
        GL.DrawElements(PrimitiveType.Triangles, IndexCount, DrawElementsType.UnsignedInt, 0);
    }

    public void Dispose()
    {
        GL.DeleteBuffer(Ebo);
        GL.DeleteBuffer(Vbo);
        GL.DeleteVertexArray(Vao);
    }

    public static MeshBuffer CreateSphere(int stacks = 22, int slices = 30)
    {
        var verts = new List<float>();
        var inds = new List<uint>();

        for (int i = 0; i <= stacks; i++)
        {
            float phi = MathF.PI * i / stacks;
            for (int j = 0; j <= slices; j++)
            {
                float theta = 2f * MathF.PI * j / slices;
                float x = MathF.Sin(phi) * MathF.Cos(theta);
                float y = MathF.Cos(phi);
                float z = MathF.Sin(phi) * MathF.Sin(theta);
                verts.AddRange([x, y, z, x, y, z]);
            }
        }

        for (int i = 0; i < stacks; i++)
        {
            for (int j = 0; j < slices; j++)
            {
                uint first = (uint)(i * (slices + 1) + j);
                uint second = (uint)(first + slices + 1);
                inds.AddRange([first, second, first + 1, second, second + 1, first + 1]);
            }
        }

        return new MeshBuffer(verts.ToArray(), inds.ToArray());
    }

    public static MeshBuffer CreateTorus(float majorRadius = 1.06f, float minorRadius = 0.055f, int majorSegs = 32, int minorSegs = 12)
    {
        var verts = new List<float>();
        var inds = new List<uint>();

        for (int i = 0; i <= majorSegs; i++)
        {
            float u = 2f * MathF.PI * i / majorSegs;
            float cosU = MathF.Cos(u);
            float sinU = MathF.Sin(u);
            for (int j = 0; j <= minorSegs; j++)
            {
                float v = 2f * MathF.PI * j / minorSegs;
                float cosV = MathF.Cos(v);
                float sinV = MathF.Sin(v);

                float x = (majorRadius + minorRadius * cosV) * cosU;
                float y = minorRadius * sinV;
                float z = (majorRadius + minorRadius * cosV) * sinU;

                float nx = cosV * cosU;
                float ny = sinV;
                float nz = cosV * sinU;
                verts.AddRange([x, y, z, nx, ny, nz]);
            }
        }

        for (int i = 0; i < majorSegs; i++)
        {
            for (int j = 0; j < minorSegs; j++)
            {
                uint a = (uint)(i * (minorSegs + 1) + j);
                uint b = (uint)((i + 1) * (minorSegs + 1) + j);
                uint c = (uint)(a + 1);
                uint d = (uint)(b + 1);
                inds.AddRange([a, b, c, b, d, c]);
            }
        }

        return new MeshBuffer(verts.ToArray(), inds.ToArray());
    }

    public static MeshBuffer CreateBox()
    {
        float[] verts =
        [
            // Front (+Z)
            -0.5f,-0.5f, 0.5f,  0, 0, 1,   0.5f,-0.5f, 0.5f,  0, 0, 1,   0.5f, 0.5f, 0.5f,  0, 0, 1,  -0.5f, 0.5f, 0.5f,  0, 0, 1,
            // Back (-Z)
             0.5f,-0.5f,-0.5f,  0, 0,-1,  -0.5f,-0.5f,-0.5f,  0, 0,-1,  -0.5f, 0.5f,-0.5f,  0, 0,-1,   0.5f, 0.5f,-0.5f,  0, 0,-1,
            // Left (-X)
            -0.5f,-0.5f,-0.5f, -1, 0, 0,  -0.5f,-0.5f, 0.5f, -1, 0, 0,  -0.5f, 0.5f, 0.5f, -1, 0, 0,  -0.5f, 0.5f,-0.5f, -1, 0, 0,
            // Right (+X)
             0.5f,-0.5f, 0.5f,  1, 0, 0,   0.5f,-0.5f,-0.5f,  1, 0, 0,   0.5f, 0.5f,-0.5f,  1, 0, 0,   0.5f, 0.5f, 0.5f,  1, 0, 0,
            // Top (+Y)
            -0.5f, 0.5f, 0.5f,  0, 1, 0,   0.5f, 0.5f, 0.5f,  0, 1, 0,   0.5f, 0.5f,-0.5f,  0, 1, 0,  -0.5f, 0.5f,-0.5f,  0, 1, 0,
            // Bottom (-Y)
            -0.5f,-0.5f,-0.5f,  0,-1, 0,   0.5f,-0.5f,-0.5f,  0,-1, 0,   0.5f,-0.5f, 0.5f,  0,-1, 0,  -0.5f,-0.5f, 0.5f,  0,-1, 0,
        ];

        uint[] inds =
        [
            0,1,2, 2,3,0,
            4,5,6, 6,7,4,
            8,9,10, 10,11,8,
            12,13,14, 14,15,12,
            16,17,18, 18,19,16,
            20,21,22, 22,23,20
        ];

        return new MeshBuffer(verts, inds);
    }

    public static MeshBuffer CreatePlane(float halfWidth, float halfDepth)
    {
        float[] verts =
        [
            -halfWidth, 0f, -halfDepth, 0f, 1f, 0f,
             halfWidth, 0f, -halfDepth, 0f, 1f, 0f,
             halfWidth, 0f,  halfDepth, 0f, 1f, 0f,
            -halfWidth, 0f,  halfDepth, 0f, 1f, 0f,
        ];
        uint[] inds = [0, 1, 2, 2, 3, 0];
        return new MeshBuffer(verts, inds);
    }
}
