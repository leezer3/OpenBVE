using System;

namespace OpenBve.Input
{
	/// <summary>State of a joystick button. Numeric values match the legacy OpenTK values for persisted controls.cfg compatibility.</summary>
	internal enum ButtonState
	{
		Released = 0,
		Pressed = 1
	}

	/// <summary>Position of a joystick hat. Numeric values match the legacy OpenTK values for persisted controls.cfg compatibility.</summary>
	internal enum HatPosition
	{
		Centered = 0,
		Up = 1,
		UpRight = 2,
		Right = 3,
		DownRight = 4,
		Down = 5,
		DownLeft = 6,
		Left = 7,
		UpLeft = 8
	}

	/// <summary>Represents the state of a joystick hat.</summary>
	internal struct JoystickHatState
	{
		internal HatPosition Position;

		internal JoystickHatState(HatPosition position)
		{
			Position = position;
		}

		internal bool IsUp => Position == HatPosition.Up || Position == HatPosition.UpLeft || Position == HatPosition.UpRight;

		internal bool IsDown => Position == HatPosition.Down || Position == HatPosition.DownLeft || Position == HatPosition.DownRight;

		internal bool IsLeft => Position == HatPosition.Left || Position == HatPosition.UpLeft || Position == HatPosition.DownLeft;

		internal bool IsRight => Position == HatPosition.Right || Position == HatPosition.UpRight || Position == HatPosition.DownRight;
	}

	/// <summary>Represents a joystick.</summary>
	internal abstract class AbstractJoystick
	{
		/// <summary>The textual representation of the joystick.</summary>
		internal string Name;
		/// <summary>The handle to the joystick.</summary>
		internal int Handle;
		
		internal byte[] currentState = new byte[15];
		
		internal abstract ButtonState GetButton(int button);
		
		internal abstract double GetAxis(int axis);
		
		internal abstract JoystickHatState GetHat(int Hat);

		internal abstract int AxisCount();

		internal abstract int ButtonCount();

		internal abstract int HatCount();

		internal abstract void Poll();

		internal abstract bool IsConnected();

		internal bool Disconnected = false;

		internal abstract Guid GetGuid();

		internal ConfigurationLink ConfigurationLink;
	}
}
