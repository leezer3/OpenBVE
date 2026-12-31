using System;
using LibRender2.SilkNet;
using OpenBveApi.Math;
using Silk.NET.OpenGL;

namespace LibRender2.SilkNet
{
	/// <summary>
	/// Minimal streaming 2D vertex batch built on a core-profile GL shader, VAO and VBO.
	/// Replaces legacy immediate-mode <c>glBegin</c>/<c>glVertex2</c> style drawing with a
	/// per-frame upload of interleaved position + colour vertices.
	/// </summary>
	public sealed class ImmediateBatch2D : IDisposable
	{
		private const string VertexShaderSource = @"#version 330 core
layout(location = 0) in vec2 aPosition;
layout(location = 1) in vec4 aColor;
uniform mat4 uProjection;
uniform mat4 uModelView;
uniform float uPointSize;
out vec4 vColor;
void main()
{
	gl_Position = uProjection * (uModelView * vec4(aPosition, 0.0, 1.0));
	gl_PointSize = uPointSize;
	vColor = aColor;
}";

		private const string FragmentShaderSource = @"#version 330 core
in vec4 vColor;
out vec4 fragColor;
void main()
{
	fragColor = vColor;
}";

		private const int FloatsPerVertex = 6;

		private readonly BaseRenderer renderer;
		private readonly int program;
		private readonly int vao;
		private readonly int vbo;
		private readonly int uProjection;
		private readonly int uModelView;
		private readonly int uPointSize;

		private float[] data = new float[FloatsPerVertex * 64];
		private int vertexCount;
		private PrimitiveType mode;
		private float pointSize = 1.0f;
		private float r = 1.0f, g = 1.0f, b = 1.0f, a = 1.0f;
		private bool disposed;

		public ImmediateBatch2D(BaseRenderer renderer = null)
		{
			this.renderer = renderer;
			program = (int)SilkGl.Context.CreateProgram();
			int vs = CompileShader(ShaderType.VertexShader, VertexShaderSource);
			int fs = CompileShader(ShaderType.FragmentShader, FragmentShaderSource);
			SilkGl.Context.AttachShader(program, vs);
			SilkGl.Context.AttachShader(program, fs);
			SilkGl.Context.LinkProgram(program);
			SilkGl.Context.GetProgram(program, ProgramPropertyARB.LinkStatus, out int linked);
			if (linked == 0)
			{
				throw new InvalidOperationException("ImmediateBatch2D shader link failed: " + SilkGl.Context.GetProgramInfoLog(program));
			}
			SilkGl.Context.DeleteShader(vs);
			SilkGl.Context.DeleteShader(fs);

			uProjection = SilkGl.Context.GetUniformLocation(program, "uProjection");
			uModelView = SilkGl.Context.GetUniformLocation(program, "uModelView");
			uPointSize = SilkGl.Context.GetUniformLocation(program, "uPointSize");

			SilkGl.Context.GenVertexArrays(1, out vao);
			SilkGl.Context.GenBuffers(1, out vbo);
			SilkGl.Context.BindVertexArray(vao);
			SilkGl.Context.BindBuffer(BufferTargetARB.ArrayBuffer, vbo);
			SilkGl.Context.EnableVertexAttribArray(0);
			SilkGl.Context.EnableVertexAttribArray(1);
			SilkGl.Context.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, FloatsPerVertex * sizeof(float), 0);
			SilkGl.Context.VertexAttribPointer(1, 4, VertexAttribPointerType.Float, false, FloatsPerVertex * sizeof(float), 2 * sizeof(float));
			SilkGl.Context.BindVertexArray(0);
			SilkGl.Context.BindBuffer(BufferTargetARB.ArrayBuffer, 0);
		}

		private static int CompileShader(ShaderType type, string source)
		{
			int shader = (int)SilkGl.Context.CreateShader(type);
			SilkGl.Context.ShaderSource(shader, source);
			SilkGl.Context.CompileShader(shader);
			SilkGl.Context.GetShader(shader, ShaderParameterName.CompileStatus, out int status);
			if (status == 0)
			{
				throw new InvalidOperationException("ImmediateBatch2D shader compile failed: " + SilkGl.Context.GetShaderInfoLog(shader));
			}
			return shader;
		}

		/// <summary>Starts a new batch of the specified primitive type.</summary>
		public void Begin(PrimitiveType primitive, Matrix4D projection, Matrix4D modelView, float pointSize = 1.0f)
		{
			// The batch draws with its own program, so any active renderer shader must be marked inactive.
			renderer?.CurrentShader?.Deactivate();
			mode = primitive;
			this.pointSize = pointSize;
			vertexCount = 0;
			projectionMatrix = ToArray(projection);
			modelViewMatrix = ToArray(modelView);
		}

		private double[] projectionMatrix;
		private double[] modelViewMatrix;

		/// <summary>Sets the colour applied to subsequent vertices.</summary>
		public void Color4(float red, float green, float blue, float alpha)
		{
			r = red;
			g = green;
			b = blue;
			a = alpha;
		}

		/// <summary>Sets the colour applied to subsequent vertices.</summary>
		public void Color4(double red, double green, double blue, double alpha)
		{
			Color4((float)red, (float)green, (float)blue, (float)alpha);
		}

		/// <summary>Appends a 2D vertex.</summary>
		public void Vertex2(double x, double y)
		{
			int offset = vertexCount * FloatsPerVertex;
			if (offset + FloatsPerVertex > data.Length)
			{
				Array.Resize(ref data, data.Length * 2);
			}
			data[offset] = (float)x;
			data[offset + 1] = (float)y;
			data[offset + 2] = r;
			data[offset + 3] = g;
			data[offset + 4] = b;
			data[offset + 5] = a;
			vertexCount++;
		}

		/// <summary>Uploads and draws the accumulated vertices.</summary>
		public void End()
		{
			if (vertexCount == 0)
			{
				return;
			}
			SilkGl.Context.BindVertexArray(vao);
			SilkGl.Context.BindBuffer(BufferTargetARB.ArrayBuffer, vbo);
			unsafe
			{
				fixed (float* p = data)
				{
					SilkGl.Context.BufferData(BufferTargetARB.ArrayBuffer, vertexCount * FloatsPerVertex * sizeof(float), new IntPtr(p), BufferUsageARB.StreamDraw);
				}
			}
			SilkGl.Context.UseProgram(program);
			SilkGl.Context.UniformMatrix4(uProjection, 1, false, projectionMatrix);
			SilkGl.Context.UniformMatrix4(uModelView, 1, false, modelViewMatrix);
			SilkGl.Context.Uniform1(uPointSize, pointSize);
			bool points = mode == PrimitiveType.Points;
			if (points)
			{
				SilkGl.Context.Enable(EnableCap.ProgramPointSize);
			}
			SilkGl.Context.DrawArrays(mode, 0, vertexCount);
			if (points)
			{
				SilkGl.Context.Disable(EnableCap.ProgramPointSize);
			}
			SilkGl.Context.BindVertexArray(0);
			SilkGl.Context.BindBuffer(BufferTargetARB.ArrayBuffer, 0);
			vertexCount = 0;
		}

		private static double[] ToArray(Matrix4D m)
		{
			return new[]
			{
				m.Row0.X, m.Row0.Y, m.Row0.Z, m.Row0.W,
				m.Row1.X, m.Row1.Y, m.Row1.Z, m.Row1.W,
				m.Row2.X, m.Row2.Y, m.Row2.Z, m.Row2.W,
				m.Row3.X, m.Row3.Y, m.Row3.Z, m.Row3.W
			};
		}

		public void Dispose()
		{
			if (disposed)
			{
				return;
			}
			SilkGl.Context.DeleteProgram(program);
			SilkGl.Context.DeleteVertexArray(vao);
			SilkGl.Context.DeleteBuffer(vbo);
			disposed = true;
		}
	}
}
