using System;
using System.Collections.Generic;
using LibRender2.SilkNet;
using Silk.NET.OpenGL;

namespace LibRender2
{
	public class FrameBufferObject : IDisposable
	{
		public static List<FrameBufferObject> Disposable = new List<FrameBufferObject>();

		private readonly int handle;
		private readonly Dictionary<int, I2dPixelArray> colorBuffers;
		private I2dPixelArray depthBuffer;
		private I2dPixelArray stencilBuffer;
		private bool disposed;

		public FrameBufferObject()
		{
			SilkGl.Context.GenFramebuffers(1, out handle);
			colorBuffers = new Dictionary<int, I2dPixelArray>();

			Disposable.Add(this);
		}

		public void Bind()
		{
			SilkGl.Context.BindFramebuffer(FramebufferTarget.Framebuffer, handle);
		}

		public void SetTextureBuffer(TargetBuffer Target, InternalFormat InternalFormat, PixelFormat Format, PixelType Type, int Width, int Height, int Number = 0)
		{
			TextureBuffer buffer = new TextureBuffer(InternalFormat, Format, Type, Width, Height);

			switch (Target)
			{
				case TargetBuffer.Color:
					if (colorBuffers.TryGetValue(Number, out I2dPixelArray colorBuffer))
					{
						UnBind();
						colorBuffer.Dispose();
						Bind();
					}
					colorBuffers[Number] = buffer;
					SilkGl.Context.FramebufferTexture2D(FramebufferTarget.Framebuffer, (FramebufferAttachment)((int)FramebufferAttachment.ColorAttachment0 + Number), TextureTarget.Texture2D, buffer.handle, 0);
					break;
				case TargetBuffer.Depth:
					if (depthBuffer != null)
					{
						UnBind();
						depthBuffer.Dispose();
						Bind();
					}
					depthBuffer = buffer;
					SilkGl.Context.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, TextureTarget.Texture2D, buffer.handle, 0);
					break;
				case TargetBuffer.Stencil:
					if (stencilBuffer != null)
					{
						UnBind();
						stencilBuffer.Dispose();
						Bind();
					}
					stencilBuffer = buffer;
					SilkGl.Context.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.StencilAttachment, TextureTarget.Texture2D, buffer.handle, 0);
					break;
			}
		}

		public void SetRenderBuffer(TargetBuffer Target, InternalFormat Format, int Width, int Height, int Number = 0)
		{
			RenderBuffer buffer = new RenderBuffer(Format, Width, Height);

			switch (Target)
			{
				case TargetBuffer.Color:
					if (colorBuffers.TryGetValue(Number, out I2dPixelArray colorBuffer))
					{
						UnBind();
						colorBuffer.Dispose();
						Bind();
					}
					colorBuffers[Number] = buffer;
					SilkGl.Context.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, (FramebufferAttachment)((int)FramebufferAttachment.ColorAttachment0 + Number), RenderbufferTarget.Renderbuffer, buffer.handle);
					break;
				case TargetBuffer.Depth:
					if (depthBuffer != null)
					{
						UnBind();
						depthBuffer.Dispose();
						Bind();
					}
					depthBuffer = buffer;
					SilkGl.Context.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, RenderbufferTarget.Renderbuffer, buffer.handle);
					break;
				case TargetBuffer.Stencil:
					if (stencilBuffer != null)
					{
						UnBind();
						stencilBuffer.Dispose();
						Bind();
					}
					stencilBuffer = buffer;
					SilkGl.Context.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.StencilAttachment, RenderbufferTarget.Renderbuffer, buffer.handle);
					break;
			}
		}

		public void DrawBuffers(DrawBufferMode[] Targets)
		{
			SilkGl.Context.DrawBuffers(Targets.Length, Targets);
		}

		public void UnBind()
		{
			SilkGl.Context.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
		}

		public void BindBuffer(TargetBuffer Target, int Number = 0)
		{
			switch (Target)
			{
				case TargetBuffer.Color:
					colorBuffers[Number].Bind();
					break;
				case TargetBuffer.Depth:
					depthBuffer.Bind();
					break;
				case TargetBuffer.Stencil:
					stencilBuffer.Bind();
					break;
			}
		}

		public void UnBindBuffer(TargetBuffer Target, int Number = 0)
		{
			switch (Target)
			{
				case TargetBuffer.Color:
					colorBuffers[Number].UnBind();
					break;
				case TargetBuffer.Depth:
					depthBuffer.UnBind();
					break;
				case TargetBuffer.Stencil:
					stencilBuffer.UnBind();
					break;
			}
		}

		public void Dispose()
		{
			if (!disposed)
			{
				stencilBuffer?.Dispose();

				depthBuffer?.Dispose();

				foreach (KeyValuePair<int, I2dPixelArray> buffer in colorBuffers)
				{
					buffer.Value?.Dispose();
				}

				SilkGl.Context.DeleteFramebuffer(handle);
				GC.SuppressFinalize(this);
				disposed = true;
			}
		}

		public enum TargetBuffer
		{
			Color,
			Depth,
			Stencil
		}

		private abstract class I2dPixelArray : IDisposable
		{
			protected bool disposed;
			internal abstract void Bind();
			internal abstract void UnBind();
			public abstract void Dispose();
		}

		private class TextureBuffer : I2dPixelArray
		{
			internal readonly int handle;

			internal TextureBuffer(InternalFormat InternalFormat, PixelFormat Format, PixelType Type, int Width, int Height)
			{
				SilkGl.Context.GenTextures(1, out handle);
				SilkGl.Context.BindTexture(TextureTarget.Texture2D, handle);
				SilkGl.Context.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Nearest);
				SilkGl.Context.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Nearest);
				SilkGl.Context.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
				SilkGl.Context.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
				SilkGl.Context.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat, Width, Height, 0, Format, Type, IntPtr.Zero);
				SilkGl.Context.BindTexture(TextureTarget.Texture2D, 0);
			}

			internal override void Bind()
			{
				SilkGl.Context.BindTexture(TextureTarget.Texture2D, handle);
			}

			internal override void UnBind()
			{
				SilkGl.Context.BindTexture(TextureTarget.Texture2D, 0);
			}

			public override void Dispose()
			{
				if (!disposed)
				{
					SilkGl.Context.DeleteTexture(handle);
					GC.SuppressFinalize(this);
					disposed = true;
				}
			}
		}

		private class RenderBuffer : I2dPixelArray
		{
			internal readonly int handle;

			internal RenderBuffer(InternalFormat Format, int Width, int Height)
			{
				SilkGl.Context.GenRenderbuffers(1, out handle);
				SilkGl.Context.BindRenderbuffer(RenderbufferTarget.Renderbuffer, handle);
				SilkGl.Context.RenderbufferStorage(RenderbufferTarget.Renderbuffer, Format, Width, Height);
				SilkGl.Context.BindRenderbuffer(RenderbufferTarget.Renderbuffer, 0);
			}

			internal override void Bind()
			{
				SilkGl.Context.BindRenderbuffer(RenderbufferTarget.Renderbuffer, handle);
			}

			internal override void UnBind()
			{
				SilkGl.Context.BindRenderbuffer(RenderbufferTarget.Renderbuffer, 0);
			}

			public override void Dispose()
			{
				if (!disposed)
				{
					SilkGl.Context.DeleteRenderbuffer(handle);
					GC.SuppressFinalize(this);
					disposed = true;
				}
			}
		}
	}
}
