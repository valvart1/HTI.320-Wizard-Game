using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace WandBridge
{
    /// <summary>
    /// The real <see cref="IMicEnhancementSettings"/>: talks to Windows' audio system through COM.
    /// <list type="bullet">
    /// <item>The Kinect microphone is found with the documented MMDevice API (IMMDeviceEnumerator): the
    ///   recording endpoint whose name contains "Xbox NUI Sensor". Its id differs from PC to PC (and from
    ///   USB port to USB port), so it is not hard-coded.</item>
    /// <item>The enhancement setting, PKEY_AudioEndpoint_Disable_SysFx ({1da5d803-d492-4edd-8c23-e0c0ffee7f0e},5),
    ///   is read and written through IPolicyConfig, the interface the Sound control panel itself uses,
    ///   exactly like kinect/tools/kinect-mic-enhancements.ps1. (The registry key behind it is protected,
    ///   and IPolicyConfig is not officially documented, but it has been stable since Windows 7.)</item>
    /// </list>
    /// Every failure is thrown as an exception (E_ACCESSDENIED becomes UnauthorizedAccessException);
    /// <see cref="KinectMicCheck"/> turns them into warnings.
    /// </summary>
    internal sealed class WindowsAudioEndpoints : IMicEnhancementSettings
    {
        /// <summary>The part of the Kinect v2 microphone's name that Windows always shows.</summary>
        public const string KinectDeviceName = "Xbox NUI Sensor";

        private const int CaptureDevices = 1;        // EDataFlow eCapture
        private const uint AllDeviceStates = 0xF;    // DEVICE_STATEMASK_ALL: also unplugged ones (the setting is kept)
        private const uint ReadAccess = 0;           // STGM_READ
        private const int FxPropertyStore = 1;       // IPolicyConfig: the endpoint's FxProperties, not its Properties
        private const ushort VtEmpty = 0, VtI4 = 3, VtUI4 = 19, VtInt = 22, VtUInt = 23, VtLpwstr = 31;

        private static readonly PropertyKey DisableSysFx = new PropertyKey(new Guid("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), 5);
        private static readonly PropertyKey DeviceFriendlyName = new PropertyKey(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);
        private static readonly PropertyKey InterfaceFriendlyName = new PropertyKey(new Guid("026e516e-b814-414b-83cd-856d6fef4822"), 2);

        public List<MicEndpoint> FindKinectMicrophones()
        {
            var found = new List<MicEndpoint>();
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            IMMDeviceCollection devices = null;
            try
            {
                Check(enumerator.EnumAudioEndpoints(CaptureDevices, AllDeviceStates, out devices));
                Check(devices.GetCount(out uint count));
                for (uint i = 0; i < count; i++)
                {
                    IMMDevice device = null;
                    IPropertyStore properties = null;
                    try
                    {
                        Check(devices.Item(i, out device));
                        Check(device.GetId(out string id));
                        Check(device.OpenPropertyStore(ReadAccess, out properties));
                        string name = ReadString(properties, DeviceFriendlyName) ?? "";
                        string interfaceName = ReadString(properties, InterfaceFriendlyName) ?? "";
                        if (Contains(name, KinectDeviceName) || Contains(interfaceName, KinectDeviceName))
                            found.Add(new MicEndpoint(id, name.Length > 0 ? name : interfaceName));
                    }
                    finally
                    {
                        Release(properties);
                        Release(device);
                    }
                }
            }
            finally
            {
                Release(devices);
                Release(enumerator);
            }
            return found;
        }

        public uint? ReadDisableSysFx(string endpointId)
        {
            var policy = (IPolicyConfig)new PolicyConfigClient();
            try
            {
                PropertyKey key = DisableSysFx;
                Check(policy.GetPropertyValue(endpointId, FxPropertyStore, ref key, out PropVariant value));
                try
                {
                    switch (value.VarType)
                    {
                        case VtEmpty: return null; // never set: Windows' default, enhancements on
                        case VtUI4: case VtI4: case VtUInt: case VtInt: return value.UIntValue;
                        default: throw new InvalidOperationException("the setting has an unexpected type (VARTYPE " + value.VarType + ")");
                    }
                }
                finally
                {
                    PropVariantClear(ref value);
                }
            }
            finally
            {
                Release(policy);
            }
        }

        public void WriteDisableSysFx(string endpointId, uint newValue)
        {
            var policy = (IPolicyConfig)new PolicyConfigClient();
            try
            {
                PropertyKey key = DisableSysFx;
                var value = new PropVariant { VarType = VtUI4, UIntValue = newValue };
                Check(policy.SetPropertyValue(endpointId, FxPropertyStore, ref key, ref value));
            }
            finally
            {
                Release(policy);
            }
        }

        private static bool Contains(string text, string part) => text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;

        private static string ReadString(IPropertyStore properties, PropertyKey key)
        {
            if (properties.GetValue(ref key, out PropVariant value) != 0)
                return null;
            try
            {
                return value.VarType == VtLpwstr ? Marshal.PtrToStringUni(value.Pointer) : null;
            }
            finally
            {
                PropVariantClear(ref value);
            }
        }

        /// <summary>Throws the matching .NET exception for a failed COM call (HRESULT below 0).</summary>
        private static void Check(int hresult)
        {
            if (hresult < 0)
                Marshal.ThrowExceptionForHR(hresult);
        }

        private static void Release(object comObject)
        {
            if (comObject != null && Marshal.IsComObject(comObject))
                Marshal.ReleaseComObject(comObject);
        }

        // ------------------------------------------------------------------ COM declarations
        // The methods of a COM interface must be declared in their exact order (the vtable), also the ones
        // that are not used here.

        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey
        {
            public Guid FormatId;
            public uint PropertyId;

            public PropertyKey(Guid formatId, uint propertyId)
            {
                FormatId = formatId;
                PropertyId = propertyId;
            }
        }

        /// <summary>A PROPVARIANT (24 bytes on 64-bit Windows): the type, then the value.</summary>
        [StructLayout(LayoutKind.Explicit, Size = 24)]
        private struct PropVariant
        {
            [FieldOffset(0)] public ushort VarType;
            [FieldOffset(8)] public uint UIntValue;  // VT_UI4 and the other 32-bit integers
            [FieldOffset(8)] public IntPtr Pointer;  // VT_LPWSTR
        }

        [DllImport("ole32.dll")]
        private static extern int PropVariantClear(ref PropVariant value);

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, uint stateMask, out IMMDeviceCollection devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
            [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
            [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int Item(uint index, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid interfaceId, uint context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
            [PreserveSig] int OpenPropertyStore(uint access, out IPropertyStore properties);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetState(out uint state);
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int GetAt(uint index, out PropertyKey key);
            [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
            [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
            [PreserveSig] int Commit();
        }

        [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
        private class PolicyConfigClient { }

        /// <summary>IPolicyConfig (Windows 7 and later), as in kinect-mic-enhancements.ps1.</summary>
        [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPolicyConfig
        {
            [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr format);
            [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, int defaultFormat, IntPtr format);
            [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id);
            [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr endpointFormat, IntPtr mixFormat);
            [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, int defaultPeriod, IntPtr defaultPeriodOut, IntPtr minimumPeriod);
            [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr period);
            [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr mode);
            [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr mode);
            [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, int fxStore, ref PropertyKey key, out PropVariant value);
            [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, int fxStore, ref PropertyKey key, ref PropVariant value);
            [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
            [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string id, int visible);
        }
    }
}
