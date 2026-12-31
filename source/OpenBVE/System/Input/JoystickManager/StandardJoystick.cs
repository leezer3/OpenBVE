using System;
using System.Security.Cryptography;
using System.Text;
using Silk.NET.Input;

namespace OpenBve.Input
{
	/// <summary>Represents a standard joystick, handled via Silk.NET</summary>
		internal class StandardJoystick : AbstractJoystick
		{
			private readonly IJoystick joystick;
			private readonly Guid Guid;

		internal StandardJoystick(IJoystick joystick)
		{
			this.joystick = joystick;
			Handle = joystick.Index;
			Name = joystick.Name;
			if (Name.IndexOf("densha", StringComparison.InvariantCultureIgnoreCase) != -1 || Name.IndexOf("電車でGO", StringComparison.InvariantCultureIgnoreCase) != -1)
			{
				ConfigurationLink = ConfigurationLink.DenshaDeGo;
			}
			if (Name.IndexOf("mascon", StringComparison.InvariantCultureIgnoreCase) != -1)
			{
				ConfigurationLink = ConfigurationLink.Zuiki;
			}
			using (MD5 md5 = MD5.Create())
			{
				byte[] hash = md5.ComputeHash(Encoding.UTF8.GetBytes(Name ?? string.Empty));
				Guid = new Guid(hash);
			}
		}

		internal override ButtonState GetButton(int button)
		{
			if (joystick == null || joystick.Buttons == null || button < 0 || button >= joystick.Buttons.Count)
			{
				return ButtonState.Released;
			}
			return joystick.Buttons[button].Pressed ? ButtonState.Pressed : ButtonState.Released;
		}

		internal override double GetAxis(int axis)
		{
			if (joystick == null || joystick.Axes == null || axis < 0 || axis >= joystick.Axes.Count)
			{
				return 0.0;
			}
			return joystick.Axes[axis].Position;
		}

		internal override JoystickHatState GetHat(int Hat)
		{
			if (joystick == null || joystick.Hats == null || Hat < 0 || Hat >= joystick.Hats.Count)
			{
				return new JoystickHatState(HatPosition.Centered);
			}
			switch (joystick.Hats[Hat].Position)
			{
				case Position2D.Centered:
					return new JoystickHatState(HatPosition.Centered);
				case Position2D.Up:
					return new JoystickHatState(HatPosition.Up);
				case Position2D.UpRight:
					return new JoystickHatState(HatPosition.UpRight);
				case Position2D.Right:
					return new JoystickHatState(HatPosition.Right);
				case Position2D.DownRight:
					return new JoystickHatState(HatPosition.DownRight);
				case Position2D.Down:
					return new JoystickHatState(HatPosition.Down);
				case Position2D.DownLeft:
					return new JoystickHatState(HatPosition.DownLeft);
				case Position2D.Left:
					return new JoystickHatState(HatPosition.Left);
				case Position2D.UpLeft:
					return new JoystickHatState(HatPosition.UpLeft);
				default:
					return new JoystickHatState(HatPosition.Centered);
			}
		}

		internal override int AxisCount()
		{
			return joystick?.Axes?.Count ?? 0;
		}

		internal override int ButtonCount()
		{
			return joystick?.Buttons?.Count ?? 0;
		}

		internal override int HatCount()
		{
			return joystick?.Hats?.Count ?? 0;
		}

		internal override void Poll()
		{
			// Silk.NET state is live, updated by the window loop; nothing to poll
		}

		internal override bool IsConnected()
		{
			return joystick != null && joystick.IsConnected;
		}
		
		internal override Guid GetGuid()
		{
			return Guid;
		}

		public override string ToString()
		{
			return "GUID: " + Guid + ", Name: " + Name + ", Buttons: " + ButtonCount() + ", Axis: " + AxisCount() + ", Hats: " + HatCount();
		}
	}
}
