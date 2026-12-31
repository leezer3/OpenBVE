using System;
using LibRender2.SilkNet;
using Silk.NET.OpenGL;

namespace LibRender2
{
	/// <summary>
	/// Class that represents an OpenGL vertex buffer object 
	/// </summary>
	public class VertexBufferObject : IDisposable
	{
		private readonly int handle;
		private readonly LibRenderVertex[] vertexData;
		private readonly BufferUsageARB drawType;
		private bool disposed;
		private readonly int vertexSize;

		/// <summary>
		/// Constructor
		/// </summary>
		/// <param name="VertexData">An array containing the actual vertex coordinates and texture coordinates as X, Y, Z, U, V</param>
		/// <param name="DrawType">The hint representing how the object is to be used and therefore guides OpenGL's optimization of the object</param>
		public VertexBufferObject(LibRenderVertex[] VertexData, BufferUsageARB DrawType)
		{
			SilkGl.Context.GenBuffers(1, out handle);
			vertexData = VertexData;
			drawType = DrawType;
			/*
			 * Getting the size of the vertex type using marshal is slow, so cache it here
			 * This allows us to meddle with the vertex contents without having to remember to update a const
			 */
			vertexSize = LibRenderVertex.SizeInBytes;
		}

		/// <summary>
		/// Binds the VBO ready for use
		/// </summary>
		internal void Bind()
		{
			SilkGl.Context.BindBuffer(BufferTargetARB.ArrayBuffer, handle);
		}

		/// <summary>Copies the VertexData into the the VBO</summary>
		/// <remarks>This method must be called before attempting to use the VBO</remarks>
		internal void BufferData()
		{
			SilkGl.Context.BufferData(BufferTargetARB.ArrayBuffer, new IntPtr(vertexData.Length * vertexSize), vertexData, drawType);
		}

		/// <summary>Updates the VertexData contained within the VBO</summary>
		internal void BufferSubData(LibRenderVertex[] VertexData, int Offset = 0)
		{
			SilkGl.Context.BufferSubData(BufferTargetARB.ArrayBuffer, new IntPtr(Offset * vertexSize), new IntPtr(VertexData.Length * vertexSize), VertexData);
		}

		/// <summary>Enables a specific vertex attribute array</summary>
		internal void EnableAttribute(VertexLayout VertexLayout)
		{
			if (VertexLayout.Position >= 0)
			{
				SilkGl.Context.EnableVertexAttribArray(VertexLayout.Position);
			}

			if (VertexLayout.Normal >= 0)
			{
				SilkGl.Context.EnableVertexAttribArray(VertexLayout.Normal);
			}

			if (VertexLayout.UV >= 0)
			{
				SilkGl.Context.EnableVertexAttribArray(VertexLayout.UV);
			}

			if (VertexLayout.Color >= 0)
			{
				SilkGl.Context.EnableVertexAttribArray(VertexLayout.Color);
			}

			if (VertexLayout.MatrixChain >= 0)
			{
				SilkGl.Context.EnableVertexAttribArray(VertexLayout.MatrixChain);
			}
		}

		/// <summary>
		/// Sets the attribute ready for use in the VAO
		/// </summary>
		internal void SetAttribute(VertexLayout VertexLayout)
		{
			int offset = 0;
			if (VertexLayout.Position >= 0)
			{
				SilkGl.Context.VertexAttribPointer(VertexLayout.Position, 3, VertexAttribPointerType.Float, false, vertexSize, offset);
				offset += sizeof(float) * 3;
			}

			if (VertexLayout.Normal >= 0)
			{
				SilkGl.Context.VertexAttribPointer(VertexLayout.Normal, 3, VertexAttribPointerType.Float, false, vertexSize, offset);
				offset += sizeof(float) * 3;
			}

			if (VertexLayout.UV >= 0)
			{
				SilkGl.Context.VertexAttribPointer(VertexLayout.UV, 2, VertexAttribPointerType.Float, false, vertexSize, offset);
				offset += sizeof(float) * 2;
			}

			if (VertexLayout.Color >= 0)
			{
				SilkGl.Context.VertexAttribPointer(VertexLayout.Color, 4, VertexAttribPointerType.Float, false, vertexSize, offset);
				offset += sizeof(float) * 4;
			}

			if (VertexLayout.MatrixChain >= 0)
			{
				// NOTE: Must use VertexAttribIPointer here, as VertexAttribPointer actually converts to float and normalizes.....
				SilkGl.Context.VertexAttribIPointer(VertexLayout.MatrixChain, 3, VertexAttribIType.Int, vertexSize, (IntPtr)offset);
			}
		}

		/// <summary>
		/// Disables the attribute
		/// </summary>
		internal void DisableAttribute(VertexLayout VertexLayout)
		{
			if (VertexLayout.Position >= 0)
			{
				SilkGl.Context.DisableVertexAttribArray(VertexLayout.Position);
			}

			if (VertexLayout.Normal >= 0)
			{
				SilkGl.Context.DisableVertexAttribArray(VertexLayout.Normal);
			}

			if (VertexLayout.UV >= 0)
			{
				SilkGl.Context.DisableVertexAttribArray(VertexLayout.UV);
			}

			if (VertexLayout.Color >= 0)
			{
				SilkGl.Context.DisableVertexAttribArray(VertexLayout.Color);
			}

			if (VertexLayout.MatrixChain >= 0)
			{
				SilkGl.Context.DisableVertexAttribArray(VertexLayout.MatrixChain);
			}
		}

		/// <summary>
		/// Dispose method to clean up the VBO releases the OpenGL Buffer
		/// </summary>
		public void Dispose()
		{
			if (disposed)
			{
				return;
			}

			SilkGl.Context.DeleteBuffer(handle);
			GC.SuppressFinalize(this);
			disposed = true;
		}

		~VertexBufferObject()
		{
			if (disposed)
			{
				return;
			}

			lock (BaseRenderer.vboToDelete)
			{
				BaseRenderer.vboToDelete.Add(handle);
			}
		}
	}
}
