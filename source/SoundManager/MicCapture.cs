using System;
using System.Runtime.InteropServices;

namespace SoundManager
{
	/// <summary>
	/// Microphone capture shim (Phase 4). Silk.NET.OpenAL 2.23 binds playback only —
	/// the alcCapture* entry points have no managed home — so they are resolved from
	/// the already-loaded OpenAL library via <see cref="Silk.NET.OpenAL.ALContext.GetProcAddress"/>
	/// and called through delegates (same "loader of the current owner wins" pattern
	/// as LibRender2's SilkGl). Mirrors the small OpenTK AudioCapture surface the
	/// code actually used: Start/Stop/IsRunning/AvailableSamples/ReadSamples plus
	/// the fixed Mono16/frequency the game opened the device with.
	/// </summary>
	public sealed class MicCapture : IDisposable
	{
		[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
		private delegate IntPtr CaptureOpenDelegate(string deviceName, uint frequency, Silk.NET.OpenAL.BufferFormat format, uint bufferSize);

		[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
		private delegate bool CaptureCloseDelegate(IntPtr device);

		[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
		private delegate void CaptureVoidDelegate(IntPtr device);

		[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
		private delegate void CaptureSamplesDelegate(IntPtr device, IntPtr buffer, int samples);

		[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
		private delegate void GetIntegerDelegate(IntPtr device, int param, int size, IntPtr data);

		// ALC_CAPTURE_SAMPLES
		private const int AlCaptureSamples = 0x312;

		private readonly CaptureCloseDelegate closeDevice;
		private readonly CaptureVoidDelegate startCapture;
		private readonly CaptureVoidDelegate stopCapture;
		private readonly CaptureSamplesDelegate captureSamples;
		private readonly GetIntegerDelegate getInteger;
		private IntPtr device;

		/// <summary>The capture format (always Mono16, as opened).</summary>
		public Silk.NET.OpenAL.BufferFormat SampleFormat
		{
			get { return Silk.NET.OpenAL.BufferFormat.Mono16; }
		}

		/// <summary>The capture frequency in Hz.</summary>
		public int SampleFrequency { get; }

		/// <summary>Whether capture is currently running.</summary>
		public bool IsRunning { get; private set; }

		/// <summary>Frames available to read.</summary>
		public int AvailableSamples
		{
			get
			{
				if (device == IntPtr.Zero || getInteger == null)
				{
					return 0;
				}
				int count = 0;
				unsafe
				{
					getInteger(device, AlCaptureSamples, sizeof(int), (IntPtr)(&count));
				}
				return count;
			}
		}

		public MicCapture(int frequency, uint bufferSize)
		{
			SampleFrequency = frequency;
			Silk.NET.OpenAL.ALContext alc = Al.Context;
			if (alc == null)
			{
				throw new InvalidOperationException("OpenAL context API unavailable.");
			}
			// GetProcAddress needs a device handle; the playback device is the one
			// SoundsBase opened. The capture entry points are library exports.
			IntPtr playback = SoundsBase.CaptureProcAddressDevice;
			CaptureOpenDelegate open = Resolve<CaptureOpenDelegate>(alc, playback, "alcCaptureOpenDevice");
			closeDevice = Resolve<CaptureCloseDelegate>(alc, playback, "alcCaptureCloseDevice");
			startCapture = Resolve<CaptureVoidDelegate>(alc, playback, "alcCaptureStart");
			stopCapture = Resolve<CaptureVoidDelegate>(alc, playback, "alcCaptureStop");
			captureSamples = Resolve<CaptureSamplesDelegate>(alc, playback, "alcCaptureSamples");
			getInteger = Resolve<GetIntegerDelegate>(alc, playback, "alcGetIntegerv");
			device = open(null, (uint)frequency, Silk.NET.OpenAL.BufferFormat.Mono16, bufferSize);
			if (device == IntPtr.Zero)
			{
				throw new InvalidOperationException("alcCaptureOpenDevice failed.");
			}
		}

		private static unsafe T Resolve<T>(Silk.NET.OpenAL.ALContext alc, IntPtr device, string name) where T : class
		{
			IntPtr address = (IntPtr)alc.GetProcAddress((Silk.NET.OpenAL.Device*)device, name);
			if (address == IntPtr.Zero)
			{
				throw new EntryPointNotFoundException(name);
			}
			return Marshal.GetDelegateForFunctionPointer(address, typeof(T)) as T;
		}

		public void Start()
		{
			if (device != IntPtr.Zero && !IsRunning)
			{
				startCapture(device);
				IsRunning = true;
			}
		}

		public void Stop()
		{
			if (device != IntPtr.Zero && IsRunning)
			{
				stopCapture(device);
				IsRunning = false;
			}
		}

		/// <summary>Reads up to <paramref name="samples"/> frames into the buffer (Mono16).</summary>
		public void ReadSamples(byte[] buffer, int samples)
		{
			if (device == IntPtr.Zero || samples <= 0)
			{
				return;
			}
			GCHandle pin = GCHandle.Alloc(buffer, GCHandleType.Pinned);
			try
			{
				captureSamples(device, pin.AddrOfPinnedObject(), samples);
			}
			finally
			{
				pin.Free();
			}
		}

		public void Dispose()
		{
			if (device != IntPtr.Zero)
			{
				Stop();
				closeDevice?.Invoke(device);
				device = IntPtr.Zero;
			}
		}
	}
}


