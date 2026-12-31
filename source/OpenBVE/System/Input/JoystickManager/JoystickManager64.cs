using System;
using System.Runtime.InteropServices;
using OpenBveApi.Hosts;
using PIEHid64Net;

namespace OpenBve.Input
{
	internal class JoystickManager64 : JoystickManager
	{
		private readonly PIEDevice[] devices;

		internal JoystickManager64()
		{
			if (Program.CurrentHost.Platform == HostPlatform.MicrosoftWindows && RuntimeInformation.ProcessArchitecture != Architecture.Arm64)
			{
				devices = PIEDevice.EnumeratePIE();
			}
		}
		
		internal override int RailDriverCount => devices?.Length ?? 0;

		internal override void RefreshJoysticks()
		{
			//Load the list of attached Silk.NET joysticks (null before window creation)
			if (Program.SilkJoysticks != null)
			{
				foreach (Silk.NET.Input.IJoystick joystick in Program.SilkJoysticks)
				{
					try
					{
						if (joystick == null)
						{
							continue;
						}
						if (joystick.Axes.Count == 0 && joystick.Buttons.Count == 0 && joystick.Hats.Count == 0)
						{
							continue;
						}
						// A joystick with 56 buttons and zero axis is likely the RailDriver
						if (joystick.Axes.Count == 0 && joystick.Buttons.Count == 56)
						{
							continue;
						}

						StandardJoystick newJoystick = new StandardJoystick(joystick);

						if (AttachedJoysticks.ContainsKey(newJoystick.GetGuid()))
						{
							AttachedJoysticks[newJoystick.GetGuid()].Handle = joystick.Index;
							AttachedJoysticks[newJoystick.GetGuid()].Disconnected = false;
						}
						else
						{
							AttachedJoysticks.Add(newJoystick.GetGuid(), newJoystick);
						}
					}
					catch
					{
						// ignored
					}
				}
			}
			if (Program.CurrentHost.Platform != HostPlatform.MicrosoftWindows || devices == null || RailDriverInit)
			{
				return;
			}
			//Enumerate all PI Engineering devices
			RailDriverInit = true;
			for (int i = 0; i < devices.Length; i++)
			{
				if (devices[i].HidUsagePage == 0xc)
				{
					switch (devices[i].Pid)
					{
						case 210:
							//Raildriver controller
							RailDriver64 newJoystick = new RailDriver64(devices[i])
							{
								Name = "RailDriver Desktop Cab Controller (64-bit)",
								Handle = i,
								wData = new byte[]
								{
									0,134,0,0,0,0,0,0,0
								}
							};
							if (!AttachedJoysticks.ContainsKey(AbstractRailDriver.Guid))
							{
								AttachedJoysticks.Add(AbstractRailDriver.Guid, newJoystick);
								devices[i].SetupInterface();
								devices[i].SetDataCallback(newJoystick);
								devices[i].SetErrorCallback(newJoystick);
							}
							break;
					}

				}
			}
			

		}
	}
}
