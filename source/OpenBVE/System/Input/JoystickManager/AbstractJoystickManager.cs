using System;
using System.Collections.Generic;

namespace OpenBve.Input
{
	internal abstract class JoystickManager
	{
		/// <summary>Holds all joysticks currently attached to the computer.</summary>
		internal Dictionary<Guid, AbstractJoystick> AttachedJoysticks = new Dictionary<Guid, AbstractJoystick>();

		/// <returns>Call this function to refresh the list of available joysticks and their capabilities</returns>
		internal abstract void RefreshJoysticks();

		internal bool RailDriverInit;

		/// <summary>Gets the number of RailDriver controllers connected</summary>
		internal virtual int RailDriverCount => 0;

		internal ButtonState GetButton(Guid Device, int Button)
		{
			if (AttachedJoysticks.ContainsKey(Device))
			{
				return AttachedJoysticks[Device].GetButton(Button);
			}
			return ButtonState.Released;
		}

		internal double GetAxis(Guid Device, int Axis)
		{
			if (AttachedJoysticks.ContainsKey(Device))
			{
				return AttachedJoysticks[Device].GetAxis(Axis);
			}
			return 0.0;
		}

		internal JoystickHatState GetHat(Guid Device, int Hat)
		{
			if (AttachedJoysticks.ContainsKey(Device))
			{
				return AttachedJoysticks[Device].GetHat(Hat);
			}
			return new JoystickHatState();
		}

		/// <summary>Enumerates the Silk input context's joysticks (null before window creation).</summary>
		internal void RefreshSilkJoysticks()
		{
			if (Program.SilkJoysticks == null)
			{
				return;
			}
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

		internal Guid GetGuidByHandleIndex(int index)
		{
			foreach (AbstractJoystick joystick in AttachedJoysticks.Values)
			{
				if (joystick.Handle == index)
				{
					return joystick.GetGuid();
				}
			}
			return Guid.Empty;
		}
	}
}
