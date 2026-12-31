using System;
using System.Runtime.InteropServices;
using Silk.NET.OpenGL;

using GLEnum = Silk.NET.OpenGL.GLEnum;

namespace LibRender2.SilkNet
{
	/// <summary>
	/// Convenience overloads over the Silk.NET core OpenGL binding for the renderer's
	/// int-handle types, array uploads and matrix structs. Every method forwards directly
	/// to <see cref="GL"/>; there are no legacy fixed-function entry points.
	/// </summary>
	public static class SilkGlExtensions
	{

		private static float[] ToFloats(double[] value)
		{
			if (value == null) return null;
			float[] result = new float[value.Length];
			for (int i = 0; i < value.Length; i++) result[i] = (float)value[i];
			return result;
		}

		public static void ActiveTexture(this GL gl, TextureUnit texture)
		{
			gl.ActiveTexture((Silk.NET.OpenGL.GLEnum)(int)texture);
		}

		public static void AttachShader(this GL gl, System.Int32 program, System.Int32 shader)
		{
			gl.AttachShader((uint)program, (uint)shader);
		}

		public static void BindBuffer(this GL gl, BufferTargetARB target, System.Int32 buffer)
		{
			gl.BindBuffer((Silk.NET.OpenGL.GLEnum)(int)target, (uint)buffer);
		}

		public static void BindBufferBase(this GL gl, BufferTargetARB target, System.Int32 index, System.Int32 buffer)
		{
			gl.BindBufferBase((Silk.NET.OpenGL.GLEnum)(int)target, (uint)index, (uint)buffer);
		}

		public static void BindFragDataLocation(this GL gl, System.Int32 program, System.Int32 color, System.String name)
		{
			gl.BindFragDataLocation((uint)program, (uint)color, name);
		}

		public static void BindFramebuffer(this GL gl, FramebufferTarget target, System.Int32 framebuffer)
		{
			gl.BindFramebuffer((Silk.NET.OpenGL.GLEnum)(int)target, (uint)framebuffer);
		}

		public static void BindRenderbuffer(this GL gl, RenderbufferTarget target, System.Int32 renderbuffer)
		{
			gl.BindRenderbuffer((Silk.NET.OpenGL.GLEnum)(int)target, (uint)renderbuffer);
		}

		public static void BindTexture(this GL gl, TextureTarget target, System.Int32 texture)
		{
			gl.BindTexture((Silk.NET.OpenGL.GLEnum)(int)target, (uint)texture);
		}

		public static void BindVertexArray(this GL gl, System.Int32 array)
		{
			gl.BindVertexArray((uint)array);
		}

		public static void BlendFunc(this GL gl, BlendingFactor sfactor, BlendingFactor dfactor)
		{
			gl.BlendFunc((Silk.NET.OpenGL.GLEnum)(int)sfactor, (Silk.NET.OpenGL.GLEnum)(int)dfactor);
		}

		public static void BlitFramebuffer(this GL gl, int srcX0, int srcY0, int srcX1, int srcY1, int dstX0, int dstY0, int dstX1, int dstY1, ClearBufferMask mask, BlitFramebufferFilter filter)
		{
			gl.BlitFramebuffer(srcX0, srcY0, srcX1, srcY1, dstX0, dstY0, dstX1, dstY1, (uint)(int)mask, (GLEnum)(int)filter);
		}

		public static void ColorMask(this GL gl, bool red, bool green, bool blue, bool alpha)
		{
			gl.ColorMask(red, green, blue, alpha);
		}

		public static GLEnum CheckFramebufferStatus(this GL gl, FramebufferTarget target)
		{
			return (GLEnum)gl.CheckFramebufferStatus((Silk.NET.OpenGL.GLEnum)(int)target);
		}

		public static void Clear(this GL gl, ClearBufferMask mask)
		{
			gl.Clear((uint)(int)mask);
		}

		public static void ClearColor(this GL gl, System.Single red, System.Single green, System.Single blue, System.Single alpha)
		{
			gl.ClearColor(red, green, blue, alpha);
		}

		public static void CompileShader(this GL gl, System.Int32 shader)
		{
			gl.CompileShader((uint)shader);
		}

		public static void CopyTexImage2D(this GL gl, TextureTarget target, System.Int32 level, InternalFormat internalformat, System.Int32 x, System.Int32 y, System.Int32 width, System.Int32 height, System.Int32 border)
		{
			gl.CopyTexImage2D((Silk.NET.OpenGL.GLEnum)(int)target, level, (Silk.NET.OpenGL.GLEnum)(int)internalformat, x, y, (uint)width, (uint)height, border);
		}

		public static System.Int32 CreateProgram(this GL gl)
		{
			return (System.Int32)gl.CreateProgram();
		}

		public static System.Int32 CreateShader(this GL gl, ShaderType type)
		{
			return (System.Int32)gl.CreateShader((Silk.NET.OpenGL.GLEnum)(int)type);
		}

		public static void CullFace(this GL gl, TriangleFace mode)
		{
			gl.CullFace((Silk.NET.OpenGL.GLEnum)(int)mode);
		}

		public static void DeleteBuffer(this GL gl, System.Int32 buffers)
		{
			gl.DeleteBuffer((uint)buffers);
		}

		public static void DeleteFramebuffer(this GL gl, System.Int32 framebuffers)
		{
			gl.DeleteFramebuffer((uint)framebuffers);
		}

		public static void DeleteProgram(this GL gl, System.Int32 program)
		{
			gl.DeleteProgram((uint)program);
		}

		public static void DeleteRenderbuffer(this GL gl, System.Int32 renderbuffers)
		{
			gl.DeleteRenderbuffer((uint)renderbuffers);
		}

		public static void DeleteShader(this GL gl, System.Int32 shader)
		{
			gl.DeleteShader((uint)shader);
		}

		public static void DeleteTexture(this GL gl, System.Int32 textures)
		{
			gl.DeleteTexture((uint)textures);
		}

		public static void DeleteVertexArray(this GL gl, System.Int32 arrays)
		{
			gl.DeleteVertexArray((uint)arrays);
		}

		public static void DepthFunc(this GL gl, DepthFunction func)
		{
			gl.DepthFunc((Silk.NET.OpenGL.GLEnum)(int)func);
		}

		public static void DepthMask(this GL gl, System.Boolean flag)
		{
			gl.DepthMask(flag);
		}

		public static void Disable(this GL gl, EnableCap cap)
		{
			gl.Disable((Silk.NET.OpenGL.GLEnum)(int)cap);
		}

		public static void DisableVertexAttribArray(this GL gl, System.Int32 index)
		{
			gl.DisableVertexAttribArray((uint)index);
		}

		public static void DrawArrays(this GL gl, PrimitiveType mode, System.Int32 first, System.Int32 count)
		{
			gl.DrawArrays((Silk.NET.OpenGL.GLEnum)(int)mode, first, (uint)count);
		}

		public static void DrawArraysInstanced(this GL gl, PrimitiveType mode, System.Int32 first, System.Int32 count, System.Int32 instancecount)
		{
			gl.DrawArraysInstanced((Silk.NET.OpenGL.GLEnum)(int)mode, first, (uint)count, (uint)instancecount);
		}

		public static void DrawBuffer(this GL gl, DrawBufferMode buf)
		{
			gl.DrawBuffer((Silk.NET.OpenGL.GLEnum)(int)buf);
		}

		public static void Enable(this GL gl, EnableCap cap)
		{
			gl.Enable((Silk.NET.OpenGL.GLEnum)(int)cap);
		}

		public static void EnableVertexAttribArray(this GL gl, System.Int32 index)
		{
			gl.EnableVertexAttribArray((uint)index);
		}

		public static void FramebufferRenderbuffer(this GL gl, FramebufferTarget target, FramebufferAttachment attachment, RenderbufferTarget renderbuffertarget, System.Int32 renderbuffer)
		{
			gl.FramebufferRenderbuffer((Silk.NET.OpenGL.GLEnum)(int)target, (Silk.NET.OpenGL.GLEnum)(int)attachment, (Silk.NET.OpenGL.GLEnum)(int)renderbuffertarget, (uint)renderbuffer);
		}

		public static void FramebufferTexture2D(this GL gl, FramebufferTarget target, FramebufferAttachment attachment, TextureTarget textarget, System.Int32 texture, System.Int32 level)
		{
			gl.FramebufferTexture2D((Silk.NET.OpenGL.GLEnum)(int)target, (Silk.NET.OpenGL.GLEnum)(int)attachment, (Silk.NET.OpenGL.GLEnum)(int)textarget, (uint)texture, level);
		}

		public static System.Int32 GenBuffer(this GL gl)
		{
			return (System.Int32)gl.GenBuffer();
		}

		public static void GenerateMipmap(this GL gl, TextureTarget target)
		{
			gl.GenerateMipmap((Silk.NET.OpenGL.GLEnum)(int)target);
		}

		public static System.Int32 GenFramebuffer(this GL gl)
		{
			return (System.Int32)gl.GenFramebuffer();
		}

		public static System.Int32 GenTexture(this GL gl)
		{
			return (System.Int32)gl.GenTexture();
		}

		public static System.Int32 GetAttribLocation(this GL gl, System.Int32 program, System.String name)
		{
			return (System.Int32)gl.GetAttribLocation((uint)program, name);
		}

		public static GLEnum GetError(this GL gl)
		{
			return (GLEnum)gl.GetError();
		}

		public static System.String GetString(this GL gl, StringName name)
		{
			return gl.GetStringS((Silk.NET.OpenGL.GLEnum)(int)name);
		}

		public static System.Int32 GetUniformBlockIndex(this GL gl, System.Int32 program, System.String uniformBlockName)
		{
			return (System.Int32)gl.GetUniformBlockIndex((uint)program, uniformBlockName);
		}

		public static System.Int32 GetUniformLocation(this GL gl, System.Int32 program, System.String name)
		{
			return (System.Int32)gl.GetUniformLocation((uint)program, name);
		}

		public static void Hint(this GL gl, HintTarget target, HintMode mode)
		{
			gl.Hint((Silk.NET.OpenGL.GLEnum)(int)target, (Silk.NET.OpenGL.GLEnum)(int)mode);
		}

		public static void LineWidth(this GL gl, System.Single width)
		{
			gl.LineWidth(width);
		}

		public static void LinkProgram(this GL gl, System.Int32 program)
		{
			gl.LinkProgram((uint)program);
		}

		public static void PixelStore(this GL gl, PixelStoreParameter pname, System.Single param)
		{
			gl.PixelStore((Silk.NET.OpenGL.GLEnum)(int)pname, param);
		}

		public static void PolygonMode(this GL gl, TriangleFace face, PolygonMode mode)
		{
			gl.PolygonMode((Silk.NET.OpenGL.GLEnum)(int)face, (Silk.NET.OpenGL.GLEnum)(int)mode);
		}

		public static void ProgramUniform1(this GL gl, System.Int32 program, System.Int32 location, System.Int32 v0)
		{
			gl.ProgramUniform1((uint)program, location, v0);
		}

		public static void ProgramUniform1(this GL gl, System.Int32 program, System.Int32 location, System.UInt32 v0)
		{
			gl.ProgramUniform1((uint)program, location, v0);
		}

		public static void ProgramUniform1(this GL gl, System.Int32 program, System.Int32 location, System.Single v0)
		{
			gl.ProgramUniform1((uint)program, location, v0);
		}

		public static void ProgramUniform1(this GL gl, System.Int32 program, System.Int32 location, System.Double v0)
		{
			gl.ProgramUniform1((uint)program, location, v0);
		}

		public static void ProgramUniform2(this GL gl, System.Int32 program, System.Int32 location, System.Double v0, System.Double v1)
		{
			gl.ProgramUniform2((uint)program, location, (float)v0, (float)v1);
		}

		public static void ProgramUniform3(this GL gl, System.Int32 program, System.Int32 location, System.Double v0, System.Double v1, System.Double v2)
		{
			gl.ProgramUniform3((uint)program, location, (float)v0, (float)v1, (float)v2);
		}

		public static void ProgramUniform4(this GL gl, System.Int32 program, System.Int32 location, System.Double v0, System.Double v1, System.Double v2, System.Double v3)
		{
			gl.ProgramUniform4((uint)program, location, (float)v0, (float)v1, (float)v2, (float)v3);
		}

		public static void ReadBuffer(this GL gl, ReadBufferMode src)
		{
			gl.ReadBuffer((Silk.NET.OpenGL.GLEnum)(int)src);
		}

		public static void RenderbufferStorage(this GL gl, RenderbufferTarget target, InternalFormat internalformat, System.Int32 width, System.Int32 height)
		{
			gl.RenderbufferStorage((Silk.NET.OpenGL.GLEnum)(int)target, (Silk.NET.OpenGL.GLEnum)(int)internalformat, (uint)width, (uint)height);
		}

		public static void RenderbufferStorageMultisample(this GL gl, RenderbufferTarget target, System.Int32 samples, InternalFormat internalformat, System.Int32 width, System.Int32 height)
		{
			gl.RenderbufferStorageMultisample((Silk.NET.OpenGL.GLEnum)(int)target, (uint)samples, (GLEnum)(int)internalformat, (uint)width, (uint)height);
		}

		public static void TexParameter(this GL gl, TextureTarget target, TextureParameterName pname, System.Single param)
		{
			gl.TexParameter((Silk.NET.OpenGL.GLEnum)(int)target, (Silk.NET.OpenGL.GLEnum)(int)pname, param);
		}

		public static void Uniform1(this GL gl, System.Int32 location, System.Int32 x)
		{
			gl.Uniform1(location, x);
		}

		public static void Uniform1(this GL gl, System.Int32 location, System.UInt32 x)
		{
			gl.Uniform1(location, x);
		}

		public static void Uniform1(this GL gl, System.Int32 location, System.Single x)
		{
			gl.Uniform1(location, x);
		}

		public static void Uniform1(this GL gl, System.Int32 location, System.Double x)
		{
			gl.Uniform1(location, x);
		}

		public static void Uniform2(this GL gl, System.Int32 location, System.Single x, System.Single y)
		{
			gl.Uniform2(location, x, y);
		}

		public static void Uniform4(this GL gl, System.Int32 location, System.Single x, System.Single y, System.Single z, System.Single w)
		{
			gl.Uniform4(location, x, y, z, w);
		}

		public static void UniformBlockBinding(this GL gl, System.Int32 program, System.Int32 uniformBlockIndex, System.Int32 uniformBlockBinding)
		{
			gl.UniformBlockBinding((uint)program, (uint)uniformBlockIndex, (uint)uniformBlockBinding);
		}

		public static void UseProgram(this GL gl, System.Int32 program)
		{
			gl.UseProgram((uint)program);
		}

		public static void VertexAttribIPointer(this GL gl, System.Int32 index, System.Int32 size, VertexAttribIType type, System.Int32 stride, System.IntPtr pointer)
		{
			gl.VertexAttribIPointer((uint)index, size, (Silk.NET.OpenGL.GLEnum)(int)type, (uint)stride, pointer);
		}

		public static void VertexAttribPointer(this GL gl, System.Int32 index, System.Int32 size, VertexAttribPointerType type, System.Boolean normalized, System.Int32 stride, System.IntPtr pointer)
		{
			gl.VertexAttribPointer((uint)index, size, (Silk.NET.OpenGL.GLEnum)(int)type, normalized, (uint)stride, pointer);
		}

		public static void Viewport(this GL gl, System.Int32 x, System.Int32 y, System.Int32 width, System.Int32 height)
		{
			gl.Viewport(x, y, (uint)width, (uint)height);
		}

	

		public static unsafe void ProgramUniformMatrix4(this GL gl, int program, int location, bool transpose, ref Silk.NET.Maths.Matrix4X4<float> matrix)
		{
			Silk.NET.Maths.Matrix4X4<float> copy = matrix;
			float* p = &copy.Row1.X;
			gl.ProgramUniformMatrix4((uint)program, location, 1, transpose, p);
		}

		public static unsafe void UniformMatrix4(this GL gl, int location, bool transpose, ref Silk.NET.Maths.Matrix4X4<float> matrix)
		{
			Silk.NET.Maths.Matrix4X4<float> copy = matrix;
			float* p = &copy.Row1.X;
			gl.UniformMatrix4(location, 1, transpose, p);
		}

		public static unsafe void ProgramUniformMatrix4(this GL gl, int program, int location, int count, bool transpose, double[] value)
		{
			fixed (double* p = value)
			{
				gl.ProgramUniformMatrix4((uint)program, location, (uint)count, transpose, p);
			}
		}

		public static unsafe void UniformMatrix4(this GL gl, int location, int count, bool transpose, double[] value)
		{
			fixed (double* p = value)
			{
				gl.UniformMatrix4(location, (uint)count, transpose, p);
			}
		}

		public static unsafe void BufferData(this GL gl, BufferTargetARB target, int size, IntPtr data, BufferUsageARB usage)
		{
			gl.BufferData((GLEnum)(int)target, new UIntPtr((uint)size), (void*)data, (GLEnum)(int)usage);
		}

		public static unsafe void BufferData(this GL gl, BufferTargetARB target, IntPtr size, IntPtr data, BufferUsageARB usage)
		{
			gl.BufferData((GLEnum)(int)target, new UIntPtr((ulong)size.ToInt64()), (void*)data, (GLEnum)(int)usage);
		}

		public static unsafe void BufferSubData(this GL gl, BufferTargetARB target, IntPtr offset, int size, IntPtr data)
		{
			gl.BufferSubData((GLEnum)(int)target, offset, new UIntPtr((uint)size), (void*)data);
		}

		public static unsafe void BufferSubData(this GL gl, BufferTargetARB target, IntPtr offset, IntPtr size, IntPtr data)
		{
			gl.BufferSubData((GLEnum)(int)target, offset, new UIntPtr((ulong)size.ToInt64()), (void*)data);
		}

		public static unsafe void TexImage2D(this GL gl, TextureTarget target, int level, InternalFormat internalformat, int width, int height, int border, PixelFormat format, PixelType type, IntPtr pixels)
		{
			gl.TexImage2D((GLEnum)(int)target, level, (int)internalformat, (uint)width, (uint)height, border, (GLEnum)(int)format, (GLEnum)(int)type, (void*)pixels);
		}

		public static unsafe void TexSubImage2D(this GL gl, TextureTarget target, int level, int xoffset, int yoffset, int width, int height, PixelFormat format, PixelType type, IntPtr pixels)
		{
			gl.TexSubImage2D((GLEnum)(int)target, level, xoffset, yoffset, (uint)width, (uint)height, (GLEnum)(int)format, (GLEnum)(int)type, (void*)pixels);
		}

		public static unsafe void ReadPixels(this GL gl, int x, int y, int width, int height, PixelFormat format, PixelType type, IntPtr pixels)
		{
			gl.ReadPixels(x, y, (uint)width, (uint)height, (GLEnum)(int)format, (GLEnum)(int)type, (void*)pixels);
		}

		public static unsafe void ReadPixels(this GL gl, int x, int y, int width, int height, PixelFormat format, PixelType type, byte[] pixels)
		{
			fixed (byte* p = pixels)
			{
				gl.ReadPixels(x, y, (uint)width, (uint)height, (GLEnum)(int)format, (GLEnum)(int)type, (void*)p);
			}
		}

		public static unsafe void ReadPixels(this GL gl, int x, int y, int width, int height, PixelFormat format, PixelType type, float[] pixels)
		{
			fixed (float* p = pixels)
			{
				gl.ReadPixels(x, y, (uint)width, (uint)height, (GLEnum)(int)format, (GLEnum)(int)type, (void*)p);
			}
		}

		public static unsafe void ReadPixels(this GL gl, int x, int y, int width, int height, PixelFormat format, PixelType type, float[,] pixels)
		{
			fixed (float* p = pixels)
			{
				gl.ReadPixels(x, y, (uint)width, (uint)height, (GLEnum)(int)format, (GLEnum)(int)type, (void*)p);
			}
		}

		public static unsafe void DrawElements(this GL gl, PrimitiveType mode, int count, DrawElementsType type, int indices)
		{
			gl.DrawElements((GLEnum)(int)mode, (uint)count, (GLEnum)(int)type, (void*)indices);
		}

		public static unsafe void DrawElementsInstanced(this GL gl, PrimitiveType mode, int count, DrawElementsType type, IntPtr indices, int instancecount)
		{
			gl.DrawElementsInstanced((GLEnum)(int)mode, (uint)count, (GLEnum)(int)type, (void*)indices, (uint)instancecount);
		}

		public static unsafe void DrawBuffers(this GL gl, int n, DrawBufferMode[] targets)
		{
			GLEnum[] values = new GLEnum[targets.Length];
			for (int i = 0; i < targets.Length; i++) values[i] = (GLEnum)(int)targets[i];
			fixed (GLEnum* p = values)
			{
				gl.DrawBuffers((uint)n, p);
			}
		}

		public static unsafe void ShaderSource(this GL gl, int shader, int count, string[] strings, int[] length)
		{
			if (length == null)
			{
				gl.ShaderSource((uint)shader, string.Join("\n", strings));
				return;
			}
			fixed (int* p = length)
			{
				gl.ShaderSource((uint)shader, (uint)count, strings, p);
			}
		}

		public static void GetShaderInfoLog(this GL gl, int shader, int bufSize, out int length, out string infoLog)
		{
			infoLog = gl.GetShaderInfoLog((uint)shader);
			length = infoLog == null ? 0 : infoLog.Length;
		}

		public static void GetProgramInfoLog(this GL gl, int program, int bufSize, out int length, out string infoLog)
		{
			infoLog = gl.GetProgramInfoLog((uint)program);
			length = infoLog == null ? 0 : infoLog.Length;
		}

		public static void GetShader(this GL gl, int shader, ShaderParameterName pname, int[] parameters)
		{
			parameters[0] = gl.GetShader((uint)shader, (GLEnum)(int)pname);
		}

		public static void GetProgram(this GL gl, int program, ProgramPropertyARB pname, int[] parameters)
		{
			parameters[0] = gl.GetProgram((uint)program, (GLEnum)(int)pname);
		}

		public static void GetInteger(this GL gl, GetPName target, int index, int[] data)
		{
			data[0] = gl.GetInteger((GLEnum)(int)target, (uint)index);
		}

		public static unsafe void GetFloat(this GL gl, GetPName target, int index, float[] data)
		{
			fixed (float* p = data)
			{
				gl.GetFloat((GLEnum)(int)target, (uint)index, p);
			}
		}

		public static void GenTextures(this GL gl, int n, int[] textures)
		{
			for (int i = 0; i < n; i++) textures[i] = (int)gl.GenTexture();
		}

		public static void GenTextures(this GL gl, int n, out int texture)
		{
			texture = (int)gl.GenTexture();
		}

		public static unsafe void DeleteTextures(this GL gl, int n, int[] textures)
		{
			uint[] values = new uint[n];
			for (int i = 0; i < n; i++) values[i] = (uint)textures[i];
			fixed (uint* p = values)
			{
				gl.DeleteTextures((uint)n, p);
			}
		}

		public static void GenBuffers(this GL gl, int n, int[] buffers)
		{
			for (int i = 0; i < n; i++) buffers[i] = (int)gl.GenBuffer();
		}

		public static void GenBuffers(this GL gl, int n, out int buffer)
		{
			buffer = (int)gl.GenBuffer();
		}

		public static void GenVertexArrays(this GL gl, int n, int[] arrays)
		{
			for (int i = 0; i < n; i++) arrays[i] = (int)gl.GenVertexArray();
		}

		public static void GenVertexArrays(this GL gl, int n, out int array)
		{
			array = (int)gl.GenVertexArray();
		}

		public static void GenRenderbuffers(this GL gl, int n, int[] renderbuffers)
		{
			for (int i = 0; i < n; i++) renderbuffers[i] = (int)gl.GenRenderbuffer();
		}

		public static void GenRenderbuffers(this GL gl, int n, out int renderbuffer)
		{
			renderbuffer = (int)gl.GenRenderbuffer();
		}

		public static void GenFramebuffers(this GL gl, int n, int[] framebuffers)
		{
			for (int i = 0; i < n; i++) framebuffers[i] = (int)gl.GenFramebuffer();
		}

		public static void GenFramebuffers(this GL gl, int n, out int framebuffer)
		{
			framebuffer = (int)gl.GenFramebuffer();
		}

		public static void ClearColor(this GL gl, System.Drawing.Color color)
		{
			gl.ClearColor(color.R / 255.0f, color.G / 255.0f, color.B / 255.0f, color.A / 255.0f);
		}

		public static unsafe void TexImage2D(this GL gl, TextureTarget target, int level, InternalFormat internalformat, int width, int height, int border, PixelFormat format, PixelType type, byte[] pixels)
		{
			fixed (byte* p = pixels)
			{
				gl.TexImage2D((GLEnum)(int)target, level, (int)internalformat, (uint)width, (uint)height, border, (GLEnum)(int)format, (GLEnum)(int)type, (void*)p);
			}
		}

		public static unsafe void TexSubImage2D(this GL gl, TextureTarget target, int level, int xoffset, int yoffset, int width, int height, PixelFormat format, PixelType type, byte[] pixels)
		{
			fixed (byte* p = pixels)
			{
				gl.TexSubImage2D((GLEnum)(int)target, level, xoffset, yoffset, (uint)width, (uint)height, (GLEnum)(int)format, (GLEnum)(int)type, (void*)p);
			}
		}

		public static unsafe void TexParameter(this GL gl, TextureTarget target, TextureParameterName pname, int[] parameters)
		{
			fixed (int* p = parameters)
			{
				gl.TexParameter((GLEnum)(int)target, (GLEnum)(int)pname, p);
			}
		}

		public static unsafe void TexParameter(this GL gl, TextureTarget target, TextureParameterName pname, float[] parameters)
		{
			fixed (float* p = parameters)
			{
				gl.TexParameter((GLEnum)(int)target, (GLEnum)(int)pname, p);
			}
		}

		public static unsafe void VertexAttribPointer(this GL gl, int index, int size, VertexAttribPointerType type, bool normalized, int stride, int offset)
		{
			gl.VertexAttribPointer((uint)index, size, (GLEnum)(int)type, normalized, (uint)stride, (void*)offset);
		}

		public static void BufferData<T>(this GL gl, BufferTargetARB target, int size, T[] data, BufferUsageARB usage) where T : struct
		{
			GCHandle handle = GCHandle.Alloc(data, GCHandleType.Pinned);
			try
			{
				gl.BufferData(target, size, handle.AddrOfPinnedObject(), usage);
			}
			finally
			{
				handle.Free();
			}
		}

		public static void BufferData<T>(this GL gl, BufferTargetARB target, IntPtr size, T[] data, BufferUsageARB usage) where T : struct
		{
			GCHandle handle = GCHandle.Alloc(data, GCHandleType.Pinned);
			try
			{
				gl.BufferData(target, size, handle.AddrOfPinnedObject(), usage);
			}
			finally
			{
				handle.Free();
			}
		}

		public static void BufferSubData<T>(this GL gl, BufferTargetARB target, IntPtr offset, int size, T[] data) where T : struct
		{
			GCHandle handle = GCHandle.Alloc(data, GCHandleType.Pinned);
			try
			{
				gl.BufferSubData(target, offset, size, handle.AddrOfPinnedObject());
			}
			finally
			{
				handle.Free();
			}
		}

		public static void BufferSubData<T>(this GL gl, BufferTargetARB target, IntPtr offset, IntPtr size, T[] data) where T : struct
		{
			GCHandle handle = GCHandle.Alloc(data, GCHandleType.Pinned);
			try
			{
				gl.BufferSubData(target, offset, size, handle.AddrOfPinnedObject());
			}
			finally
			{
				handle.Free();
			}
		}

		public static void ShaderSource(this GL gl, int shader, string source)
		{
			gl.ShaderSource((uint)shader, source);
		}

		public static void GetProgram(this GL gl, int program, ProgramPropertyARB pname, out int value)
		{
			value = gl.GetProgram((uint)program, (GLEnum)(int)pname);
		}

		public static void GetShader(this GL gl, int shader, ShaderParameterName pname, out int value)
		{
			value = gl.GetShader((uint)shader, (GLEnum)(int)pname);
		}

		public static string GetProgramInfoLog(this GL gl, int program)
		{
			return gl.GetProgramInfoLog((uint)program);
		}

		public static string GetShaderInfoLog(this GL gl, int shader)
		{
			return gl.GetShaderInfoLog((uint)shader);
		}

		public static float GetFloat(this GL gl, GetPName pname)
		{
			return gl.GetFloat((GLEnum)(int)pname);
		}

		public static int GetInteger(this GL gl, GetPName pname)
		{
			return gl.GetInteger((GLEnum)(int)pname);
		}

		/// <summary>
		/// Enumerates supported GL extensions. Core-profile contexts (OpenGL 3.2+) removed
		/// glGetString(GL_EXTENSIONS), so use glGetStringi with GL_NUM_EXTENSIONS there;
		/// Silk.NET returns null for the deprecated call, which must not be dereferenced.
		/// </summary>
		public static string[] GetExtensions(this GL gl)
		{
			int count = gl.GetInteger(GLEnum.NumExtensions);
			if (count > 0)
			{
				string[] result = new string[count];
				for (uint i = 0; i < (uint)count; i++)
				{
					result[i] = gl.GetStringS(GLEnum.Extensions, i) ?? string.Empty;
				}
				return result;
			}
			string raw = gl.GetStringS(GLEnum.Extensions);
			return string.IsNullOrEmpty(raw)
				? Array.Empty<string>()
				: raw.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
		}

	
	}
}
