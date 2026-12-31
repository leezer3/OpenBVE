using System;
using System.Runtime.InteropServices;
using OpenBveApi.Hosts;
using PIEHid32Net;

namespace OpenBve.Input
{
	internal class JoystickManager32 : JoystickManager
	{
		private readonly PIEDevice[] devices;

		internal JoystickManager32()
		{
			if (Program.CurrentHost.Platform == HostPlatform.MicrosoftWindows && RuntimeInformation.ProcessArchitecture != Architecture.Arm)
			{
				devices = PIEDevice.EnumeratePIE();
			}
		}
		
		internal override int RailDriverCount => devices?.Length ?? 0;

		internal override void RefreshJoysticks()
		{
			//Load the list of attached Silk.NET joysticks (null before window creation)
			RefreshSilkJoysticks();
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
							RailDriver32 newJoystick = new RailDriver32(devices[i])
							{
								Name = "RailDriver Desktop Cab Controller (32-bit)",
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
