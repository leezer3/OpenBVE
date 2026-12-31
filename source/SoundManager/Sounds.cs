using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using OpenBveApi.Sounds;

namespace SoundManager
{
	public abstract partial class SoundsBase
	{
		// --- members ---

		/// <summary>The current OpenAL device.</summary>
		private unsafe Silk.NET.OpenAL.Device* OpenAlDevice;

		/// <summary>The current OpenAL context.</summary>
		private unsafe Silk.NET.OpenAL.Context* OpenAlContext;

		/// <summary>Playback device handle for resolving alcCapture* entry points (MicCapture).</summary>
		internal static IntPtr CaptureProcAddressDevice;

		/// <summary>A list of all sound buffers.</summary>
		private readonly List<SoundBuffer> Buffers = new List<SoundBuffer>();

		/// <summary>A list of all sound sources.</summary>
		protected internal static SoundSource[] Sources = new SoundSource[16];

		/// <summary>The number of sound sources.</summary>
		protected internal static int SourceCount = 0;

		/// <summary>The gain threshold. Sounds with gains below this value are not played.</summary>
		protected const double GainThreshold = 0.0001;

		/// <summary>Whether all sounds are mute.</summary>
		public bool GlobalMute = false;

		/// <summary>Whether to play microphone sound or not.</summary>
		public bool IsPlayingMicSounds = false;

		/// <summary>Sampling rate of a microphone</summary>
		private const int SamplingRate = 44100;

		/// <summary>Buffer size of a microphone</summary>
		private const int BufferSize = 4410;

		/// <summary>The current microphone capture device.</summary>
		protected MicCapture OpenAlMic = null;

		/// <summary>A list of all microphone sources.</summary>
		protected readonly List<MicSource> MicSources = new List<MicSource>();

		/// <summary>Buffer for storing recorded data.</summary>
		protected readonly byte[] MicStore = new byte[BufferSize * 2];

		private readonly HostInterface CurrentHost;

		/// <summary>Whether sound events are currently suppressed</summary>
		public static bool SuppressSoundEvents = false;

		protected internal int SystemMaxSounds = int.MaxValue;
		// --- linear distance clamp model ---

		/// <summary>The factor by which the inner radius is multiplied to give the outer radius.</summary>
		public double OuterRadiusFactor;
		protected double OuterRadiusFactorSpeed;
		protected double OuterRadiusFactorMaximumSpeed;
		protected double OuterRadiusFactorMinimum;
		protected double OuterRadiusFactorMaximum;


		// --- inverse distance clamp model ---

		public double LogClampFactor = -15.0;
		protected const double MinLogClampFactor = -20.0;
		protected const double MaxLogClampFactor = -1.0;

		internal readonly Thread SoundLoaderThread;

		private bool soundThread = true;
		private readonly ConcurrentQueue<ThreadStart> SoundLoaderQueue = new ConcurrentQueue<ThreadStart>();

		protected SoundsBase(HostInterface currentHost)
		{
			CurrentHost = currentHost;
			SoundLoaderThread = new Thread(SoundThread);
		}

		/// <summary>Initializes audio.</summary>
		/// <param name="range">The sound range to use.</param>
		/// <param name="initializeCapture">Whether to open the default audio capture device. Viewers do not need this.</param>
		/// <returns>Whether initializing audio was successful.</returns>
		/// <remarks>A call to DeInitialize should be made when closing the program to release any held resources</remarks>
		public unsafe void Initialize(SoundRange range, bool initializeCapture = true)
		{
			if (CurrentHost.Platform == HostPlatform.MicrosoftWindows)
			{
				/*
				*  If shipping an AnyCPU build and OpenALSoft / SDL, these are architecture specific PInvokes
				*  Add the appropriate search path so this will work (common convention)
				*/
				string path = Path.GetDirectoryName(Assembly.GetEntryAssembly()?.Location);
				if (path != null)
				{
					path = Path.Combine(path, IntPtr.Size == 4 ? "x86" : "x64");
					bool ok = SetDllDirectory(path);
					if (!ok) throw new System.ComponentModel.Win32Exception();
				}
			}
			DeInitialize();

			switch (range)
			{
				case SoundRange.Low:
					OuterRadiusFactorMinimum = 2.0;
					OuterRadiusFactorMaximum = 8.0;
					OuterRadiusFactorMaximumSpeed = 1.0;
					break;
				case SoundRange.Medium:
					OuterRadiusFactorMinimum = 4.0;
					OuterRadiusFactorMaximum = 16.0;
					OuterRadiusFactorMaximumSpeed = 2.0;
					break;
				case SoundRange.High:
					OuterRadiusFactorMinimum = 6.0;
					OuterRadiusFactorMaximum = 24.0;
					OuterRadiusFactorMaximumSpeed = 3.0;
					break;
			}
			OuterRadiusFactor = Math.Sqrt(OuterRadiusFactorMinimum * OuterRadiusFactorMaximum);
			OuterRadiusFactorSpeed = 0.0;
			// Silk bindings load here, after SetDllDirectory above has pointed the
			// loader at the shipped OpenAL Soft binaries.
			Al.Context = Silk.NET.OpenAL.ALContext.GetApi();
			Al.Instance = Silk.NET.OpenAL.AL.GetApi();
			OpenAlDevice = Al.Context.OpenDevice(null);
			CaptureProcAddressDevice = (IntPtr)OpenAlDevice;
			string deviceName = OpenAlDevice != null ? Al.Context.GetContextProperty(OpenAlDevice, Silk.NET.OpenAL.GetContextString.DeviceSpecifier) : null;
			if ((Environment.OSVersion.Platform == PlatformID.Win32S | Environment.OSVersion.Platform == PlatformID.Win32Windows | Environment.OSVersion.Platform == PlatformID.Win32NT) && deviceName == "Generic Software")
			{
				/*
				 * Creative OpenAL implementation on Windows seems to be limited to max 16 simultaneous sounds
				 * Now shipping OpenAL Soft, but detect this and don't glitch
				 */
				SystemMaxSounds = 16;
			}
			if (initializeCapture)
			{
				try
				{
					OpenAlMic = new MicCapture(SamplingRate, BufferSize);
				}
				catch
				{
					OpenAlMic = null;
				}
			}
			SoundLoaderThread.Start();
			if (OpenAlDevice != null)
			{
				OpenAlContext = Al.Context.CreateContext(OpenAlDevice, null);
				if (OpenAlContext != null)
				{
					Al.Context.MakeContextCurrent(OpenAlContext);
					try
					{
						Al.Instance.SpeedOfSound(343.0f);
					}
					catch
					{
						CurrentHost.AddMessage(MessageType.Error, false, Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"errors","sound_openal_version"}));
					}
					Al.Instance.DistanceModel(Silk.NET.OpenAL.DistanceModel.None);
					return;
				}
				Al.Context.CloseDevice(OpenAlDevice);
				OpenAlDevice = null;
				if (OpenAlMic != null)
				{
					OpenAlMic.Dispose();
					OpenAlMic = null;
				}
				CurrentHost.AddMessage(MessageType.Error, false, Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"errors","sound_openal_context"}));
				return;
			}
			OpenAlContext = null;
			CurrentHost.AddMessage(MessageType.Error, false, Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"errors","sound_openal_device"}));
		}

		/// <summary>Deinitializes audio.</summary>
		public unsafe void DeInitialize()
		{
			soundThread = false;
			StopAllSounds();
			UnloadAllBuffers();
			UnloadAllMicBuffers();
			if (OpenAlContext != null)
			{
				Al.Context.MakeContextCurrent(null);
				Al.Context.DestroyContext(OpenAlContext);
				OpenAlContext = null;
			}
			if (OpenAlDevice != null)
			{
				Al.Context.CloseDevice(OpenAlDevice);
				OpenAlDevice = null;
			}
			if (OpenAlMic != null)
			{
				OpenAlMic.Dispose();
				OpenAlMic = null;
			}
		}
		
		private void SoundThread()
		{
			soundThread = true;
			while (soundThread)
			{
				if (SoundLoaderQueue.TryDequeue(out ThreadStart result))
				{
					result.Invoke();
				}
				else
				{
					Thread.Sleep(100);	
				}
			}
		}

		// --- registering buffers ---

		/// <summary>Registers a sound buffer and returns a handle to the buffer.</summary>
		/// <param name="path">The path to the sound.</param>
		/// <param name="radius">The default effective radius.</param>
		/// <returns>The handle to the sound buffer.</returns>
		public SoundBuffer RegisterBuffer(string path, double radius)
		{
			if (!File.Exists(path))
			{
				return null;
			}
			for (int i = 0; i < Buffers.Count; i++)
			{
				if (!(Buffers[i].Origin is PathOrigin))
				{
					continue;
				}

				if (((PathOrigin)Buffers[i].Origin).Path == path)
				{
					return Buffers[i];
				}
			}

			
			try
			{
				SoundBuffer registeredBuffer = new SoundBuffer(CurrentHost, path, radius);
				Buffers.Add(registeredBuffer);
				return registeredBuffer;
			}
			catch
			{
				return null;
			}
		}

		/// <summary>Registers a sound buffer and returns a handle to the buffer.</summary>
		/// <param name="data">The raw sound data.</param>
		/// <param name="radius">The default effective radius.</param>
		/// <returns>The handle to the sound buffer.</returns>
		public SoundBuffer RegisterBuffer(Sound data, double radius)
		{
			try
			{
				SoundBuffer registeredBuffer = new SoundBuffer(data, radius);
				Buffers.Add(registeredBuffer);
				return registeredBuffer;
			}
			catch
			{
				return null;
			}
		}

		// --- loading buffers ---

		/// <summary>Loads the specified sound buffer.</summary>
		/// <param name="buffer">The sound buffer.</param>
		/// <returns>Whether loading the buffer was successful.</returns>
		public void LoadBuffer(SoundBuffer buffer)
		{
			SoundLoaderQueue.Enqueue(buffer.Load);
		}

		// --- unloading buffers ---

		/// <summary>Cancels queued sound loads that have not started.</summary>
		public void CancelPendingLoads()
		{
			while (SoundLoaderQueue.TryDequeue(out _))
			{
			}
		}

		/// <summary>Unloads all sound buffers immediately.</summary>
		public void UnloadAllBuffers()
		{
			for (int i = 0; i < Buffers.Count; i++)
			{
				Buffers[i].Unload();
			}
			Buffers.Clear();
		}

		/// <summary>Unloads the specified microphone buffer.</summary>
		/// <param name="source"></param>
		/// <param name="number"></param>
		protected void UnloadMicBuffers(uint source, int number)
		{
			if (number > 0 && Al.Instance != null)
			{
				uint[] buffers = new uint[number];
				Al.Instance.SourceUnqueueBuffers(source, buffers);
				Al.Instance.DeleteBuffers(buffers);
			}
		}

		/// <summary>Unloads all microphone buffers immediately.</summary>
		private void UnloadAllMicBuffers()
		{
			foreach (MicSource source in MicSources)
			{
				int state = 0;
				if (Al.Instance != null) Al.Instance.GetSourceProperty(source.OpenAlSourceName, Silk.NET.OpenAL.GetSourceInteger.BuffersProcessed, out state);
				UnloadMicBuffers(source.OpenAlSourceName, state);
			}
		}


		// --- play or stop sounds ---

		/// <summary>Plays a sound.</summary>
		/// <param name="buffer">The sound buffer.</param>
		/// <param name="pitch">The pitch change factor.</param>
		/// <param name="volume">The volume change factor.</param>
		/// <param name="position">The position. If a train car is specified, the position is relative to the car, otherwise absolute.</param>
		/// <param name="parent">The parent object the sound is attached to, or a null reference.</param>
		/// <param name="looped">Whether to play the sound in a loop.</param>
		/// <returns>The sound source.</returns>
		public SoundSource PlaySound(SoundHandle buffer, double pitch, double volume, OpenBveApi.Math.Vector3 position, object parent, bool looped)
		{
			if (buffer is SoundBuffer b)
			{
				if (Sources.Length == SourceCount)
				{
					Array.Resize(ref Sources, Sources.Length << 1);
				}
				Sources[SourceCount] = new SoundSource(b, b.Radius, pitch, volume, position, parent, looped);
				SourceCount++;
				return Sources[SourceCount - 1];
			}

			return null;
		}

		/// <summary>Register the position to play microphone input.</summary>
		/// <param name="position">The position.</param>
		/// <param name="backwardTolerance">allowed tolerance in the backward direction</param>
		/// <param name="forwardTolerance">allowed tolerance in the forward direction</param>
		public void PlayMicSound(OpenBveApi.Math.Vector3 position, double backwardTolerance, double forwardTolerance)
		{
			if (OpenAlMic == null)
			{
				// This hardware has no AudioCapture device.
				return;
			}

			MicSources.Add(new MicSource(OpenAlMic, MicStore, position, backwardTolerance, forwardTolerance));
		}

		/// <summary>Stops the specified sound source.</summary>
		/// <param name="source">The sound source, or a null reference.</param>
		public void StopSound(SoundSource source)
		{
			if (source != null)
			{
				if (source.State == SoundSourceState.Playing)
				{
					Al.Instance?.DeleteSource(source.OpenAlSourceName);
					source.OpenAlSourceName = 0;
				}
				source.State = SoundSourceState.Stopped;
			}
		}

		/// <summary>Stops all sounds.</summary>
		public void StopAllSounds()
		{
			for (int i = 0; i < SourceCount; i++)
			{
				if (Sources[i] == null)
				{
					continue;
				}
				if (Sources[i].State == SoundSourceState.Playing)
				{
					Al.Instance?.DeleteSource(Sources[i].OpenAlSourceName);
					Sources[i].OpenAlSourceName = 0;
				}
				Sources[i].State = SoundSourceState.Stopped;
			}
		}

		/// <summary>Stops all sounds that are attached to the specified train.</summary>
		/// <param name="train">The train.</param>
		public virtual void StopAllSounds(object train)
		{
			for (int i = 0; i < SourceCount; i++)
			{
				if (Sources[i] == null)
				{
					continue;
				}
				if (Sources[i].Parent == train)
				{
					if (Sources[i].State == SoundSourceState.Playing)
					{
						Al.Instance?.DeleteSource(Sources[i].OpenAlSourceName);
						Sources[i].OpenAlSourceName = 0;
					}
					Sources[i].State = SoundSourceState.Stopped;
				}
			}
		}


		// --- tests ---

		/// <summary>Checks whether the specified sound is playing or supposed to be playing.</summary>
		/// <param name="Source">The sound source, or a null reference.</param>
		/// <returns>Whether the sound is playing or supposed to be playing.</returns>
		public bool IsPlaying(object Source)
		{
			if (Source is SoundSource source)
			{
				if (source.State == SoundSourceState.PlayPending | source.State == SoundSourceState.Playing)
				{
					return true;
				}
			}
			return false;
		}

		/// <summary>Checks whether the specified sound is stopped or supposed to be stopped.</summary>
		/// <param name="source">The sound source, or a null reference.</param>
		/// <returns>Whether the sound is stopped or supposed to be stopped.</returns>
		protected bool IsStopped(SoundSource source)
		{
			if (source != null)
			{
				if (source.State == SoundSourceState.StopPending | source.State == SoundSourceState.Stopped)
				{
					return true;
				}
			}
			return false;
		}

		// --- statistics ---

		/// <summary>Gets the number of registered sound buffers.</summary>
		/// <returns>The number of registered sound buffers.</returns>
		public int GetNumberOfRegisteredBuffers()
		{
			return Buffers.Count;
		}

		/// <summary>Gets the number of loaded sound buffers.</summary>
		/// <returns>The number of loaded sound buffers.</returns>
		public int GetNumberOfLoadedBuffers()
		{
			int count = 0;
			for (int i = 0; i < Buffers.Count; i++)
			{
				if (Buffers[i].Loaded == SoundBufferState.Loading || Buffers[i].Loaded == SoundBufferState.Loaded)
				{
					count++;
				}
			}
			return count;
		}

		/// <summary>Gets the number of registered sound sources.</summary>
		/// <returns>The number of registered sound sources.</returns>
		public int GetNumberOfRegisteredSources()
		{
			return SourceCount;
		}

		/// <summary>Gets the number of playing sound sources.</summary>
		/// <returns>The number of playing sound sources.</returns>
		public int GetNumberOfPlayingSources()
		{
			int count = 0;
			for (int i = 0; i < SourceCount; i++)
			{
				if (Sources[i] == null)
				{
					continue;
				}
				if (Sources[i].State == SoundSourceState.Playing)
				{
					count++;
				}
			}
			return count;
		}

		[DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
		private static extern bool SetDllDirectory(string path);
	}
}


