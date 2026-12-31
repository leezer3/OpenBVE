using System;

namespace OpenBveApi.Input
{
	/// <summary>Whether a joystick button is pressed.</summary>
	public enum ButtonState
	{
		Released = 0,
		Pressed = 1
	}

	/// <summary>Direction of a joystick hat switch.</summary>
	public enum JoystickHat
	{
		Centered = 0,
		Up = 1,
		Right = 2,
		Down = 3,
		Left = 4,
		UpRight = 5,
		DownRight = 6,
		DownLeft = 7,
		UpLeft = 8
	}

	/// <summary>Direction of a joystick hat switch (matching legacy HatPosition values).</summary>
	public enum HatPosition
	{
		Centered = 0,
		Up = 1,
		Right = 2,
		Down = 3,
		Left = 4,
		UpRight = 5,
		DownRight = 6,
		DownLeft = 7,
		UpLeft = 8
	}

	/// <summary>State of a joystick hat switch.</summary>
	public struct JoystickHatState
	{
		/// <summary>The hat direction.</summary>
		public HatPosition Position;

		public JoystickHatState(HatPosition position)
		{
			Position = position;
		}

		public JoystickHatState(JoystickHat position) : this((HatPosition)position)
		{
		}

		public bool IsUp => Position == HatPosition.Up || Position == HatPosition.UpLeft || Position == HatPosition.UpRight;
		public bool IsDown => Position == HatPosition.Down || Position == HatPosition.DownLeft || Position == HatPosition.DownRight;
		public bool IsLeft => Position == HatPosition.Left || Position == HatPosition.UpLeft || Position == HatPosition.DownLeft;
		public bool IsRight => Position == HatPosition.Right || Position == HatPosition.UpRight || Position == HatPosition.DownRight;
	}

	/// <summary>Static capabilities of a joystick.</summary>
	public struct JoystickCapabilities
	{
		public bool IsConnected;
		public int AxisCount;
		public int ButtonCount;
		public int HatCount;

		public override string ToString()
		{
			return string.Format("{{Axes: {0}; Buttons: {1}; Hats: {2}; IsConnected: {3}}}",
				AxisCount, ButtonCount, HatCount, IsConnected ? "True" : "False");
		}
	}

	/// <summary>Snapshot of a joystick's runtime state.</summary>
	public struct JoystickState
	{
		public bool IsConnected;
		private readonly float[] axes;
		private readonly ButtonState[] buttons;
		private readonly JoystickHatState[] hats;

		public JoystickState(bool isConnected, float[] axes, ButtonState[] buttons, JoystickHatState[] hats)
		{
			IsConnected = isConnected;
			this.axes = axes ?? new float[0];
			this.buttons = buttons ?? new ButtonState[0];
			this.hats = hats ?? new JoystickHatState[0];
		}

		public float GetAxis(int axis)
		{
			return axis >= 0 && axis < axes.Length ? axes[axis] : 0.0f;
		}

		public ButtonState GetButton(int button)
		{
			return button >= 0 && button < buttons.Length ? buttons[button] : ButtonState.Released;
		}

		public bool IsButtonDown(int button)
		{
			return GetButton(button) == ButtonState.Pressed;
		}

		public JoystickHatState GetHat(JoystickHat hat)
		{
			return GetHat((int)hat);
		}

		public JoystickHatState GetHat(int index)
		{
			return index >= 0 && index < hats.Length ? hats[index] : new JoystickHatState(JoystickHat.Centered);
		}
	}

	/// <summary>Provider of joystick data, installed by the host (Silk.NET.Input backed).</summary>
	public interface IJoystickProvider
	{
		JoystickCapabilities GetCapabilities(int index);
		JoystickState GetState(int index);
		Guid GetGuid(int index);
		string GetName(int index);
	}

	/// <summary>Host-agnostic joystick queries used by input device plugins.</summary>
	public static class Joystick
	{
		private static IJoystickProvider provider;

		public static void SetProvider(IJoystickProvider instance)
		{
			provider = instance;
		}

		public static JoystickCapabilities GetCapabilities(int index)
		{
			return provider == null ? new JoystickCapabilities() : provider.GetCapabilities(index);
		}

		public static JoystickState GetState(int index)
		{
			return provider == null ? new JoystickState() : provider.GetState(index);
		}

		public static Guid GetGuid(int index)
		{
			return provider == null ? Guid.Empty : provider.GetGuid(index);
		}

		public static string GetName(int index)
		{
			return provider == null ? string.Empty : provider.GetName(index);
		}
	}
}
