# Kinect v2 on Windows 11: turn OFF Windows audio enhancements on the Kinect microphone.
# Without this, Windows 11 (24H2+) makes the Kinect stall and reset every ~10-15 s
# (see kinect/KINECT-WIN11-NOTES.md). Run on the Kinect laptop in an admin PowerShell:
#   powershell -ExecutionPolicy Bypass -File kinect-mic-enhancements.ps1            # disable enhancements (the fix)
#   powershell -ExecutionPolicy Bypass -File kinect-mic-enhancements.ps1 -ReadOnly  # just show the current value
#   powershell -ExecutionPolicy Bypass -File kinect-mic-enhancements.ps1 -Value 0   # undo (enhancements back on)
# Uses the same audio policy API as the Sound control panel; the registry key itself is protected.
# NOTE: the endpoint id below is this laptop's Kinect microphone. On another PC, find it in
#   HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Capture (entry whose name is "Xbox NUI Sensor")
#   or simply untick Sound > Recording > Microphone Array (Xbox NUI Sensor) > Properties > Advanced > "Enable audio enhancements".
param([int]$Value = 1, [switch]$ReadOnly)
# Set PKEY_AudioEndpoint_Disable_SysFx on the Kinect mic through IPolicyConfig (what the Sound control panel uses).
$src = @"
using System;
using System.Runtime.InteropServices;
[StructLayout(LayoutKind.Sequential)] public struct PKey { public Guid fmtid; public uint pid; }
[StructLayout(LayoutKind.Explicit, Size = 24)] public struct PVar { [FieldOffset(0)] public ushort vt; [FieldOffset(8)] public uint ulVal; }
[ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IPolicyConfig {
  [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr f);
  [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, int d, IntPtr f);
  [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id);
  [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr a, IntPtr b);
  [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, int d, IntPtr a, IntPtr b);
  [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr p);
  [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr m);
  [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr m);
  [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, int fx, ref PKey key, out PVar pv);
  [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, int fx, ref PKey key, ref PVar pv);
  [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
  [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string id, int v);
}
[ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] public class CPolicyConfigClient { }
public static class MicFx {
  static PKey Key() { PKey k; k.fmtid = new Guid("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"); k.pid = 5; return k; }
  public static string Get(string id) {
    var pc = (IPolicyConfig)new CPolicyConfigClient(); var k = Key(); PVar v;
    int hr = pc.GetPropertyValue(id, 1, ref k, out v);
    return string.Format("hr=0x{0:X8} vt={1} value={2}", hr, v.vt, v.ulVal);
  }
  public static int Set(string id, uint value) {
    var pc = (IPolicyConfig)new CPolicyConfigClient(); var k = Key(); var v = new PVar(); v.vt = 19; v.ulVal = value;
    return pc.SetPropertyValue(id, 1, ref k, ref v);
  }
}
"@
Add-Type -TypeDefinition $src
$id = '{0.0.1.00000000}.{11a1b2f9-1fdc-4c6d-b5bc-8aa6f7a6ddd8}'
"before: " + [MicFx]::Get($id)
if (-not $ReadOnly) {
    $hr = [MicFx]::Set($id, [uint32]$Value)
    "set Disable_SysFx=$Value -> hr=0x{0:X8}" -f $hr
    "after:  " + [MicFx]::Get($id)
    "registry FxProperties value: " + (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Capture\{11a1b2f9-1fdc-4c6d-b5bc-8aa6f7a6ddd8}\FxProperties' -ErrorAction SilentlyContinue).'{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},5'
    Restart-Service KinectMonitor -Force; Start-Sleep 5
    "KinectMonitor: $((Get-Service KinectMonitor).Status); KinectService running: $([bool](Get-Process KinectService -ErrorAction SilentlyContinue))"
}
