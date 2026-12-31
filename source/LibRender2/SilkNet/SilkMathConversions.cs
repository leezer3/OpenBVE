using System;
using OpenBveApi.Math;
using SilkVector2 = Silk.NET.Maths.Vector2D<float>;
using SilkVector3 = Silk.NET.Maths.Vector3D<float>;
using SilkVector4 = Silk.NET.Maths.Vector4D<float>;
using SilkMatrix = Silk.NET.Maths.Matrix4X4<float>;
using SilkQuaternion = Silk.NET.Maths.Quaternion<float>;

namespace LibRender2.SilkNet
{
	/// <summary>
	/// Conversions between the engine's double-precision math types
	/// (<see cref="OpenBveApi.Math.Vector2"/>, <see cref="Vector3"/>, <see cref="Vector4"/>,
	/// <see cref="Matrix4D"/>, <see cref="Quaternion"/>) and Silk.NET.Maths float types.
	/// </summary>
	/// <remarks>
	/// OpenBveApi math is double-precision and is the plugin-facing API, so it stays as it is;
	/// Silk.NET.Maths is what new renderer code (and eventually the Vulkan renderer) computes
	/// with. These conversions are the boundary between the two. The OpenBveApi-to-Silk
	/// direction narrows double to float and is lossy at extreme magnitudes; the reverse
	/// direction widens exactly. Matrix element order is preserved one-to-one: row <c>i</c>
	/// of the Matrix4D becomes row <c>i</c> (M<i>i</i>1..M<i>i</i>4) of the Silk matrix.
	/// OpenBVE uploads matrices column-major (<c>transpose: false</c> - see
	/// <c>Shader.ConvertToMatrix4</c>, which maps Matrix4D rows onto Silk Matrix4X4 rows
	/// 1:1 and relies on GL reading the uploaded memory as columns).
	/// </remarks>
	public static class SilkMathConversions
	{
		// -- OpenBveApi (double) <-> Silk.NET.Maths (float) --

		public static SilkVector2 ToSilk(Vector2 value)
		{
			return new SilkVector2((float)value.X, (float)value.Y);
		}

		public static Vector2 FromSilk(SilkVector2 value)
		{
			return new Vector2(value.X, value.Y);
		}

		public static SilkVector3 ToSilk(Vector3 value)
		{
			return new SilkVector3((float)value.X, (float)value.Y, (float)value.Z);
		}

		public static Vector3 FromSilk(SilkVector3 value)
		{
			return new Vector3(value.X, value.Y, value.Z);
		}

		public static SilkVector4 ToSilk(Vector4 value)
		{
			return new SilkVector4((float)value.X, (float)value.Y, (float)value.Z, (float)value.W);
		}

		public static Vector4 FromSilk(SilkVector4 value)
		{
			return new Vector4(value.X, value.Y, value.Z, value.W);
		}

		public static SilkMatrix ToSilk(Matrix4D value)
		{
			return new SilkMatrix(
				(float)value.Row0.X, (float)value.Row0.Y, (float)value.Row0.Z, (float)value.Row0.W,
				(float)value.Row1.X, (float)value.Row1.Y, (float)value.Row1.Z, (float)value.Row1.W,
				(float)value.Row2.X, (float)value.Row2.Y, (float)value.Row2.Z, (float)value.Row2.W,
				(float)value.Row3.X, (float)value.Row3.Y, (float)value.Row3.Z, (float)value.Row3.W);
		}

		public static Matrix4D FromSilk(SilkMatrix value)
		{
			// Read back through the Mij properties so the element mapping is self-evident.
			return new Matrix4D(new[]
			{
				(double)value.M11, (double)value.M12, (double)value.M13, (double)value.M14,
				(double)value.M21, (double)value.M22, (double)value.M23, (double)value.M24,
				(double)value.M31, (double)value.M32, (double)value.M33, (double)value.M34,
				(double)value.M41, (double)value.M42, (double)value.M43, (double)value.M44
			});
		}

		public static SilkQuaternion ToSilk(Quaternion value)
		{
			return new SilkQuaternion((float)value.X, (float)value.Y, (float)value.Z, (float)value.W);
		}

		public static Quaternion FromSilk(SilkQuaternion value)
		{
			return new Quaternion(value.X, value.Y, value.Z, value.W);
		}

	}
}
