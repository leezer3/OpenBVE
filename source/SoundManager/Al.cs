namespace SoundManager
{
	/// <summary>
	/// The process-wide Silk.NET.OpenAL binding (Phase 4; replaces OpenTK's static
	/// bindings). Created once in <see cref="SoundsBase.Initialize"/> after the
	/// entry-assembly architecture subfolder has been added to the DLL search path
	/// (the shipped OpenAL Soft binaries), and null before/after that — every call
	/// site null-guards, mirroring the old "no context, no sound" behavior.
	/// The duplicated per-app update loops (OpenBVE/RouteViewer/TrainEditor2)
	/// drive playback through this instance.
	/// </summary>
	public static class Al
	{
		/// <summary>The Silk.NET.OpenAL binding, or null when audio is not initialized.</summary>
		public static Silk.NET.OpenAL.AL Instance;

		/// <summary>The Silk.NET.OpenAL context API (device/context management), or null when uninitialized.</summary>
		internal static Silk.NET.OpenAL.ALContext Context;
	}
}
