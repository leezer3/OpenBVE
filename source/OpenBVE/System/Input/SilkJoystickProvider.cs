using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using OpenBveApi.Input;
using Silk.NET.Input;
using ButtonState = OpenBveApi.Input.ButtonState;
using JoystickCapabilities = OpenBveApi.Input.JoystickCapabilities;
using JoystickHat = OpenBveApi.Input.JoystickHat;
using JoystickHatState = OpenBveApi.Input.JoystickHatState;
using JoystickState = OpenBveApi.Input.JoystickState;

namespace OpenBve
{
	/// <summary>
	/// Bridges the host's Silk.NET.Input joystick list to the host-agnostic
	/// <see cref="OpenBveApi.Input.Joystick"/> API used by input device plugins.
	/// </summary>
	internal sealed class SilkJoystickProvider : IJoystickProvider
	{
		private IReadOnlyList<IJoystick> Joysticks => Program.SilkJoysticks;

		private static IJoystick Find(int index)
		{
			IReadOnlyList<IJoystick> joysticks = Program.SilkJoysticks;
			if (joysticks == null || index < 0 || index >= joysticks.Count)
			{
				return null;
			}
			return joysticks[index];
		}

		public JoystickCapabilities GetCapabilities(int index)
		{
			IJoystick joystick = Find(index);
			if (joystick == null)
			{
				return new JoystickCapabilities { IsConnected = false };
			}
			return new JoystickCapabilities
			{
				IsConnected = joystick.IsConnected,
				AxisCount = joystick.Axes?.Count ?? 0,
				ButtonCount = joystick.Buttons?.Count ?? 0,
				HatCount = joystick.Hats?.Count ?? 0
			};
		}

		public JoystickState GetState(int index)
		{
			IJoystick joystick = Find(index);
			if (joystick == null)
			{
				return new JoystickState(false, null, null, null);
			}
			float[] axes = new float[joystick.Axes?.Count ?? 0];
			for (int i = 0; i < axes.Length; i++)
			{
				axes[i] = joystick.Axes[i].Position;
			}
			ButtonState[] buttons = new ButtonState[joystick.Buttons?.Count ?? 0];
			for (int i = 0; i < buttons.Length; i++)
			{
				buttons[i] = joystick.Buttons[i].Pressed ? ButtonState.Pressed : ButtonState.Released;
			}
			JoystickHatState[] hats = new JoystickHatState[joystick.Hats?.Count ?? 0];
			for (int i = 0; i < hats.Length; i++)
			{
				hats[i] = ConvertHat(joystick.Hats[i].Position);
			}
			return new JoystickState(joystick.IsConnected, axes, buttons, hats);
		}

		public Guid GetGuid(int index)
		{
			IJoystick joystick = Find(index);
			if (joystick == null)
			{
				return Guid.Empty;
			}
			int vid, pid;
			if (HidDeviceInfo.TryGetVendorProduct(joystick.Name, out vid, out pid))
			{
				// Encode VID/PID the same way the legacy joystick GUID did so plugin
				// controller ID tables (VID:PID) continue to match.
				uint a = (uint)((pid << 16) | vid);
				return new Guid(unchecked((int)a), 0, 0, new byte[8]);
			}
			using (MD5 md5 = MD5.Create())
			{
				return new Guid(md5.ComputeHash(Encoding.UTF8.GetBytes(joystick.Name ?? string.Empty)));
			}
		}

		public string GetName(int index)
		{
			IJoystick joystick = Find(index);
			return joystick == null ? string.Empty : joystick.Name;
		}

		private static JoystickHatState ConvertHat(Position2D position)
		{
			switch (position)
			{
				case Position2D.Up: return new JoystickHatState(JoystickHat.Up);
				case Position2D.UpRight: return new JoystickHatState(JoystickHat.UpRight);
				case Position2D.Right: return new JoystickHatState(JoystickHat.Right);
				case Position2D.DownRight: return new JoystickHatState(JoystickHat.DownRight);
				case Position2D.Down: return new JoystickHatState(JoystickHat.Down);
				case Position2D.DownLeft: return new JoystickHatState(JoystickHat.DownLeft);
				case Position2D.Left: return new JoystickHatState(JoystickHat.Left);
				case Position2D.UpLeft: return new JoystickHatState(JoystickHat.UpLeft);
				default: return new JoystickHatState(JoystickHat.Centered);
			}
		}
	}
}
