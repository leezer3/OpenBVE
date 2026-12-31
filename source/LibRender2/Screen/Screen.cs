using System.Collections.Generic;
using OpenBveApi.Hosts;

namespace LibRender2.Screens
{
	public class Screen
	{
		/// <summary>Stores the current width of the screen.</summary>
		public int Width = 0;
		/// <summary>Stores the current height of the screen.</summary>
		public int Height = 0;
		/// <summary>The current aspect ratio</summary>
		public double AspectRatio;
		/// <summary>Whether the screen is set to fullscreen mode.</summary>
		public bool Fullscreen = false;
		/// <summary>Whether the window is currently minimized</summary>
		public bool Minimized = false;
		private readonly BaseRenderer renderer;
		private List<ScreenResolution> availableResolutions;

		/// <summary>Holds the available screen resolutions. Populated lazily from the
		/// renderer's Silk monitor on first access (the window may not exist yet
		/// when the Screen is constructed).</summary>
		public List<ScreenResolution> AvailableResolutions
		{
			get
			{
				if (availableResolutions == null)
				{
					availableResolutions = renderer.GetAvailableResolutions();
				}
				return availableResolutions;
			}
		}

		internal Screen(BaseRenderer renderer)
		{
			this.renderer = renderer;
			if (renderer.currentHost.Application == HostApplication.TrainEditor2 || renderer.currentHost.Application == HostApplication.TrainEditor)
			{
				// TrainEditor2's preview window has no monitor to enumerate; fullscreen is irrelevant there.
				availableResolutions = new List<ScreenResolution>();
				Width = 568;
				Height = 593;
			}
		}
	}
}
