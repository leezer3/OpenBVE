using System;
using System.Runtime.InteropServices;

namespace OpenBve
{
	/// <summary>
	/// Reads USB vendor/product IDs for HID joysticks on Windows, so controller
	/// identification in the input device plugins stays compatible with Silk.NET.Input
	/// (which does not expose VID/PID directly).
	/// </summary>
	internal static class HidDeviceInfo
	{
		private static readonly Guid DeviceInterfaceHid = new Guid("4D1E55B2-F16F-11CF-88CB-001111000030");
		private const int DIGCF_PRESENT = 0x00000002;
		private const int DIGCF_DEVICEINTERFACE = 0x00000010;
		private const int SPDRP_DEVICEDESC = 0x00000000;
		private const int SPDRP_HARDWAREID = 0x00000001;

		[StructLayout(LayoutKind.Sequential)]
		private struct SP_DEVICE_INTERFACE_DATA
		{
			internal int cbSize;
			internal Guid InterfaceClassGuid;
			internal int Flags;
			internal IntPtr Reserved;
		}

		[StructLayout(LayoutKind.Sequential)]
		private struct SP_DEVINFO_DATA
		{
			internal int cbSize;
			internal Guid ClassGuid;
			internal int DevInst;
			internal IntPtr Reserved;
		}

		[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
		private struct SP_DEVICE_INTERFACE_DETAIL_DATA
		{
			internal int cbSize;
			[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
			internal string DevicePath;
		}

		[DllImport("setupapi.dll", SetLastError = true)]
		private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, int flags);

		[DllImport("setupapi.dll", SetLastError = true)]
		private static extern bool SetupDiEnumDeviceInterfaces(IntPtr deviceInfoSet, IntPtr deviceInfoData,
			ref Guid interfaceClassGuid, int memberIndex, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

		[DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
		private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr deviceInfoSet,
			ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData, ref SP_DEVICE_INTERFACE_DETAIL_DATA deviceInterfaceDetailData,
			int deviceInterfaceDetailDataSize, out int requiredSize, ref SP_DEVINFO_DATA deviceInfoData);

		[DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
		private static extern bool SetupDiGetDeviceRegistryProperty(IntPtr deviceInfoSet, ref SP_DEVINFO_DATA deviceInfoData,
			int property, out int propertyRegDataType, IntPtr propertyBuffer, int propertyBufferSize, out int requiredSize);

		[DllImport("setupapi.dll", SetLastError = true)]
		private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

		/// <summary>Tries to find the USB VID/PID for a HID device whose description matches <paramref name="name"/>.</summary>
		internal static bool TryGetVendorProduct(string name, out int vid, out int pid)
		{
			vid = 0;
			pid = 0;
			if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows) || string.IsNullOrEmpty(name))
			{
				return false;
			}
			Guid guid = DeviceInterfaceHid;
			IntPtr set = SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
			if (set == IntPtr.Zero || set == new IntPtr(-1))
			{
				return false;
			}
			try
			{
				for (int i = 0; ; i++)
				{
					SP_DEVICE_INTERFACE_DATA iface = new SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA)) };
					if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref iface))
					{
						break;
					}
					SP_DEVINFO_DATA dev = new SP_DEVINFO_DATA { cbSize = Marshal.SizeOf(typeof(SP_DEVINFO_DATA)) };
					SP_DEVICE_INTERFACE_DETAIL_DATA detail = new SP_DEVICE_INTERFACE_DETAIL_DATA { cbSize = IntPtr.Size + 2 };
					int required;
					if (!SetupDiGetDeviceInterfaceDetail(set, ref iface, ref detail, Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DETAIL_DATA)), out required, ref dev))
					{
						continue;
					}
					string description = ReadStringProperty(set, ref dev, SPDRP_DEVICEDESC);
					if (string.IsNullOrEmpty(description) ||
						(description.IndexOf(name, StringComparison.OrdinalIgnoreCase) < 0 &&
						 name.IndexOf(description, StringComparison.OrdinalIgnoreCase) < 0))
					{
						continue;
					}
					string hardwareIds = ReadMultiStringProperty(set, ref dev, SPDRP_HARDWAREID);
					if (ParseHardwareIds(hardwareIds, out vid, out pid))
					{
						return true;
					}
				}
			}
			finally
			{
				SetupDiDestroyDeviceInfoList(set);
			}
			return false;
		}

		private static string ReadStringProperty(IntPtr set, ref SP_DEVINFO_DATA dev, int property)
		{
			int required;
			int type;
			if (SetupDiGetDeviceRegistryProperty(set, ref dev, property, out type, IntPtr.Zero, 0, out required) || required <= 0)
			{
				return null;
			}
			IntPtr buffer = Marshal.AllocHGlobal(required);
			try
			{
				if (!SetupDiGetDeviceRegistryProperty(set, ref dev, property, out type, buffer, required, out required))
				{
					return null;
				}
				return Marshal.PtrToStringUni(buffer);
			}
			finally
			{
				Marshal.FreeHGlobal(buffer);
			}
		}

		private static string ReadMultiStringProperty(IntPtr set, ref SP_DEVINFO_DATA dev, int property)
		{
			int required;
			int type;
			if (SetupDiGetDeviceRegistryProperty(set, ref dev, property, out type, IntPtr.Zero, 0, out required) || required <= 0)
			{
				return null;
			}
			IntPtr buffer = Marshal.AllocHGlobal(required);
			try
			{
				if (!SetupDiGetDeviceRegistryProperty(set, ref dev, property, out type, buffer, required, out required))
				{
					return null;
				}
				return Marshal.PtrToStringUni(buffer, required / 2);
			}
			finally
			{
				Marshal.FreeHGlobal(buffer);
			}
		}

		private static bool ParseHardwareIds(string hardwareIds, out int vid, out int pid)
		{
			vid = 0;
			pid = 0;
			if (string.IsNullOrEmpty(hardwareIds))
			{
				return false;
			}
			int index = 0;
			while (index < hardwareIds.Length)
			{
				int end = hardwareIds.IndexOf('\0', index);
				if (end < 0)
				{
					end = hardwareIds.Length;
				}
				string id = hardwareIds.Substring(index, end - index);
				index = end + 1;
				int vPos = id.IndexOf("VID_", StringComparison.OrdinalIgnoreCase);
				int pPos = id.IndexOf("PID_", StringComparison.OrdinalIgnoreCase);
				if (vPos >= 0 && pPos >= 0 && vPos + 8 <= id.Length && pPos + 8 <= id.Length)
				{
					if (int.TryParse(id.Substring(vPos + 4, 4), System.Globalization.NumberStyles.HexNumber, null, out vid) &&
						int.TryParse(id.Substring(pPos + 4, 4), System.Globalization.NumberStyles.HexNumber, null, out pid))
					{
						return vid != 0 && pid != 0;
					}
				}
			}
			return false;
		}
	}
}
